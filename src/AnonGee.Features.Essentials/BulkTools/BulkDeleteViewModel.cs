using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Windows.Data;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>
/// Bulk Delete window: search, tick, delete in one transaction.
/// </summary>
/// <remarks>Behaviour matches <c>lib/anongee_bulktools/bulk_delete.py</c> (1.0.0).</remarks>
public sealed partial class BulkDeleteViewModel : ObservableObject
{
    private readonly IBulkTargetRepository _repository;
    private readonly IDialogService _dialogs;
    private DocumentKey? _document;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public BulkDeleteViewModel(BulkTarget target, IBulkTargetRepository repository, IDialogService dialogs)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Info = BulkTargetInfo.For(target);
        ItemsView = CollectionViewSource.GetDefaultView(Items);
        ItemsView.Filter = o => o is SelectableItem row && (SearchText.Length == 0 || NameReplacer.Matches(row.Name, SearchText, matchCase: false));
    }

    /// <summary>What the tool works on.</summary>
    public BulkTargetInfo Info { get; }

    /// <summary>Window title, for example "Delete Line Styles".</summary>
    public string Title => $"Delete {Info.Title}";

    /// <summary>Every element of the target kind.</summary>
    public ObservableCollection<SelectableItem> Items { get; } = [];

    /// <summary>The rows the search box lets through.</summary>
    public ICollectionView ItemsView { get; }

    /// <summary>Search text; filters the list as the user types.</summary>
    [ObservableProperty]
    private string _searchText = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>Footer count, for example "3 of 12 selected".</summary>
    [ObservableProperty]
    private string _countText = string.Empty;

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(DeleteCommand))]
    private bool _isBusy;

    /// <summary>Reads the list from the active model.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Info($"{Plural.Of(Items.Count, Info.Noun)}, none selected");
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

    /// <summary>Ticks every row the search currently shows.</summary>
    [RelayCommand]
    private void SelectAll()
    {
        foreach (var row in ItemsView.Cast<SelectableItem>())
        {
            row.IsChecked = true;
        }
    }

    /// <summary>Unticks every row, shown or not.</summary>
    [RelayCommand]
    private void SelectNone()
    {
        foreach (var row in Items)
        {
            row.IsChecked = false;
        }
    }

    private bool CanDelete() => !IsBusy && Items.Any(r => r.IsChecked);

    /// <summary>Asks for confirmation, then deletes the ticked rows.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        var selected = Items.Where(r => r.IsChecked).Select(r => r.Item.Id).ToList();
        if (selected.Count == 0 || _document is null)
        {
            Status = StatusMessage.Error($"Select at least one {Info.Noun} to delete.");
            return;
        }

        var question = $"Permanently delete {Plural.Of(selected.Count, Info.Noun)}?\n\nThis cannot be undone other than with Ctrl+Z.";
        if (!_dialogs.ConfirmWarning(Title, question))
        {
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info($"Deleting {Plural.Of(selected.Count, Info.Noun)}...");
        try
        {
            var summary = await _repository.DeleteAsync(Info.Target, _document, selected).ConfigureAwait(true);
            await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Success(summary.Describe("Deleted", Info.Noun, "locked or in use"));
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

    partial void OnSearchTextChanged(string value)
    {
        ItemsView.Refresh();
        UpdateCount();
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
        var snapshot = await _repository.LoadAsync(Info.Target).ConfigureAwait(true);
        _document = snapshot.Document;

        foreach (var row in Items)
        {
            row.PropertyChanged -= OnRowChanged;
        }

        Items.Clear();
        foreach (var item in snapshot.Items)
        {
            var row = new SelectableItem(item);
            row.PropertyChanged += OnRowChanged;
            Items.Add(row);
        }

        UpdateCount();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SelectableItem.IsChecked))
        {
            UpdateCount();
        }
    }

    private void UpdateCount()
    {
        CountText = $"{Items.Count(r => r.IsChecked)} of {Items.Count} selected";
        DeleteCommand.NotifyCanExecuteChanged();
    }
}
