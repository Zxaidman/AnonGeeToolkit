using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Rebar;
using AnonGee.Core.Settings;
using AnonGee.Excel;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Rebar.BbsGenerator;

/// <summary>One row of the preview grid.</summary>
/// <param name="Mark">Bar mark.</param>
/// <param name="Level">Level.</param>
/// <param name="Member">Member.</param>
/// <param name="Diameter">Diameter, mm.</param>
/// <param name="Shape">Shape code.</param>
/// <param name="A">Dimension A, mm.</param>
/// <param name="B">Dimension B, mm.</param>
/// <param name="C">Dimension C, mm.</param>
/// <param name="Count">Number of bars.</param>
/// <param name="CuttingLength">Cutting length, mm.</param>
/// <param name="WeightKg">Total weight, kg.</param>
/// <param name="BarType">Bar type.</param>
/// <param name="Detail">Detail.</param>
public sealed record BarRow(string Mark, string Level, string Member, int Diameter, string Shape, int? A, int? B, int? C,
    int Count, int CuttingLength, double WeightKg, string BarType, string Detail)
{
    /// <summary>The preview row of <paramref name="r"/>.</summary>
    public static BarRow Of(BarRecord r)
    {
        ArgumentNullException.ThrowIfNull(r);
        return new(r.BarMark, r.FloorLevel, r.MemberName, r.DiameterMm, r.ShapeCode, r.Dim("A"), r.Dim("B"), r.Dim("C"),
            r.NumberOfBars, r.CuttingLengthMm, Math.Round(r.TotalWeightKg, 3), r.BarTypeName, r.BarDetail);
    }
}

/// <summary>
/// BBS Generator: read native rebar, preview the schedule, export a styled Excel workbook
/// (BBS, Calculation and Summary sheets), optionally a PDF, with revision tracking against the
/// previous export.
/// </summary>
/// <remarks>
/// Ported from the pyRevit tool (<c>ui/main_window.py</c>, 1.0.0). Reading happens in Revit
/// through <see cref="IBbsRebarReader"/>; everything after is pure (<see cref="BarScheduleBuilder"/>,
/// <see cref="RevisionTracker"/>, <see cref="BbsWorkbookBuilder"/>) and writing runs off Revit's
/// UI thread. Changing the standard re-resolves the loaded bars at once (the pyRevit tool needed
/// a reload).
/// </remarks>
public sealed partial class BbsGeneratorViewModel : ObservableObject, IRemembersChoices
{
    private readonly IBbsRebarReader _reader;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settings;
    private readonly IParameterListEditor _parameterEditor;
    private IReadOnlyList<RawBar> _rawBars = [];
    private IReadOnlyList<string> _skipped = [];
    private IReadOnlyDictionary<string, string>? _previous;
    private RevisionComparison? _comparison;
    private BarSchedule _schedule = new([], []);

    /// <summary>Creates the view model with the saved settings. Call <see cref="InitializeCommand"/> to fill the filters.</summary>
    public BbsGeneratorViewModel(IBbsRebarReader reader, IDialogService dialogs, ISettingsStore settings, IParameterListEditor parameterEditor)
    {
        _reader = reader ?? throw new ArgumentNullException(nameof(reader));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settings = settings ?? throw new ArgumentNullException(nameof(settings));
        _parameterEditor = parameterEditor ?? throw new ArgumentNullException(nameof(parameterEditor));
        ApplySettings(_settings.Load<BbsSettings>(BbsSettings.Key));
        UpdateFileName();
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = "BBS Generator";

    // ── Settings tab ─────────────────────────────────────────────────────────

    /// <summary>The supported standards.</summary>
    public IReadOnlyList<RebarStandard> Standards { get; } = RebarStandards.All;

    /// <summary>The schedule's standard.</summary>
    [ObservableProperty]
    private RebarStandard _standard = RebarStandards.IS;

    /// <summary>Bar mark candidates.</summary>
    [ObservableProperty]
    private string _paramMark = string.Empty;

    /// <summary>Bar type candidates.</summary>
    [ObservableProperty]
    private string _paramType = string.Empty;

    /// <summary>Level candidates.</summary>
    [ObservableProperty]
    private string _paramLevel = string.Empty;

    /// <summary>Cutting length candidates.</summary>
    [ObservableProperty]
    private string _paramLength = string.Empty;

    /// <summary>Quantity candidates.</summary>
    [ObservableProperty]
    private string _paramQuantity = string.Empty;

    /// <summary>Shape override candidates.</summary>
    [ObservableProperty]
    private string _paramShape = string.Empty;

    /// <summary>Member type candidates.</summary>
    [ObservableProperty]
    private string _paramMember = string.Empty;

    /// <summary>Detail candidates.</summary>
    [ObservableProperty]
    private string _paramDetail = string.Empty;

    /// <summary>BBS sheet grouping.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(OrganizePerFloor), nameof(OrganizePerMember), nameof(OrganizeBoth))]
    private BbsOrganization _organization = BbsOrganization.Both;

    /// <summary>Radio: per floor level.</summary>
    public bool OrganizePerFloor
    {
        get => Organization == BbsOrganization.PerFloor;
        set => SetIf(value, () => Organization = BbsOrganization.PerFloor);
    }

    /// <summary>Radio: per element.</summary>
    public bool OrganizePerMember
    {
        get => Organization == BbsOrganization.PerMember;
        set => SetIf(value, () => Organization = BbsOrganization.PerMember);
    }

    /// <summary>Radio: both.</summary>
    public bool OrganizeBoth
    {
        get => Organization == BbsOrganization.Both;
        set => SetIf(value, () => Organization = BbsOrganization.Both);
    }

    /// <summary>Write the BBS sheet.</summary>
    [ObservableProperty]
    private bool _includeBbsSheet = true;

    /// <summary>Write the Calculation sheet.</summary>
    [ObservableProperty]
    private bool _includeCalculationSheet = true;

    /// <summary>Write the Summary sheet.</summary>
    [ObservableProperty]
    private bool _includeSummarySheet = true;

    /// <summary>Add a Unit Wt column.</summary>
    [ObservableProperty]
    private bool _showUnitWeight;

    /// <summary>Export a PDF beside the workbook.</summary>
    [ObservableProperty]
    private bool _exportPdf;

    /// <summary>Compare with the previous export.</summary>
    [ObservableProperty]
    private bool _revisionTracking = true;

    /// <summary>The previous export.</summary>
    [ObservableProperty]
    private string _previousBbsPath = string.Empty;

    /// <summary>Result of loading the previous export's sidecar.</summary>
    [ObservableProperty]
    private string _revisionStatus = string.Empty;

    /// <summary>Project name.</summary>
    [ObservableProperty]
    private string _projectName = string.Empty;

    /// <summary>Drawing number.</summary>
    [ObservableProperty]
    private string _drawingNo = string.Empty;

    /// <summary>Prepared by.</summary>
    [ObservableProperty]
    private string _preparedBy = string.Empty;

    /// <summary>Revision.</summary>
    [ObservableProperty]
    private string _revision = "A";

    // ── Scope tab ────────────────────────────────────────────────────────────

    /// <summary>Which rebar is read.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ScopeWholeModel), nameof(ScopeActiveView), nameof(ScopeSelection))]
    private BbsScope _scope = BbsScope.WholeModel;

    /// <summary>Radio: whole model.</summary>
    public bool ScopeWholeModel
    {
        get => Scope == BbsScope.WholeModel;
        set => SetIf(value, () => Scope = BbsScope.WholeModel);
    }

    /// <summary>Radio: active view.</summary>
    public bool ScopeActiveView
    {
        get => Scope == BbsScope.ActiveView;
        set => SetIf(value, () => Scope = BbsScope.ActiveView);
    }

    /// <summary>Radio: selection.</summary>
    public bool ScopeSelection
    {
        get => Scope == BbsScope.Selection;
        set => SetIf(value, () => Scope = BbsScope.Selection);
    }

    /// <summary>Level filter. Nothing ticked means every level.</summary>
    public CheckList<string> Levels { get; } = new();

    /// <summary>Member type filter. Nothing ticked means every type.</summary>
    public CheckList<string> MemberTypes { get; } = new();

    /// <summary>Diameter filter. Nothing ticked means every diameter.</summary>
    public CheckList<int> Diameters { get; } = new();

    // ── Preview ──────────────────────────────────────────────────────────────

    /// <summary>Scheduled bars.</summary>
    public ObservableCollection<BarRow> Bars { get; } = [];

    /// <summary>Totals per diameter.</summary>
    public ObservableCollection<DiameterTotal> DiameterTotals { get; } = [];

    /// <summary>Unreadable bars and bars with no cutting length.</summary>
    public ObservableCollection<string> Warnings { get; } = [];

    /// <summary>"42 bars".</summary>
    [ObservableProperty]
    private string _totalBarsText = "0 bars";

    /// <summary>"1,234.567 kg".</summary>
    [ObservableProperty]
    private string _totalWeightText = "0.000 kg";

    /// <summary>"3 warnings".</summary>
    [ObservableProperty]
    private string _warningsText = "0 warnings";

    /// <summary>Header subtitle: model and loaded bar count.</summary>
    [ObservableProperty]
    private string _subtitle = string.Empty;

    // ── Export tab ───────────────────────────────────────────────────────────

    /// <summary>Output folder.</summary>
    [ObservableProperty]
    private string _outputFolder = string.Empty;

    /// <summary>Workbook name without extension.</summary>
    [ObservableProperty]
    private string _fileName = string.Empty;

    /// <summary>"New bars: 3".</summary>
    [ObservableProperty]
    private string _diffNewText = "New bars: —";

    /// <summary>"Changed bars: 1".</summary>
    [ObservableProperty]
    private string _diffChangedText = "Changed bars: —";

    /// <summary>"Deleted bars: 0".</summary>
    [ObservableProperty]
    private string _diffDeletedText = "Deleted bars: —";

    /// <summary>"Unchanged: 40".</summary>
    [ObservableProperty]
    private string _diffSameText = "Unchanged: —";

    /// <summary>Path of the last export.</summary>
    [ObservableProperty]
    private string _exportPath = string.Empty;

    /// <summary>Export log.</summary>
    [ObservableProperty]
    private string _log = string.Empty;

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage? _status;

    /// <summary>True while reading or exporting.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadBarsCommand), nameof(ExportCommand), nameof(RefreshFiltersCommand), nameof(EditParametersCommand))]
    private bool _isBusy;

    partial void OnStandardChanged(RebarStandard value)
    {
        UpdateFileName();
        if (_rawBars.Count > 0)
        {
            Rebuild();
        }
    }

    partial void OnProjectNameChanged(string value) => UpdateFileName();

    /// <summary>Reads the model title and the filter lists. Runs when the window opens.</summary>
    [RelayCommand]
    private async Task InitializeAsync()
    {
        IsBusy = true;
        try
        {
            Subtitle = await _reader.ActiveModelTitleAsync().ConfigureAwait(true);
            await LoadFiltersAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: loading filters failed", ex);
            Status = StatusMessage.Error($"Could not load the filters: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool NotBusy() => !IsBusy;

    /// <summary>Re-reads levels, member types and diameters (after changing parameters or models).</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task RefreshFiltersAsync()
    {
        IsBusy = true;
        try
        {
            await LoadFiltersAsync().ConfigureAwait(true);
            Status = StatusMessage.Info("Filters refreshed.");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: refreshing filters failed", ex);
            Status = StatusMessage.Error($"Could not load the filters: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Opens the list editor for one parameter field ("Mark", "Type", ...).</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task EditParametersAsync(string? field)
    {
        var (label, current) = field switch
        {
            "Mark" => ("Bar Mark", ParamMark),
            "Type" => ("Bar Type", ParamType),
            "Level" => ("Level", ParamLevel),
            "Length" => ("Length", ParamLength),
            "Quantity" => ("Quantity", ParamQuantity),
            "Shape" => ("Shape Code", ParamShape),
            "Member" => ("Member Type", ParamMember),
            "Detail" => ("Bar Details", ParamDetail),
            _ => (null, string.Empty),
        };
        if (label is null)
        {
            return;
        }

        IReadOnlyList<string> available;
        IsBusy = true;
        try
        {
            available = await _reader.LoadParameterNamesAsync().ConfigureAwait(true);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: reading parameter names failed", ex);
            available = [];
        }
        finally
        {
            IsBusy = false;
        }

        if (_parameterEditor.Edit(label, ParameterChoice.ParseList(current), available) is not { } edited)
        {
            return;
        }

        var text = ParameterChoice.JoinList(edited);
        switch (field)
        {
            case "Mark": ParamMark = text; break;
            case "Type": ParamType = text; break;
            case "Level": ParamLevel = text; break;
            case "Length": ParamLength = text; break;
            case "Quantity": ParamQuantity = text; break;
            case "Shape": ParamShape = text; break;
            case "Member": ParamMember = text; break;
            case "Detail": ParamDetail = text; break;
        }
    }

    /// <summary>Picks the previous export to compare with.</summary>
    [RelayCommand]
    private void BrowsePrevious()
    {
        var folder = Directory.Exists(OutputFolder) ? OutputFolder : null;
        if (_dialogs.OpenFile("Select Previous BBS", "Excel workbook|*.xlsx", folder) is { } path)
        {
            PreviousBbsPath = path;
        }
    }

    /// <summary>Picks the output folder.</summary>
    [RelayCommand]
    private void BrowseOutput()
    {
        if (_dialogs.PickFolder("Select output folder", Directory.Exists(OutputFolder) ? OutputFolder : null) is { } folder)
        {
            OutputFolder = folder;
        }
    }

    /// <summary>Remembers every input for next time; called when the window closes.</summary>
    public void SaveChoices() => _settings.Save(BbsSettings.Key, CurrentSettings());

    /// <summary>Puts every input back to how the tool starts, and forgets the saved ones.</summary>
    [RelayCommand]
    private void Reset()
    {
        ApplySettings(new BbsSettings());
        _settings.Save(BbsSettings.Key, new BbsSettings());
        Status = StatusMessage.Info("Back to the start");
    }

    /// <summary>Reads the rebar in scope and fills the preview.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task LoadBarsAsync()
    {
        IsBusy = true;
        Status = StatusMessage.Info("Reading rebar...");
        try
        {
            var (bars, skipped) = await _reader.ReadAsync(Scope, CurrentNames()).ConfigureAwait(true);
            _rawBars = bars;
            _skipped = skipped;
            LoadPreviousRevision();
            Rebuild();
            Status = StatusMessage.Success(string.Create(CultureInfo.CurrentCulture,
                $"Loaded {_schedule.Records.Count} bars  |  Total weight: {_schedule.TotalWeightKg:N3} kg"));
        }
        catch (OperationCanceledException)
        {
            Status = StatusMessage.Info("Reading cancelled.");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: loading bars failed", ex);
            Status = StatusMessage.Error($"Error loading bars: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Writes the workbook (and PDF and revision sidecar) for the loaded bars.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task ExportAsync()
    {
        var records = _schedule.Records;
        if (records.Count == 0)
        {
            Status = StatusMessage.Error("No bars loaded. Click 'Load Bars' first.");
            return;
        }

        if (string.IsNullOrWhiteSpace(OutputFolder) || !Directory.Exists(OutputFolder))
        {
            Status = StatusMessage.Error("Output folder is not set or does not exist.");
            return;
        }

        if (!IncludeBbsSheet && !IncludeCalculationSheet && !IncludeSummarySheet)
        {
            Status = StatusMessage.Error("Tick at least one sheet (BBS, Calculation or Summary).");
            return;
        }

        var name = string.IsNullOrWhiteSpace(FileName) ? "BBS_Export" : FileName.Trim();
        if (!name.EndsWith(".xlsx", StringComparison.OrdinalIgnoreCase))
        {
            name += ".xlsx";
        }

        if (name.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0)
        {
            Status = StatusMessage.Error("The file name contains characters Windows does not allow.");
            return;
        }

        var path = Path.Combine(OutputFolder, name);
        if (File.Exists(path) && !_dialogs.Confirm("Overwrite Confirmation", $"File already exists:\n{name}\n\nOverwrite it?", "Overwrite", MessageKind.Warning))
        {
            Status = StatusMessage.Info("Export cancelled.");
            return;
        }

        var project = new BbsProjectInfo(ProjectName.Trim(), DrawingNo.Trim(), PreparedBy.Trim(),
            DateTime.Today.ToString("dd MMM yyyy", CultureInfo.InvariantCulture), Standard.Name, Revision.Trim());
        var options = new BbsWorkbookOptions
        {
            Project = project,
            Standard = Standard,
            Organization = Organization,
            ShowUnitWeight = ShowUnitWeight,
            IncludeBbsSheet = IncludeBbsSheet,
            IncludeCalculationSheet = IncludeCalculationSheet,
            IncludeSummarySheet = IncludeSummarySheet,
            Revision = RevisionTracking ? _comparison : null,
        };
        var track = RevisionTracking;
        var pdf = ExportPdf;

        _settings.Save(BbsSettings.Key, CurrentSettings());
        Log = string.Empty;
        IsBusy = true;
        Status = StatusMessage.Info("Exporting...");
        try
        {
            if (File.Exists(path))
            {
                AppendLog($"Overwriting: {name}");
            }

            AppendLog($"Export started: {path}");
            AppendLog($"Standard: {Standard.Name}");
            AppendLog($"Bars: {records.Count}");

            // Workbook and sidecar are plain file work: off Revit's UI thread.
            await Task.Run(() => StyledWorkbookWriter.Write(path, BbsWorkbookBuilder.Build(records, options))).ConfigureAwait(true);
            AppendLog($"✓ Excel saved: {path}");

            if (track)
            {
                await Task.Run(() => RevisionTracker.Save(records, path, Standard.ShortName, project.ToMetadata())).ConfigureAwait(true);
                AppendLog("✓ Revision sidecar saved.");
            }

            if (pdf)
            {
                AppendLog("Exporting PDF...");
                var result = await ExcelPdfExporter.ExportAsync(path).ConfigureAwait(true);
                AppendLog(result.Succeeded ? $"✓ PDF saved: {result.PdfPath}" : $"⚠ {result.Message}");
            }

            ExportPath = $"Saved: {path}";
            Status = StatusMessage.Success($"Export complete — {records.Count} bars → {name}");
            OpenInExcel(path);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{Title}: export failed", ex);
            Status = StatusMessage.Error($"Export failed: {ex.Message}");
            AppendLog($"✗ ERROR EXPORTING: {ex.Message}");
        }
        finally
        {
            IsBusy = false;
        }
    }

    private void Rebuild()
    {
        // A list with every row ticked (or none) does not filter: bars on a level the list does not
        // show ("Unknown Level") stay in, which the pyRevit tool silently dropped.
        var filter = new BarFilter(
            Partial(Levels)?.ToHashSet(StringComparer.Ordinal),
            Partial(MemberTypes)?.ToHashSet(StringComparer.Ordinal),
            Partial(Diameters)?.ToHashSet());
        _schedule = BarScheduleBuilder.Build(_rawBars, Standard, filter);
        _comparison = _previous is null ? null : RevisionTracker.Compare(_schedule.Records, _previous);

        Bars.Clear();
        foreach (var record in _schedule.Records)
        {
            Bars.Add(BarRow.Of(record));
        }

        DiameterTotals.Clear();
        foreach (var total in BbsLayout.ByDiameter(_schedule.Records))
        {
            DiameterTotals.Add(total);
        }

        Warnings.Clear();
        foreach (var warning in _skipped.Concat(_schedule.Warnings))
        {
            Warnings.Add(warning);
        }

        TotalBarsText = $"{_schedule.Records.Count} bars";
        TotalWeightText = string.Create(CultureInfo.CurrentCulture, $"{_schedule.TotalWeightKg:N3} kg");
        WarningsText = $"{Warnings.Count} warnings";
        Subtitle = $"{_schedule.Records.Count} bars loaded";

        if (_comparison is { } comparison)
        {
            var diff = comparison.Summary;
            DiffNewText = $"New bars: {diff.New}";
            DiffChangedText = $"Changed bars: {diff.Changed}";
            DiffDeletedText = $"Deleted bars: {diff.Deleted}";
            DiffSameText = $"Unchanged: {diff.Same}";
            RevisionStatus = $"Revision diff loaded — {diff.New} new, {diff.Changed} changed, {diff.Deleted} deleted";
        }
        else
        {
            DiffNewText = "New bars: —";
            DiffChangedText = "Changed bars: —";
            DiffDeletedText = "Deleted bars: —";
            DiffSameText = "Unchanged: —";
        }

        UpdateFileName();
    }

    private static IReadOnlyList<T>? Partial<T>(CheckList<T> list) =>
        list.CheckedCount > 0 && list.CheckedCount < list.Items.Count ? list.CheckedValues : null;

    private void LoadPreviousRevision()
    {
        _previous = null;
        var path = PreviousBbsPath.Trim();
        if (!RevisionTracking || path.Length == 0)
        {
            RevisionStatus = string.Empty;
            return;
        }

        _previous = RevisionTracker.LoadPrevious(path);
        if (_previous is null)
        {
            RevisionStatus = "⚠ Previous BBS sidecar (.bbs_rev) not found beside that file.";
        }
    }

    private async Task LoadFiltersAsync()
    {
        var options = await _reader.LoadFilterOptionsAsync(CurrentNames()).ConfigureAwait(true);
        Levels.Reset(options.Levels.Select(l => new SelectableItem<string>(l, l, isChecked: true)), keepOrder: true);
        MemberTypes.Reset(options.MemberTypes.Select(m => new SelectableItem<string>(m, m, isChecked: true)), keepOrder: true);
        Diameters.Reset(options.Diameters.Select(d => new SelectableItem<int>(d, BarRecord.DiameterLabelOf(d), isChecked: true)), keepOrder: true);
    }

    private BbsParameterNames CurrentNames() => new(
        ParameterChoice.ParseList(ParamMark),
        ParameterChoice.ParseList(ParamType),
        ParameterChoice.ParseList(ParamLevel),
        ParameterChoice.ParseList(ParamLength),
        ParameterChoice.ParseList(ParamQuantity),
        ParameterChoice.ParseList(ParamShape),
        ParameterChoice.ParseList(ParamMember),
        ParameterChoice.ParseList(ParamDetail));

    private void UpdateFileName() => FileName = BbsLayout.DefaultFileName(ProjectName, Standard, DateTime.Today);

    private void AppendLog(string line) => Log += line + Environment.NewLine;

    private static void OpenInExcel(string path)
    {
        try
        {
            using var process = Process.Start(new ProcessStartInfo(path) { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is Win32Exception or InvalidOperationException or FileNotFoundException)
        {
            // No program is registered for .xlsx: the file is saved, opening it is a convenience.
            FileLog.Info($"BBS Generator: could not open {path}: {ex.Message}");
        }
    }

    private static void SetIf(bool value, Action apply)
    {
        if (value)
        {
            apply();
        }
    }

    private void ApplySettings(BbsSettings s)
    {
        Standard = RebarStandards.All.FirstOrDefault(x => string.Equals(x.ShortName, s.Standard, StringComparison.OrdinalIgnoreCase)) ?? RebarStandards.IS;
        ParamMark = s.ParamMark;
        ParamType = s.ParamType;
        ParamLevel = s.ParamLevel;
        ParamLength = s.ParamLength;
        ParamQuantity = s.ParamQuantity;
        ParamShape = s.ParamShape;
        ParamMember = s.ParamMember;
        ParamDetail = s.ParamDetail;
        ShowUnitWeight = s.ShowUnitWeight;
        ExportPdf = s.ExportPdf;
        RevisionTracking = s.RevisionTracking;
        IncludeBbsSheet = s.BbsSheet;
        IncludeCalculationSheet = s.CalculationSheet;
        IncludeSummarySheet = s.SummarySheet;
        ProjectName = s.ProjectName;
        DrawingNo = s.DrawingNo;
        PreparedBy = s.PreparedBy;
        Revision = s.Revision;
        PreviousBbsPath = s.PreviousBbsPath;
        OutputFolder = s.OutputFolder;
        Scope = s.Scope;
        Organization = s.Organization;
    }

    private BbsSettings CurrentSettings() => new()
    {
        Standard = Standard.ShortName,
        ParamMark = ParamMark.Trim(),
        ParamType = ParamType.Trim(),
        ParamLevel = ParamLevel.Trim(),
        ParamLength = ParamLength.Trim(),
        ParamQuantity = ParamQuantity.Trim(),
        ParamShape = ParamShape.Trim(),
        ParamMember = ParamMember.Trim(),
        ParamDetail = ParamDetail.Trim(),
        ShowUnitWeight = ShowUnitWeight,
        ExportPdf = ExportPdf,
        RevisionTracking = RevisionTracking,
        BbsSheet = IncludeBbsSheet,
        CalculationSheet = IncludeCalculationSheet,
        SummarySheet = IncludeSummarySheet,
        ProjectName = ProjectName.Trim(),
        DrawingNo = DrawingNo.Trim(),
        PreparedBy = PreparedBy.Trim(),
        Revision = Revision.Trim(),
        PreviousBbsPath = PreviousBbsPath.Trim(),
        OutputFolder = OutputFolder.Trim(),
        Scope = Scope,
        Organization = Organization,
    };
}
