using System.ComponentModel;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Documentation.SheetManager;

/// <summary>The window's tabs, in order.</summary>
public enum SheetManagerTab
{
    /// <summary>Create and update sheets from a sheet list workbook.</summary>
    SheetsFromExcel,

    /// <summary>Line viewports up across sheets.</summary>
    AlignViewports,
}

/// <summary>
/// Sheet Manager: create and update sheets from Excel (title blocks, values, views) and align
/// viewports across sheets. One window, two tabs, one main action that follows the tab.
/// </summary>
public sealed partial class SheetManagerViewModel : ObservableObject
{
    private readonly ISheetManagerRepository _repository;
    private readonly IDialogService _dialogs;
    private DocumentKey? _document;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public SheetManagerViewModel(ISheetManagerRepository repository, SheetImportViewModel import, IDialogService dialogs)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        Import = import ?? throw new ArgumentNullException(nameof(import));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Import.StatusChanged += (_, message) => Status = message;
        Import.PropertyChanged += OnChildChanged;
        Align.PropertyChanged += OnChildChanged;
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = "Sheet Manager";

    /// <summary>The "Sheets from Excel" tab.</summary>
    public SheetImportViewModel Import { get; }

    /// <summary>The "Align viewports" tab.</summary>
    public ViewportAlignViewModel Align { get; } = new();

    /// <summary>The open tab.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(PrimaryText), nameof(PrimaryToolTip), nameof(TabIndex))]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private SheetManagerTab _tab;

    /// <summary>The open tab as an index, for <c>TabControl.SelectedIndex</c>.</summary>
    public int TabIndex
    {
        get => (int)Tab;
        set => Tab = (SheetManagerTab)value;
    }

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand), nameof(LoadCommand))]
    private bool _isBusy;

    /// <summary>The main button's label.</summary>
    public string PrimaryText => Tab == SheetManagerTab.SheetsFromExcel ? "Apply" : "Align";

    /// <summary>The main button's tooltip.</summary>
    public string PrimaryToolTip => Tab == SheetManagerTab.SheetsFromExcel
        ? "Create and update every Create or Update row in one step (one Undo)"
        : "Move every ticked viewport in one step (one Undo)";

    private bool CanLoad() => !IsBusy;

    /// <summary>Reads the model.</summary>
    [RelayCommand(CanExecute = nameof(CanLoad))]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            var snapshot = await ReloadAsync().ConfigureAwait(true);
            Status = StatusMessage.Info($"{Plural.Of(snapshot.Catalog.Sheets.Count, "sheet")} · {Plural.Of(snapshot.Catalog.TitleBlocks.Count, "title block")} in model");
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

    private bool CanRun() => !IsBusy && _document is not null
        && (Tab == SheetManagerTab.SheetsFromExcel ? Import.CanApply : Align.CanAlign);

    /// <summary>Runs the open tab's action.</summary>
    [RelayCommand(CanExecute = nameof(CanRun))]
    private async Task RunAsync()
    {
        if (_document is null)
        {
            return;
        }

        IsBusy = true;
        try
        {
            Status = Tab == SheetManagerTab.SheetsFromExcel ? await ApplyAsync(_document).ConfigureAwait(true) : await AlignAsync(_document).ConfigureAwait(true);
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

    private async Task<StatusMessage> ApplyAsync(DocumentKey document)
    {
        var plan = Import.Plan!;
        var rows = plan.ToApply.ToList();
        Status = StatusMessage.Info($"Applying {Plural.Of(rows.Count, "row")}...");
        var result = await _repository.ApplyAsync(document, rows).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true); // The preview now shows the rows as unchanged.

        var summary = $"Created {Plural.Of(result.Created, "sheet")}, updated {result.Updated}, placed {Plural.Of(result.ViewsPlaced, "view")}";
        if (result.Failures.Count == 0 && result.Crowded.Count == 0)
        {
            return StatusMessage.Success(summary);
        }

        var report = new RunReport(Title)
        {
            Headline = summary + ".",
            Outcome = result.Failures.Count > 0 ? RunOutcome.Partial : RunOutcome.Success,
        };
        report.Fact("Created", result.Created).Fact("Updated", result.Updated).Fact("Views placed", result.ViewsPlaced);
        if (result.Crowded.Count > 0)
        {
            report.Detail($"New views did not fit the title block on {string.Join(", ", result.Crowded)}; they were laid out from the top. Move them or use a larger sheet.");
        }

        foreach (var failure in result.Failures)
        {
            report.Failure(failure);
        }

        _dialogs.ShowReport(report);
        return result.Failures.Count > 0
            ? StatusMessage.Error($"{summary} · {Plural.Of(result.Failures.Count, "problem")}")
            : StatusMessage.Success(summary);
    }

    private async Task<StatusMessage> AlignAsync(DocumentKey document)
    {
        var reference = Align.ReferenceViewport!;
        var targets = Align.Targets.CheckedValues;
        Status = StatusMessage.Info($"Aligning {Plural.Of(targets.Count, "viewport")}...");
        var result = await _repository.AlignAsync(document, reference.Id, targets, Align.Anchor).ConfigureAwait(true);
        await ReloadAsync().ConfigureAwait(true);

        var message = $"Moved {Plural.Of(result.Moved, "viewport")} · {result.AlreadyAligned} already aligned";
        return result.Skipped == 0
            ? StatusMessage.Success(message)
            : StatusMessage.Error($"{message} · {result.Skipped} skipped (no model origin, or removed)");
    }

    /// <summary>Reloads after a model switch; a failure here only leaves the old data.</summary>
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

    private async Task<SheetManagerSnapshot> ReloadAsync()
    {
        var snapshot = await _repository.LoadAsync().ConfigureAwait(true);
        _document = snapshot.Document;
        Import.SetCatalog(snapshot.Catalog);
        Align.SetSheets(snapshot.Sheets);
        RunCommand.NotifyCanExecuteChanged();
        return snapshot;
    }

    private void OnChildChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName is nameof(SheetImportViewModel.CanApply) or nameof(ViewportAlignViewModel.CanAlign))
        {
            RunCommand.NotifyCanExecuteChanged();
        }
    }
}
