using System.Collections.ObjectModel;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>
/// Bulk Rename window: find and replace across every name of one kind, in one transaction.
/// </summary>
/// <remarks>
/// Behaviour matches <c>lib/anongee_bulktools/bulk_rename.py</c> (1.0.0), plus one
/// improvement: renames that would duplicate an existing name are counted and
/// reported up front instead of failing one by one.
/// </remarks>
public sealed partial class BulkRenameViewModel : ObservableObject
{
    private readonly IBulkTargetRepository _repository;
    private DocumentKey? _document;
    private IReadOnlyList<NamedItem> _items = [];

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public BulkRenameViewModel(BulkTarget target, IBulkTargetRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Info = BulkTargetInfo.For(target);
    }

    /// <summary>What the tool works on.</summary>
    public BulkTargetInfo Info { get; }

    /// <summary>Window title, for example "Rename Line Styles".</summary>
    public string Title => $"Rename {Info.Title}";

    /// <summary>Every current name, sorted, as a reference while typing.</summary>
    public ObservableCollection<string> Names { get; } = [];

    /// <summary>Text to find.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    private string _findText = string.Empty;

    /// <summary>Replacement text; empty removes the found text.</summary>
    [ObservableProperty]
    private string _replaceText = string.Empty;

    /// <summary>Case-sensitive search when true.</summary>
    [ObservableProperty]
    private bool _matchCase;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>Footer count: total names, or matches once the user types.</summary>
    [ObservableProperty]
    private string _countText = string.Empty;

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RenameCommand))]
    private bool _isBusy;

    /// <summary>Reads the names from the active model.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Info($"{Plural.Of(_items.Count, Info.Noun)} in model");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: loading failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanRename() => !IsBusy && FindText.Length > 0;

    /// <summary>Renames every matching name.</summary>
    [RelayCommand(CanExecute = nameof(CanRename))]
    private async Task RenameAsync()
    {
        if (_document is null)
        {
            return;
        }

        var plan = RenamePlan.Create(_items, FindText, ReplaceText, MatchCase);
        if (plan.IsEmpty)
        {
            Status = StatusMessage.Error($"No {Info.Noun} names match '{FindText}'.");
            return;
        }

        if (plan.Steps.Count == 0)
        {
            Status = StatusMessage.Error(
                $"{Plural.Of(plan.Collisions.Count, "rename")} would give an empty or existing name; nothing changed.");
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info($"Renaming {Plural.Of(plan.Steps.Count, Info.Noun)}...");
        try
        {
            var summary = await _repository.RenameAsync(Info.Target, _document, plan.Steps).ConfigureAwait(true);
            summary = summary with { Skipped = summary.Skipped + plan.Collisions.Count };
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Success(summary.Describe("Renamed", Info.Noun, "empty, duplicate or locked"));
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
            FileLog.Error($"{Title} failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnFindTextChanged(string value) => UpdateCount();

    partial void OnMatchCaseChanged(bool value) => UpdateCount();

    /// <summary>Reloads after a model switch; a failure here only leaves the old list.</summary>
    private async Task TryReloadAsync()
    {
        try
        {
            await ReloadAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reload failed", ex);
        }
    }

    private async Task ReloadAsync()
    {
        var snapshot = await _repository.LoadAsync(Info.Target).ConfigureAwait(true);
        _document = snapshot.Document;
        _items = snapshot.Items;

        Names.Clear();
        foreach (var item in _items)
        {
            Names.Add(item.Name);
        }

        UpdateCount();
    }

    private void UpdateCount()
    {
        CountText = FindText.Length == 0
            ? Plural.Of(_items.Count, Info.Noun)
            : Plural.Of(_items.Count(i => NameReplacer.Matches(i.Name, FindText, MatchCase)), "match", "matches");
    }
}
