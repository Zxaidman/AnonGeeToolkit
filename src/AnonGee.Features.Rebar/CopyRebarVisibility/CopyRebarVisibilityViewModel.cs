using System.Collections.ObjectModel;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Features.Rebar.Shared;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Rebar.CopyRebarVisibility;

/// <summary>
/// Copy Rebar Visibility: pick a source view, tick target views, copy every rebar's hidden
/// state and Unobscured setting in one transaction.
/// </summary>
/// <remarks>
/// Behaviour matches the pyRevit pushbutton (1.0.0): the source defaults to the active view,
/// targets start unticked, and the source is never its own target. The window stays open after
/// Apply (it is modeless) instead of closing.
/// </remarks>
public sealed partial class CopyRebarVisibilityViewModel : ObservableObject
{
    private readonly IRebarViewRepository _repository;
    private DocumentKey? _document;
    private int _rebarCount;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public CopyRebarVisibilityViewModel(IRebarViewRepository repository)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Targets.CheckedChanged += (_, _) => ApplyCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = "Copy Rebar Visibility";

    /// <summary>Views to copy from.</summary>
    public ObservableCollection<RebarViewItem> Views { get; } = [];

    /// <summary>Views to copy to, by id.</summary>
    public CheckList<long> Targets { get; } = new();

    /// <summary>The view settings are copied from.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private RebarViewItem? _source;

    /// <summary>"240 rebars" under the header.</summary>
    [ObservableProperty]
    private string _rebarCountText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand))]
    private bool _isBusy;

    /// <summary>Reads views and rebar from the active model.</summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
            Status = _rebarCount == 0 ? StatusMessage.Error("No rebars found in the document.")
                : Views.Count == 0 ? StatusMessage.Error("No eligible views found in the document.")
                : StatusMessage.Info("Select a source view and check target views");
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

    private bool CanLoad() => !IsBusy;

    private bool CanApply() => !IsBusy && Source is not null && _rebarCount > 0 && Targets.CheckedCount > 0;

    /// <summary>Copies the source view's rebar visibility to the ticked views.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (Source is not { } source || _document is null)
        {
            Status = StatusMessage.Error("Select a source view first.");
            return;
        }

        var targets = Targets.CheckedValues.Where(id => id != source.Id).ToList();
        if (targets.Count == 0)
        {
            Status = StatusMessage.Error("Check at least one target view (different from source).");
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info($"Processing {Plural.Of(_rebarCount, "rebar")} across {Plural.Of(targets.Count, "view")}...");
        try
        {
            var result = await _repository.CopyVisibilityAsync(_document, source.Id, targets).ConfigureAwait(true);
            var text = $"Copied from '{source.Name}' to {Plural.Of(result.Views, "view")}: {result.Hidden} hidden, {result.Unhidden} unhidden, {result.UnobscuredChanged} Unobscured changed.";
            Status = result.Failed > 0
                ? StatusMessage.Success($"{text} {result.Failed} refused by Revit (see log).")
                : StatusMessage.Success(text);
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
            Status = StatusMessage.Error($"Transaction failed: {ex.Message}");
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
        var snapshot = await _repository.LoadAsync(preferSelection: false).ConfigureAwait(true);
        _document = snapshot.Document;
        _rebarCount = snapshot.RebarCount;
        RebarCountText = Plural.Of(snapshot.RebarCount, "rebar");

        Views.Clear();
        foreach (var view in snapshot.Views)
        {
            Views.Add(view);
        }

        Source = snapshot.Views.FirstOrDefault(v => v.Id == snapshot.ActiveViewId) ?? (snapshot.Views.Count > 0 ? snapshot.Views[0] : null);
        Targets.Reset(snapshot.Views.Select(v => new SelectableItem<long>(v.Id, v.Name, v.TypeLabel)), keepOrder: true);
        ApplyCommand.NotifyCanExecuteChanged();
    }
}
