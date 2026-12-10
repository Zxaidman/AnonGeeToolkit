using System.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Essentials.ExportSchedule;

/// <summary>
/// Export Schedule window: tick schedules, set options, export them to one Excel workbook.
/// </summary>
/// <remarks>
/// Behaviour matches <c>Action.stack/Export Schedule.pushbutton</c> (1.0.0): every schedule
/// starts ticked; after a clean export the workbook opens and the window closes. When a PDF was
/// asked for but skipped, the window stays open so the reason stays visible.
/// </remarks>
public sealed partial class ExportScheduleViewModel : ObservableObject
{
    /// <summary>Window and dialog title.</summary>
    public const string Title = "Export Schedule";

    private readonly IScheduleRepository _repository;
    private readonly IScheduleWorkbookExporter _exporter;
    private readonly IDialogService _dialogs;
    private ScheduleSnapshot? _snapshot;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public ExportScheduleViewModel(IScheduleRepository repository, IScheduleWorkbookExporter exporter, IDialogService dialogs)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _exporter = exporter ?? throw new ArgumentNullException(nameof(exporter));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Schedules.CheckedChanged += (_, _) => ExportCommand.NotifyCanExecuteChanged();
    }

    /// <summary>Raised after a clean export, when the window should close.</summary>
    public event EventHandler? CloseRequested;

    /// <summary>Every exportable schedule, by view id, searchable and tickable.</summary>
    public CheckList<long> Schedules { get; } = new();

    /// <summary>Remove unit suffixes (mm, m², kg...) and store numbers as numbers.</summary>
    [ObservableProperty]
    private bool _stripUnits = true;

    /// <summary>Unhide hidden schedule fields for the export (the model is left unchanged).</summary>
    [ObservableProperty]
    private bool _includeHidden;

    /// <summary>Shade every other row.</summary>
    [ObservableProperty]
    private bool _zebraShading = true;

    /// <summary>Also save a PDF next to the workbook (needs Microsoft Excel).</summary>
    [ObservableProperty]
    private bool _savePdf;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading schedules...");

    /// <summary>True while Revit or Excel is working.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private bool _isBusy;

    /// <summary>Lists the active model's schedules.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        IsBusy = true;
        try
        {
            await ReloadAsync().ConfigureAwait(true);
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

    private bool CanExport() => !IsBusy && Schedules.CheckedCount > 0;

    /// <summary>Asks where to save, then exports the ticked schedules.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        var ids = Schedules.CheckedValues;
        if (ids.Count == 0 || _snapshot is null)
        {
            Status = StatusMessage.Error("Select at least one schedule.");
            return;
        }

        var path = _dialogs.SaveFile("Export Schedules — Select Save Location", "Excel Workbook (*.xlsx)|*.xlsx", $"{_snapshot.ModelTitle}_Schedules.xlsx");
        if (path is null)
        {
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info($"Exporting {Plural.Of(ids.Count, "schedule")}...");
        try
        {
            var tables = await _repository.ReadAsync(_snapshot.Document, ids, IncludeHidden).ConfigureAwait(true);
            var result = await _exporter.WriteAsync(path, tables, new ScheduleExportOptions(StripUnits, ZebraShading, SavePdf)).ConfigureAwait(true);
            if (result.PdfSkipped)
            {
                Status = StatusMessage.Error(result.Message);
                _exporter.Open(path);
                return;
            }

            Status = StatusMessage.Success(result.Message);
            _exporter.Open(path);
            CloseRequested?.Invoke(this, EventArgs.Empty);
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
            await TryReloadAsync().ConfigureAwait(true);
        }
        catch (IOException ex)
        {
            FileLog.Error($"{Title}: writing {path} failed", ex);
            Status = StatusMessage.Error($"Could not write the file. Is it open in Excel? {ex.Message}");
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

    private async Task ReloadAsync()
    {
        _snapshot = await _repository.LoadAsync().ConfigureAwait(true);
        Schedules.Reset(_snapshot.Schedules.Select(s => new SelectableItem<long>(s.Id, s.Name, isChecked: true)), keepOrder: true);
        Status = _snapshot.Schedules.Count == 0
            ? StatusMessage.Error("No exportable schedules. Schedules need more than 3 data rows and must not be templates.")
            : StatusMessage.Info($"{Plural.Of(_snapshot.Schedules.Count, "schedule")} loaded — check and export");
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
}
