using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Windows.Data;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.ParameterSync;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Data.ParameterSync;

/// <summary>
/// Parameter Sync with Excel: export a schedule's or a category's parameters to a workbook,
/// edit it in Excel, then import it back through a preview that shows every change, conflict
/// and problem before anything is written.
/// </summary>
/// <remarks>
/// The preview and Apply share one <see cref="SyncPlan"/>, so Apply writes exactly the ticked
/// lines the preview shows, in one transaction (one Ctrl+Z). After Apply the workbook is
/// compared again, so the preview always shows what is still different.
/// </remarks>
public sealed partial class ParameterSyncViewModel : ObservableObject
{
    /// <summary>Window and dialog title.</summary>
    public const string Title = "Parameter Sync";

    private const string WorkbookFilter = "Excel workbook (*.xlsx;*.xlsm)|*.xlsx;*.xlsm";

    private readonly IParameterSyncRepository _repository;
    private readonly IParameterSyncWorkbook _workbook;
    private readonly IDialogService _dialogs;
    private SyncSources? _sources;
    private IReadOnlyList<SyncParameterChoice> _choices = [];
    private int _loadVersion;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public ParameterSyncViewModel(IParameterSyncRepository repository, IParameterSyncWorkbook workbook, IDialogService dialogs)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _workbook = workbook ?? throw new ArgumentNullException(nameof(workbook));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        Parameters.CheckedChanged += (_, _) => ExportCommand.NotifyCanExecuteChanged();
        PreviewView = CollectionViewSource.GetDefaultView(Preview);
        PreviewView.Filter = o => o is SyncChangeRow row && IsShown(row);
    }

    /// <summary>Schedules or categories offered by <see cref="SourceKind"/>.</summary>
    public ObservableCollection<NamedItem> Sources { get; } = [];

    /// <summary>Parameters of the chosen source, by column key; ticked ones are exported.</summary>
    public CheckList<string> Parameters { get; } = new();

    /// <summary>Every line of the import preview.</summary>
    public ObservableCollection<SyncChangeRow> Preview { get; } = [];

    /// <summary><see cref="Preview"/> filtered by the Changes / Conflicts / Problems chips.</summary>
    public ICollectionView PreviewView { get; }

    /// <summary>Export from a schedule or from a category.</summary>
    [ObservableProperty]
    private SyncSourceKind _sourceKind = SyncSourceKind.Schedule;

    /// <summary>The schedule or category to export.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand))]
    private NamedItem? _selectedSource;

    /// <summary>The workbook being imported, or empty.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RecheckCommand))]
    private string _importPath = string.Empty;

    /// <summary>"12 changes · 1 conflict · 2 problems", or what to do next.</summary>
    [ObservableProperty]
    private string _previewText = "Open an edited workbook to see what would change.";

    /// <summary>Workbook and model notes (no baseline, another model, skipped rows).</summary>
    [ObservableProperty]
    private string _warningText = string.Empty;

    /// <summary>Show lines that will be written.</summary>
    [ObservableProperty]
    private bool _showChanges = true;

    /// <summary>Show conflicts.</summary>
    [ObservableProperty]
    private bool _showConflicts = true;

    /// <summary>Show lines that cannot be written.</summary>
    [ObservableProperty]
    private bool _showProblems = true;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Loading...");

    /// <summary>True while Revit or a file is working.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ExportCommand), nameof(OpenWorkbookCommand), nameof(RecheckCommand), nameof(ApplyCommand))]
    private bool _isBusy;

    /// <summary>"Changes 12" for the chip.</summary>
    public string ChangesChip => $"Changes {Preview.Count(r => r.Change.Status == SyncChangeStatus.Change)}";

    /// <summary>"Conflicts 1" for the chip.</summary>
    public string ConflictsChip => $"Conflicts {Preview.Count(r => r.Change.Status == SyncChangeStatus.Conflict)}";

    /// <summary>"Problems 2" for the chip.</summary>
    public string ProblemsChip => $"Problems {Preview.Count(r => !r.CanTick)}";

    /// <summary>The plan of the last comparison.</summary>
    public SyncPlan? Plan { get; private set; }

    /// <summary>Lists the active model's schedules and categories.</summary>
    [RelayCommand]
    private async Task LoadAsync()
    {
        await RunAsync(async () =>
        {
            _sources = await _repository.LoadSourcesAsync().ConfigureAwait(true);
            FillSources();
            Status = StatusMessage.Info($"{Plural.Of(_sources.Schedules.Count, "schedule")} · {Plural.Of(_sources.Categories.Count, "category", "categories")}");
        }).ConfigureAwait(true);
    }

    private bool CanExport() => !IsBusy && SelectedSource is not null && Parameters.CheckedCount > 0;

    /// <summary>Asks where to save, then writes the ticked parameters of the source to a workbook and opens it.</summary>
    [RelayCommand(CanExecute = nameof(CanExport))]
    private async Task ExportAsync()
    {
        if (_sources is null || SelectedSource is not { } item)
        {
            return;
        }

        var keys = Parameters.CheckedValues.ToHashSet(StringComparer.Ordinal);
        var columns = _choices.Where(c => keys.Contains(c.Column.Key)).Select(c => c.Column).ToList();
        var path = _dialogs.SaveFile($"{Title} — Export", WorkbookFilter, $"{SafeFileName(_sources.ModelTitle)} - {SafeFileName(item.Name)}.xlsx");
        if (path is null)
        {
            return;
        }

        await RunAsync(async () =>
        {
            Status = StatusMessage.Info($"Reading {Plural.Of(columns.Count, "parameter")}...");
            var table = await _repository.ReadAsync(_sources.Document, Source(item), columns).ConfigureAwait(true);
            await _workbook.WriteAsync(path, table).ConfigureAwait(true);
            Status = StatusMessage.Success($"Exported {Plural.Of(table.Rows.Count, "element")} × {Plural.Of(columns.Count, "parameter")} to {Path.GetFileName(path)}");
            ImportPath = path;
            _workbook.Open(path);
        }, path).ConfigureAwait(true);
    }

    private bool CanOpen() => !IsBusy;

    /// <summary>Asks for an edited workbook and compares it with the model.</summary>
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenWorkbookAsync()
    {
        var folder = ImportPath.Length > 0 ? Path.GetDirectoryName(ImportPath) : null;
        var path = _dialogs.OpenFile($"{Title} — Import", WorkbookFilter, folder);
        if (path is null)
        {
            return;
        }

        ImportPath = path;
        await CompareAsync().ConfigureAwait(true);
    }

    private bool CanRecheck() => !IsBusy && ImportPath.Length > 0;

    /// <summary>Reads the workbook again (after saving it in Excel) and refreshes the preview.</summary>
    [RelayCommand(CanExecute = nameof(CanRecheck))]
    private Task RecheckAsync() => CompareAsync();

    private bool CanApply() => !IsBusy && Preview.Any(r => r.IsChecked && r.CanTick);

    /// <summary>Writes the ticked lines in one transaction, then compares again.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (_sources is null)
        {
            return;
        }

        var ticked = Preview.Where(r => r.IsChecked && r.CanTick).Select(r => r.Change).ToList();
        var conflicts = ticked.Count(c => c.Status == SyncChangeStatus.Conflict);
        var elements = ticked.Select(c => c.TargetId).Distinct().Count();
        var message = $"Write {Plural.Of(ticked.Count, "value")} to {Plural.Of(elements, "element")}?"
            + (conflicts > 0 ? $"\n\n{Plural.Of(conflicts, "conflict")} will overwrite a change made in Revit since the export." : string.Empty)
            + "\n\nOne Ctrl+Z undoes it all.";
        if (!_dialogs.Confirm(Title, message, "Apply"))
        {
            return;
        }

        await RunAsync(async () =>
        {
            Status = StatusMessage.Info($"Writing {Plural.Of(ticked.Count, "value")}...");
            var result = await _repository.ApplyAsync(_sources.Document, ticked).ConfigureAwait(true);
            await CompareCoreAsync().ConfigureAwait(true);
            var text = $"Wrote {Plural.Of(result.Written, "value")}";
            if (result.Failures.Count > 0)
            {
                FileLog.Info($"{Title}: refused: {string.Join("; ", result.Failures)}");
                Status = StatusMessage.Error($"{text}; {result.Failures.Count} refused: {result.Failures[0]}");
            }
            else
            {
                Status = StatusMessage.Success(result.Warnings.Count > 0 ? $"{text} ({Plural.Of(result.Warnings.Count, "Revit warning")})" : text);
            }
        }).ConfigureAwait(true);
    }

    /// <summary>Ticks every conflict shown, to overwrite Revit's later changes with the workbook's values.</summary>
    [RelayCommand]
    private void TickConflicts()
    {
        foreach (var row in Preview.Where(r => r.Change.Status == SyncChangeStatus.Conflict && r.CanTick))
        {
            row.IsChecked = true;
        }
    }

    partial void OnSourceKindChanged(SyncSourceKind value) => FillSources();

    partial void OnSelectedSourceChanged(NamedItem? value) => _ = LoadParametersAsync(value);

    partial void OnShowChangesChanged(bool value) => PreviewView.Refresh();

    partial void OnShowConflictsChanged(bool value) => PreviewView.Refresh();

    partial void OnShowProblemsChanged(bool value) => PreviewView.Refresh();

    private bool IsShown(SyncChangeRow row) => row.Change.Status switch
    {
        SyncChangeStatus.Change => ShowChanges,
        SyncChangeStatus.Conflict => ShowConflicts,
        _ => ShowProblems,
    };

    private void FillSources()
    {
        Sources.Clear();
        if (_sources is not null)
        {
            foreach (var item in SourceKind == SyncSourceKind.Schedule ? _sources.Schedules : _sources.Categories)
            {
                Sources.Add(item);
            }
        }

        SelectedSource = Sources.FirstOrDefault();
    }

    private SyncSource Source(NamedItem item) => new(SourceKind, item.Id, item.Name);

    /// <summary>Lists the source's parameters. A newer pick cancels an older one's result.</summary>
    private async Task LoadParametersAsync(NamedItem? item)
    {
        var version = ++_loadVersion;
        _choices = [];
        Parameters.Reset([]);
        if (_sources is null || item is null)
        {
            return;
        }

        try
        {
            var choices = await _repository.LoadParametersAsync(_sources.Document, Source(item)).ConfigureAwait(true);
            if (version != _loadVersion)
            {
                return;
            }

            _choices = choices;
            Parameters.SearchText = string.Empty;
            Parameters.Reset(choices.Select(c => new SelectableItem<string>(c.Column.Key, c.Column.Name, Detail(c.Column), c.Suggested)), keepOrder: true);
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping here would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: listing parameters failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
    }

    private static string Detail(SyncColumn column)
    {
        var parts = new List<string>(3);
        if (column.IsType)
        {
            parts.Add("Type");
        }

        if (column.Unit.Length > 0)
        {
            parts.Add(column.Unit);
        }

        if (column.IsReadOnly)
        {
            parts.Add("Read-only");
        }

        return string.Join(" · ", parts);
    }

    private Task CompareAsync() => RunAsync(CompareCoreAsync, ImportPath);

    private async Task CompareCoreAsync()
    {
        if (_sources is null || ImportPath.Length == 0)
        {
            return;
        }

        Status = StatusMessage.Info($"Comparing {Path.GetFileName(ImportPath)} with the model...");
        var import = await _workbook.ReadAsync(ImportPath).ConfigureAwait(true);
        var current = await _repository.ReadCurrentAsync(_sources.Document, import).ConfigureAwait(true);
        var plan = SyncDiff.Compare(import, current);
        ShowPlan(plan);
        Status = plan.Changes.Count == 0
            ? StatusMessage.Success($"{Path.GetFileName(ImportPath)} matches the model")
            : StatusMessage.Info($"{Path.GetFileName(ImportPath)}: {plan.Summary}");
    }

    private void ClearPreview()
    {
        foreach (var old in Preview)
        {
            old.PropertyChanged -= OnRowChanged;
        }

        Preview.Clear();
        Plan = null;
        WarningText = string.Empty;
        NotifyPreviewChanged();
    }

    private void ShowPlan(SyncPlan plan)
    {
        ClearPreview();
        Plan = plan;
        foreach (var change in plan.Changes)
        {
            var row = new SyncChangeRow(change);
            row.PropertyChanged += OnRowChanged;
            Preview.Add(row);
        }

        PreviewText = plan.Changes.Count == 0
            ? $"Nothing to change · {Plural.Of(plan.Unchanged, "value")} already match"
            : plan.KeptFromModel > 0
                ? $"{plan.Summary} · {Plural.Of(plan.KeptFromModel, "later Revit edit")} kept"
                : plan.Summary;
        WarningText = string.Join(" ", plan.Warnings);
        NotifyPreviewChanged();
    }

    private void NotifyPreviewChanged()
    {
        OnPropertyChanged(nameof(ChangesChip));
        OnPropertyChanged(nameof(ConflictsChip));
        OnPropertyChanged(nameof(ProblemsChip));
        ApplyCommand.NotifyCanExecuteChanged();
    }

    private void OnRowChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(SyncChangeRow.IsChecked))
        {
            ApplyCommand.NotifyCanExecuteChanged();
        }
    }

    /// <summary>Runs <paramref name="work"/> with the busy flag, turning every failure into a status line.</summary>
    private async Task RunAsync(Func<Task> work, string? path = null)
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
        catch (SyncFormatException ex)
        {
            Status = StatusMessage.Error(ex.Message);
        }
        catch (IOException ex)
        {
            FileLog.Error($"{Title}: file access failed for {path}", ex);
            Status = StatusMessage.Error($"Could not use {Path.GetFileName(path)}. Is it open in Excel with unsaved changes or locked? {ex.Message}");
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

    /// <summary>Reloads the sources after a model switch; a failure here only leaves the old lists.</summary>
    private async Task TryReloadAsync()
    {
        try
        {
            _sources = await _repository.LoadSourcesAsync().ConfigureAwait(true);
            FillSources();
            ClearPreview();
            PreviewText = "The model changed. Open the workbook again to compare it with this model.";
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reload failed", ex);
        }
    }

    private static string SafeFileName(string name)
    {
        var invalid = Path.GetInvalidFileNameChars();
        var clean = new string((name ?? string.Empty).Select(c => invalid.Contains(c) ? '_' : c).ToArray()).Trim();
        return clean.Length == 0 ? "Model" : clean;
    }
}
