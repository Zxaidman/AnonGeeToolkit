using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>
/// Bulk Delete window: search, tick, delete in one transaction.
/// </summary>
/// <remarks>
/// Behaviour matches <c>lib/anongee_bulktools/bulk_delete.py</c> (1.0.0). Search, ticking
/// and counting come from the shared <see cref="CheckList{T}"/>.
/// </remarks>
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
        List.CheckedChanged += (_, _) => DeleteCommand.NotifyCanExecuteChanged();
    }

    /// <summary>What the tool works on.</summary>
    public BulkTargetInfo Info { get; }

    /// <summary>Window title, for example "Delete Line Styles".</summary>
    public string Title => $"Delete {Info.Title}";

    /// <summary>Every element of the target kind, by id, searchable and tickable.</summary>
    public CheckList<long> List { get; } = new();

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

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
            Status = StatusMessage.Info($"{Plural.Of(List.Items.Count, Info.Noun)}, none selected");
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

    private bool CanDelete() => !IsBusy && List.CheckedCount > 0;

    /// <summary>Asks for confirmation, then deletes the ticked rows.</summary>
    [RelayCommand(CanExecute = nameof(CanDelete))]
    private async Task DeleteAsync()
    {
        var selected = List.CheckedValues;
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
        List.Reset(snapshot.Items.Select(i => new SelectableItem<long>(i.Id, i.Name)), keepOrder: true);
    }
}
