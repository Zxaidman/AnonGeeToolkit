using System.Collections.ObjectModel;
using System.ComponentModel;
using AnonGee.Core.Bulk;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Bulk;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>One ticked item and what deleting it would affect.</summary>
/// <param name="Name">The item's name.</param>
/// <param name="Detail">Its secondary text (view type, family...).</param>
/// <param name="Impact">What depends on it, or "Checking..." until known.</param>
/// <param name="InUse">True when something depends on it or uses it.</param>
public sealed record DeletePreviewRow(string Name, string Detail, string Impact, bool InUse);

/// <summary>
/// Bulk Delete: pick a kind, tick items, see what each one takes with it, delete in one
/// transaction (one Ctrl+Z).
/// </summary>
/// <remarks>
/// Successor of the three per-kind windows (<c>lib/anongee_bulktools/bulk_delete.py</c> 1.0.0).
/// Impact is worked out only for ticked items, and only once per load, so ticking stays fast
/// on models with thousands of types.
/// </remarks>
public sealed partial class BulkDeleteViewModel : ObservableObject
{
    private const string Checking = "Checking...";

    private readonly IBulkTargetRepository _repository;
    private readonly IDialogService _dialogs;
    private readonly Dictionary<long, ItemImpact> _impacts = [];
    private DocumentKey? _document;
    private IReadOnlyList<NamedItem> _items = [];
    private int _inspection;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public BulkDeleteViewModel(IBulkTargetRepository repository, IDialogService dialogs, BulkKindPicker picker)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Picker = picker ?? throw new ArgumentNullException(nameof(picker));
        Picker.PropertyChanged += OnPickerChanged;
        List.CheckedChanged += OnCheckedChanged;
    }

    /// <summary>The element-type drop-down (kinds that can be deleted only).</summary>
    public BulkKindPicker Picker { get; }

    /// <summary>What the tool works on now.</summary>
    public BulkKindInfo Info => Picker.Info;

    /// <summary>Window title.</summary>
    public string Title { get; } = "Bulk Delete";

    /// <summary>Every item of the kind, searchable and tickable.</summary>
    public CheckList<long> List { get; } = new();

    /// <summary>The ticked items and their impact.</summary>
    public ObservableCollection<DeletePreviewRow> Preview { get; } = [];

    /// <summary>"3 ticked · 1 in use, 42 elements go with them".</summary>
    [ObservableProperty]
    private string _previewText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand), nameof(UntickInUseCommand))]
    private bool _isBusy;

    /// <summary>Reads the list from the active model.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Info($"{Plural.Of(_items.Count, Info.Noun, Info.Plural)}, none ticked");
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

    /// <summary>
    /// Works out the impact of ticked items not checked yet, then refreshes the preview.
    /// Runs on every tick; a newer run supersedes an older one.
    /// </summary>
    public async Task UpdateImpactAsync()
    {
        var run = ++_inspection;
        var missing = List.CheckedValues.Where(id => !_impacts.ContainsKey(id)).ToList();
        if (missing.Count > 0 && _document is not null)
        {
            RebuildPreview(); // Show the rows at once, as "Checking...".
            try
            {
                var found = await _repository.InspectAsync(Info.Key, _document, missing).ConfigureAwait(true);
                foreach (var (id, impact) in found)
                {
                    _impacts[id] = impact;
                }
            }
#pragma warning disable CA1031 // Impact is advice; deleting still works and Revit still warns.
            catch (Exception ex)
#pragma warning restore CA1031
            {
                FileLog.Error($"{Title}: usage check failed", ex);
                Status = StatusMessage.Error($"Could not check usage: {ex.Message}");
            }
        }

        if (run == _inspection)
        {
            RebuildPreview();
        }
    }

    private bool CanUntickInUse() => !IsBusy && List.CheckedCount > 0;

    /// <summary>Unticks every ticked item that something depends on, leaving only unused ones.</summary>
    [RelayCommand(CanExecute = nameof(CanUntickInUse))]
    private void UntickInUse()
    {
        foreach (var row in List.Items.Where(r => r.IsChecked && _impacts.TryGetValue(r.Value, out var i) && !i.IsUnused).ToList())
        {
            row.IsChecked = false;
        }
    }

    private bool CanDelete() => !IsBusy && List.CheckedCount > 0;

    /// <summary>Asks for confirmation, naming what goes with the items, then deletes the ticked rows.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        var selected = List.CheckedValues;
        if (selected.Count == 0 || _document is null)
        {
            Status = StatusMessage.Error($"Tick at least one {Info.Noun} to delete.");
            return;
        }

        await UpdateImpactAsync().ConfigureAwait(true);
        var dependents = selected.Sum(id => _impacts.TryGetValue(id, out var i) ? i.Dependents : 0);
        var question = $"Delete {Plural.Of(selected.Count, Info.Noun, Info.Plural)}?"
            + (dependents > 0 ? $"\n\nRevit will also delete {Plural.Of(dependents, "element")} that depend on them." : string.Empty)
            + "\n\nEverything goes in one step: one Ctrl+Z (Undo) brings it all back.";
        if (!_dialogs.ConfirmWarning(Title, question))
        {
            return;
        }

        var target = Info.Key;
        IsBusy = true;
        Status = StatusMessage.Info($"Deleting {Plural.Of(selected.Count, Info.Noun, Info.Plural)}...");
        try
        {
            var summary = await _repository.DeleteAsync(target, _document, selected).ConfigureAwait(true);
            Picker.RecordUse(target);
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Success(summary.Describe("Deleted", Info.Noun, "built-in, the open view, or locked"));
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

    private async void OnPickerChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(BulkKindPicker.Selected))
        {
            return;
        }

        OnPropertyChanged(nameof(Info));
        await LoadAsync().ConfigureAwait(true); // LoadAsync catches everything; async void is safe here.
    }

    private async void OnCheckedChanged(object? sender, EventArgs e)
    {
        DeleteCommand.NotifyCanExecuteChanged();
        UntickInUseCommand.NotifyCanExecuteChanged();
        await UpdateImpactAsync().ConfigureAwait(true); // Catches everything; async void is safe here.
    }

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
        var snapshot = await _repository.LoadAsync(Info.Key).ConfigureAwait(true);
        _document = snapshot.Document;
        _items = snapshot.Items;
        _impacts.Clear();
        List.SearchText = string.Empty;
        List.Reset(_items.Select(i => new SelectableItem<long>(i.Id, i.Name, i.Detail)), keepOrder: true);
    }

    private void RebuildPreview()
    {
        var ticked = List.CheckedValues.ToHashSet();
        Preview.Clear();
        int inUse = 0, dependents = 0;
        foreach (var item in _items.Where(i => ticked.Contains(i.Id)))
        {
            if (_impacts.TryGetValue(item.Id, out var impact))
            {
                inUse += impact.IsUnused ? 0 : 1;
                dependents += impact.Dependents;
                Preview.Add(new DeletePreviewRow(item.Name, item.Detail, impact.Summary, !impact.IsUnused));
            }
            else
            {
                Preview.Add(new DeletePreviewRow(item.Name, item.Detail, Checking, false));
            }
        }

        PreviewText = ticked.Count == 0
            ? "Tick items to see what depends on them"
            : $"{Plural.Of(ticked.Count, Info.Noun, Info.Plural)} ticked · {inUse} in use"
                + (dependents > 0 ? $" · {Plural.Of(dependents, "element")} would go with them" : string.Empty);
    }
}
