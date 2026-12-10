using AnonGee.Core.Diagnostics;
using AnonGee.Core.Links;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Views;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.LinkManager;

/// <summary>Which kinds of link the list shows.</summary>
public enum LinkKindFilter
{
    /// <summary>Revit and CAD.</summary>
    All,

    /// <summary>Revit links only.</summary>
    Revit,

    /// <summary>CAD links and imports only.</summary>
    Cad,
}

/// <summary>
/// Link Manager: every Revit and CAD link in one list; tick links, then reload, reload from,
/// unload, pin or hide them. Replaces Toggle Links (the Revit Links category switch is the
/// visibility card's last button).
/// </summary>
/// <remarks>
/// <para>
/// Buttons are enabled when at least one ticked link supports the action
/// (<see cref="LinkRules"/>); links that do not are skipped and named in the status line.
/// </para>
/// <para>
/// Loading and unloading a Revit link clears Revit's Undo history (an API rule, not a choice),
/// so those actions ask first. Everything else is one transaction: one Ctrl+Z.
/// </para>
/// </remarks>
public sealed partial class LinkManagerViewModel : ObservableObject
{
    private readonly ILinkRepository _repository;
    private readonly IDialogService _dialogs;
    private DocumentKey? _document;
    private bool _isWorkshared;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public LinkManagerViewModel(ILinkRepository repository, IDialogService dialogs)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        List.CheckedChanged += (_, _) => RefreshCommands();
        ApplyFilter();
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = "Link Manager";

    /// <summary>Every link, searchable (name and path) and tickable.</summary>
    public CheckList<LinkInfo> List { get; } = new();

    /// <summary>"5 Revit links · 2 CAD files · 1 needs attention".</summary>
    [ObservableProperty]
    private string _summary = string.Empty;

    /// <summary>Kind chip.</summary>
    [ObservableProperty]
    private LinkKindFilter _kindFilter = LinkKindFilter.All;

    /// <summary>"Needs attention" chip.</summary>
    [ObservableProperty]
    private bool _problemsOnly;

    /// <summary>Active view name, shown on the visibility card.</summary>
    [ObservableProperty]
    private string _viewName = string.Empty;

    /// <summary>The Revit Links category in the active view.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CategoryText), nameof(CategoryButtonText))]
    [NotifyCanExecuteChangedFor(nameof(ToggleCategoryCommand))]
    private LinksCategoryState _category = LinksCategoryState.NotApplicable;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    private bool _isBusy;

    /// <summary>"Revit Links category: shown" and whether a template locks it.</summary>
    public string CategoryText => !Category.CanHide
        ? "This view cannot show or hide Revit Links."
        : $"Revit Links category: {(Category.IsHidden ? "hidden" : "shown")}"
            + (Category.ControllingTemplate is { } t ? $" · locked by template \"{t}\"" : string.Empty);

    /// <summary>"Hide all Revit links" or "Show all Revit links".</summary>
    public string CategoryButtonText => Category.IsHidden ? "Show all Revit links" : "Hide all Revit links";

    /// <summary>The ticked links, in list order.</summary>
    public IReadOnlyList<LinkInfo> Ticked => List.CheckedValues;

    /// <summary>Reads every link from the active model.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        await GuardAsync(async () =>
        {
            await RefreshListAsync().ConfigureAwait(true);
            Status = StatusMessage.Info(Summary);
        }, "loading failed").ConfigureAwait(true);
    }

    /// <summary>Reloads the ticked links from their saved paths.</summary>
    [RelayCommand(CanExecute = nameof(CanReload))]
    private Task ReloadAsync() => RunAsync(LinkAction.Reload, "Reloaded");

    /// <summary>Unloads the ticked Revit links for everyone.</summary>
    [RelayCommand(CanExecute = nameof(CanUnload))]
    private Task UnloadAsync() => RunAsync(LinkAction.Unload, "Unloaded");

    /// <summary>Unloads the ticked Revit links for this user only.</summary>
    [RelayCommand(CanExecute = nameof(CanUnloadForMe))]
    private Task UnloadForMeAsync() => RunAsync(LinkAction.UnloadForMe, "Unloaded for you");

    /// <summary>Pins every instance of the ticked links.</summary>
    [RelayCommand(CanExecute = nameof(CanPin))]
    private Task PinAsync() => RunAsync(LinkAction.Pin, "Pinned");

    /// <summary>Unpins every instance of the ticked links.</summary>
    [RelayCommand(CanExecute = nameof(CanUnpin))]
    private Task UnpinAsync() => RunAsync(LinkAction.Unpin, "Unpinned");

    /// <summary>Hides the ticked links in the active view.</summary>
    [RelayCommand(CanExecute = nameof(CanHide))]
    private Task HideAsync() => RunAsync(LinkAction.Hide, "Hid");

    /// <summary>Shows the ticked links in the active view.</summary>
    [RelayCommand(CanExecute = nameof(CanShow))]
    private Task ShowAsync() => RunAsync(LinkAction.Show, "Showed");

    /// <summary>Asks for a new file and loads the one ticked link from it.</summary>
    [RelayCommand(CanExecute = nameof(CanReloadFrom))]
    private async Task ReloadFromAsync()
    {
        var link = Ticked.Single();
        var path = _dialogs.OpenFile($"Reload {link.Name} from", LinkRules.FileFilter(link.Kind), DirectoryOf(link.Path));
        if (path is null || !ConfirmUndoLoss(LinkAction.ReloadFrom, [link]))
        {
            return;
        }

        await GuardAsync(async () =>
        {
            var result = await _repository.ReloadFromAsync(_document!, link.TypeId, path).ConfigureAwait(true);
            await RefreshListAsync().ConfigureAwait(true);
            Status = Report(result, "Reloaded");
        }, "reload from failed").ConfigureAwait(true);
    }

    /// <summary>Hides or shows the whole Revit Links category in the active view (the old Toggle Links).</summary>
    [RelayCommand(CanExecute = nameof(CanToggleCategory))]
    private async Task ToggleCategoryAsync()
    {
        var fix = ViewTemplateFix.None;
        if (Category.ControllingTemplate is { } template)
        {
            if (LinksTemplatePrompt.Ask(_dialogs, Title, template) is not { } chosen)
            {
                return;
            }

            fix = chosen;
        }

        var hide = !Category.IsHidden;
        await GuardAsync(async () =>
        {
            await _repository.SetLinksCategoryHiddenAsync(_document!, hide, fix).ConfigureAwait(true);
            await RefreshListAsync().ConfigureAwait(true);
            Status = StatusMessage.Success(hide ? $"Revit links hidden in {ViewName}" : $"Revit links shown in {ViewName}");
        }, "changing the Revit Links category failed").ConfigureAwait(true);
    }

    private bool CanReload() => CanAny(LinkAction.Reload);

    private bool CanUnload() => CanAny(LinkAction.Unload);

    private bool CanUnloadForMe() => CanAny(LinkAction.UnloadForMe);

    private bool CanPin() => CanAny(LinkAction.Pin);

    private bool CanUnpin() => CanAny(LinkAction.Unpin);

    private bool CanHide() => CanAny(LinkAction.Hide);

    private bool CanShow() => CanAny(LinkAction.Show);

    private bool CanReloadFrom() =>
        !IsBusy && _document is not null && Ticked is [var only] && LinkRules.Can(LinkAction.ReloadFrom, only, _isWorkshared);

    private bool CanToggleCategory() => !IsBusy && _document is not null && Category.CanHide;

    private bool CanAny(LinkAction action) =>
        !IsBusy && _document is not null && Ticked.Any(l => LinkRules.Can(action, l, _isWorkshared));

    private async Task RunAsync(LinkAction action, string verb)
    {
        var ticked = Ticked;
        if (ticked.Count == 0 || _document is null || !ConfirmUndoLoss(action, ticked))
        {
            return;
        }

        await GuardAsync(async () =>
        {
            var result = await _repository.RunAsync(action, _document, ticked.Select(l => l.TypeId).ToList()).ConfigureAwait(true);
            await RefreshListAsync().ConfigureAwait(true);
            Status = Report(result, verb);
        }, $"{verb.ToLowerInvariant()} failed").ConfigureAwait(true);
    }

    /// <summary>
    /// Warns before an action that clears Revit's Undo history; true to go ahead. Actions that
    /// keep Undo, and ticks the action would skip anyway, never ask.
    /// </summary>
    private bool ConfirmUndoLoss(LinkAction action, IReadOnlyCollection<LinkInfo> links)
    {
        var affected = links.Count(l => LinkRules.ClearsUndo(action, l.Kind) && LinkRules.Can(action, l, _isWorkshared));
        if (affected == 0)
        {
            return true;
        }

        var what = action switch
        {
            LinkAction.Unload => "Unloading",
            LinkAction.UnloadForMe => "Unloading",
            _ => "Reloading",
        };
        return _dialogs.ConfirmWarning(
            Title,
            $"{what} {Core.Text.Plural.Of(affected, "Revit link")} clears Revit's Undo history: nothing done before it can be undone.\n\n"
            + "This is how Revit loads links; Manage Links does the same. Continue?");
    }

    private static StatusMessage Report(LinkBatchResult result, string verb)
    {
        var text = result.Describe(verb);
        return result.Done == 0 && !result.IsComplete ? StatusMessage.Error(text) : StatusMessage.Success(text);
    }

    /// <summary>Runs a call into Revit with the busy flag set; turns any failure into the status line.</summary>
    private async Task GuardAsync(Func<Task> work, string failure)
    {
        IsBusy = true;
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
            await TryReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: {failure}", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private async Task TryReloadAsync()
    {
        try
        {
            await RefreshListAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A failed refresh only leaves the old list.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reload failed", ex);
        }
    }

    /// <summary>Reads the model again, keeping the user's ticks on links that are still there.</summary>
    private async Task RefreshListAsync()
    {
        var keep = Ticked.Select(l => l.TypeId).ToHashSet();
        var snapshot = await _repository.LoadAsync().ConfigureAwait(true);
        _document = snapshot.Document;
        _isWorkshared = snapshot.IsWorkshared;
        ViewName = snapshot.ViewName;
        Category = snapshot.Category;
        Summary = LinkRules.Summarise(snapshot.Links);
        List.Reset(snapshot.Links.Select(l => new SelectableItem<LinkInfo>(l, l.Name, l.Path, keep.Contains(l.TypeId))), keepOrder: true);
        RefreshCommands();
    }

    partial void OnKindFilterChanged(LinkKindFilter value) => ApplyFilter();

    partial void OnProblemsOnlyChanged(bool value) => ApplyFilter();

    partial void OnIsBusyChanged(bool value) => RefreshCommands();

    private void ApplyFilter()
    {
        var filter = new LinkFilter(
            KindFilter switch
            {
                LinkKindFilter.Revit => LinkKind.Revit,
                LinkKindFilter.Cad => LinkKind.Cad,
                _ => null,
            },
            ProblemsOnly);
        List.Where = filter.Matches;
    }

    private void RefreshCommands()
    {
        OnPropertyChanged(nameof(Ticked));
        ReloadCommand.NotifyCanExecuteChanged();
        ReloadFromCommand.NotifyCanExecuteChanged();
        UnloadCommand.NotifyCanExecuteChanged();
        UnloadForMeCommand.NotifyCanExecuteChanged();
        PinCommand.NotifyCanExecuteChanged();
        UnpinCommand.NotifyCanExecuteChanged();
        HideCommand.NotifyCanExecuteChanged();
        ShowCommand.NotifyCanExecuteChanged();
        ToggleCategoryCommand.NotifyCanExecuteChanged();
    }

    private static string? DirectoryOf(string path)
    {
        try
        {
            var directory = System.IO.Path.GetDirectoryName(path);
            return string.IsNullOrEmpty(directory) || !System.IO.Directory.Exists(directory) ? null : directory;
        }
        catch (ArgumentException)
        {
            return null; // Cloud paths are not file system paths.
        }
    }
}
