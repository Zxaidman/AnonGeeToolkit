using System.Collections.ObjectModel;
using System.Globalization;
using System.IO;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using AnonGee.Excel;
using AnonGee.Features.Modeling.Shared.Builders;
using AnonGee.Revit.Documents;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Modeling.RcAutomation;

/// <summary>One row of the findings grid: a workbook issue, or a planned host.</summary>
/// <param name="Severity">Error / Warning / Info, or the host's plan status.</param>
/// <param name="Sheet">The sheet, or the host's category.</param>
/// <param name="Row">The 1-based row, or "".</param>
/// <param name="Column">The column, or the host's type mark.</param>
/// <param name="Message">What was found.</param>
public sealed record FindingRow(string Severity, string Sheet, string Row, string Column, string Message);

/// <summary>
/// RC Automation window: load and validate a schedule, probe the model, plan, then create as
/// one undo step. Nothing is written until Create.
/// </summary>
/// <remarks>Behaviour matches the RC Automation pushbutton <c>script.py</c> (0.7.0).</remarks>
public sealed partial class RcAutomationViewModel : ObservableObject
{
    private const string Title = "AnonGee · RC Automation";

    private readonly IRcAutomationService _service;
    private readonly IDialogService _dialogs;
    private readonly Func<string, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>> _readWorkbook;
    private WorkbookData? _workbook;
    private IReadOnlyList<ScheduleIssue> _issues = [];
    private RcProbe? _probe;
    private RcPlan? _plan;
    private DocumentKey? _planDocument;
    private RcRunResult? _lastResult;
    private bool _createdAnything;

    /// <summary>Creates the view model.</summary>
    /// <param name="service">Model access.</param>
    /// <param name="dialogs">Dialogs.</param>
    /// <param name="readWorkbook">Reads every sheet of an .xlsx/.xlsm; defaults to <see cref="WorkbookReader.ReadAll"/>.</param>
    public RcAutomationViewModel(
        IRcAutomationService service,
        IDialogService dialogs,
        Func<string, IReadOnlyDictionary<string, IReadOnlyList<IReadOnlyList<string>>>>? readWorkbook = null)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _readWorkbook = readWorkbook ?? WorkbookReader.ReadAll;
    }

    /// <summary>The modes, as the Mode box lists them.</summary>
    public IReadOnlyList<string> Modes { get; } = RcWorkbook.Modes.Select(RcWorkbook.Label).ToList();

    /// <summary>The identity parameter choices, as the Parameters box lists them.</summary>
    public IReadOnlyList<string> ParameterModes { get; } = IdentityParameters.ModeLabels;

    /// <summary>The tool version shown in the header.</summary>
    public string Version { get; } = RcRunText.Version;

    /// <summary>The grid: workbook findings after Load, planned hosts after Plan.</summary>
    public ObservableCollection<FindingRow> Findings { get; } = [];

    /// <summary>Path of the schedule (workbook, delimited text, or a folder of sheets).</summary>
    [ObservableProperty]
    private string _workbookPath = string.Empty;

    /// <summary>Index into <see cref="Modes"/>.</summary>
    [ObservableProperty]
    private int _selectedModeIndex;

    /// <summary>Index into <see cref="ParameterModes"/>. Defaults to "Fill where present", the conservative choice.</summary>
    [ObservableProperty]
    private int _selectedParameterModeIndex;

    /// <summary>Rebuild bars this tool placed earlier in footings that already carry reinforcement.</summary>
    [ObservableProperty]
    private bool _replace;

    /// <summary>Side panel heading.</summary>
    [ObservableProperty]
    private string _sidePanelTitle = "Model probe";

    /// <summary>Side panel text (probe, plan or result).</summary>
    [ObservableProperty]
    private string _sidePanelText = "Load a workbook, then Probe model.";

    /// <summary>Footer: error count.</summary>
    [ObservableProperty]
    private string _errorCount = "0 errors";

    /// <summary>Footer: warning count.</summary>
    [ObservableProperty]
    private string _warningCount = "0 warnings";

    /// <summary>Footer: note count.</summary>
    [ObservableProperty]
    private string _infoCount = "0 notes";

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Pick a schedule, then Load and validate.");

    /// <summary>True while a call is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(LoadCommand), nameof(ProbeCommand), nameof(PlanCommand), nameof(CreateCommand), nameof(ClearCommand))]
    private bool _isBusy;

    private RcMode SelectedMode => RcWorkbook.Modes[Math.Clamp(SelectedModeIndex, 0, RcWorkbook.Modes.Count - 1)];

    private IdentityParameterMode SelectedParameterMode =>
        (IdentityParameterMode)Math.Clamp(SelectedParameterModeIndex, 0, IdentityParameters.ModeLabels.Count - 1);

    /// <summary>Picks a workbook from disk.</summary>
    [RelayCommand]
    private void Browse()
    {
        var path = _dialogs.OpenFile($"{Title} — select a schedule", "Excel workbook (*.xlsx;*.xlsm)|*.xlsx;*.xlsm|All files (*.*)|*.*");
        if (!string.IsNullOrEmpty(path))
        {
            WorkbookPath = path;
            Status = StatusMessage.Info($"Selected {Path.GetFileName(path)}");
        }
    }

    private bool NotBusy() => !IsBusy;

    /// <summary>Reads and validates the workbook. Touches nothing in the model.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task LoadAsync()
    {
        var path = (WorkbookPath ?? string.Empty).Trim();
        var mode = SelectedMode;
        IsBusy = true;
        Status = StatusMessage.Info("Reading the workbook…");
        try
        {
            (_workbook, _issues) = await Task.Run(() => Read(path, mode)).ConfigureAwait(true);
        }
#pragma warning disable CA1031 // A traceback in a modeless window is a support call: anything the reader throws becomes a row.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("RC Automation: the workbook could not be read", ex);
            _workbook = null;
            _issues = [ScheduleIssue.Error($"The workbook could not be read: {ex.Message}")];
        }
        finally
        {
            IsBusy = false;
        }

        ForgetPlan();
        ShowIssues();
        var (text, isError) = RcRunText.DescribeWorkbook(_workbook, _issues, mode);
        Status = isError ? StatusMessage.Error(text) : StatusMessage.Success(text);
    }

    /// <summary>Reads the open model and reports what the workbook needs from it. Read-only.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task ProbeAsync()
    {
        IsBusy = true;
        Status = StatusMessage.Info("Reading the model on Revit's thread…");
        try
        {
            _probe = await _service.ProbeAsync().ConfigureAwait(true);
            SidePanelTitle = "Model probe";
            SidePanelText = RcRunText.ProbeText(_probe, _workbook, SelectedMode);
            Status = StatusMessage.Success("Model read. Nothing was written.");
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("RC Automation: probe failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Works out what would be built or reinforced, and why anything is skipped. Writes nothing.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task PlanAsync()
    {
        if (_workbook is null || _workbook.IsEmpty())
        {
            Status = StatusMessage.Error("Load a workbook first.");
            return;
        }

        if (ScheduleIssues.HasErrors(_issues))
        {
            Status = StatusMessage.Error("The workbook has errors — fix those before planning.");
            return;
        }

        var mode = SelectedMode;
        if (!RcRunText.CanBuild(mode))
        {
            Status = StatusMessage.Error(RcRunText.ModeNotBuilt(mode));
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info(mode == RcMode.CreateAll ? "Working out what would be built…" : "Working out what each footing would get…");
        try
        {
            (_planDocument, _plan) = await _service.PlanAsync(_workbook, mode, Replace).ConfigureAwait(true);
            Findings.Clear();
            foreach (var (row, message) in RcRunText.PlanGridRows(_plan))
            {
                Findings.Add(new FindingRow(row.Status, row.Category, string.Empty, row.TypeMark, message));
            }

            SidePanelTitle = "Plan";
            SidePanelText = RcRunText.PlanText(_plan);
            var (text, isError) = RcRunText.PlanStatus(_plan);
            Status = isError ? StatusMessage.Error(text) : StatusMessage.Success(text);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("RC Automation: plan failed", ex);
            ForgetPlan();
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanCreate() => !IsBusy && _plan is { CanCreate: true };

    /// <summary>Asks, then builds exactly what the plan showed, as one undo step.</summary>
    [RelayCommand(CanExecute = nameof(CanCreate))]
    private async Task CreateAsync()
    {
        if (_plan is null || _planDocument is null || _plan.Creating == 0)
        {
            Status = StatusMessage.Error("Plan first — there is nothing to create.");
            return;
        }

        if (_plan.MissingBarTypes.Count > 0)
        {
            Status = StatusMessage.Error($"These bar sizes have no RebarBarType in the model: {string.Join(", ", _plan.MissingBarTypes)}. Load them and plan again.");
            return;
        }

        if (!_dialogs.Confirm(Title, RcRunText.ConfirmCreate(_plan, Replace), "Create"))
        {
            Status = StatusMessage.Info("Nothing was written.");
            return;
        }

        IsBusy = true;
        Status = StatusMessage.Info("Building — Revit is busy until it is done…");
        try
        {
            var result = await _service.CreateAsync(_planDocument, Replace, SelectedParameterMode).ConfigureAwait(true);
            ForgetPlan();
            _createdAnything = true;
            _lastResult = result;
            var (text, isError) = RcRunText.ResultStatus(result);
            Status = isError ? StatusMessage.Error(text) : StatusMessage.Success(text);
            SidePanelTitle = "Result";
            SidePanelText = string.Join("\n", RcRunText.ResultLines(result));
        }
        catch (ModelChangedException ex)
        {
            ForgetPlan();
            Status = StatusMessage.Error(ex.Message);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error("RC Automation: create failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    /// <summary>Writes the findings, the run and the probe to "&lt;workbook&gt;_rc_report.txt" beside the workbook (UTF-8).</summary>
    [RelayCommand]
    private void Export()
    {
        if (_issues.Count == 0)
        {
            Status = StatusMessage.Error("Nothing to export yet — load a workbook first.");
            return;
        }

        var path = (WorkbookPath ?? string.Empty).Trim();
        var folder = Path.GetDirectoryName(path);
        if (string.IsNullOrEmpty(folder))
        {
            folder = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        }

        var target = Path.Combine(folder, RcRunText.ReportFileName(path));
        try
        {
            // Explicit UTF-8: the report is full of dashes and arrows.
            File.WriteAllText(target, RcRunText.Report(path, SelectedMode, _issues, _lastResult, _probe, _workbook, _createdAnything), new System.Text.UTF8Encoding(false));
            Status = StatusMessage.Success($"Report written to {target}");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
        {
            FileLog.Error("RC Automation: report not written", ex);
            Status = StatusMessage.Error($"Could not write the report: {ex.Message}");
        }
    }

    /// <summary>Empties the grid and the side panel.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private void Clear()
    {
        _workbook = null;
        _issues = [];
        _probe = null;
        ForgetPlan();
        Findings.Clear();
        SidePanelTitle = "Model probe";
        SidePanelText = "Load a workbook, then Probe model.";
        ShowCounts();
        Status = StatusMessage.Info("Cleared.");
    }

    // A plan belongs to the mode it was made in; changing mode drops it rather than leaving
    // Create armed with the wrong answer.
    partial void OnSelectedModeIndexChanged(int value) => ForgetPlan();

    private (WorkbookData Data, IReadOnlyList<ScheduleIssue> Issues) Read(string path, RcMode mode)
    {
        var (data, issues) = ScheduleReader.Load(path, mode, _readWorkbook);
        if (!ScheduleIssues.HasErrors(issues))
        {
            issues = [.. issues, .. ScheduleValidator.Validate(data, mode)];
        }

        return (data, ScheduleIssues.Sort(issues));
    }

    private void ForgetPlan()
    {
        _plan = null;
        _planDocument = null;
        _service.Forget();
        CreateCommand.NotifyCanExecuteChanged();
    }

    private void ShowIssues()
    {
        Findings.Clear();
        foreach (var issue in _issues)
        {
            Findings.Add(new FindingRow(issue.SeverityText, issue.Sheet ?? string.Empty,
                issue.Row?.ToString(CultureInfo.InvariantCulture) ?? string.Empty, issue.Column ?? string.Empty, issue.Message));
        }

        ShowCounts();
    }

    private void ShowCounts() => (ErrorCount, WarningCount, InfoCount) = RcRunText.Counts(_issues);
}
