using System.Globalization;
using System.IO;
using System.Text;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Levels;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Structural.AutoLevel;

/// <summary>The window's tabs, in order.</summary>
public enum AutoLevelTab
{
    /// <summary>Read levels out of drawing text.</summary>
    Detect,

    /// <summary>Add levels by count and storey height.</summary>
    Generate,

    /// <summary>Batch rename the ticked levels.</summary>
    Rename,

    /// <summary>Plan views for new levels, summary, saved defaults.</summary>
    Views,

    /// <summary>The whole tool on one page.</summary>
    Guide,
}

/// <summary>Where a scan reads from.</summary>
public enum SourceKind
{
    /// <summary>Text notes and spot elevations in the active view.</summary>
    ActiveView,

    /// <summary>The current Revit selection.</summary>
    Selection,

    /// <summary>Every text note in the model.</summary>
    Document,

    /// <summary>A DXF or DWG picked with Browse.</summary>
    DrawingFile,

    /// <summary>The file behind a CAD link in the model.</summary>
    CadLink,
}

/// <summary>One entry of the source list.</summary>
/// <param name="Label">What the list shows.</param>
/// <param name="Kind">What a scan does with it.</param>
/// <param name="Path">The drawing file, for a CAD link.</param>
public sealed record SourceOption(string Label, SourceKind Kind, string Path = "")
{
    /// <inheritdoc />
    public override string ToString() => Label;
}

/// <summary>
/// Auto Level Manager: every level in the model in one modeless window, drawn to scale beside
/// the table, with smart detection from drawing text, generation, batch rename and plan views.
/// </summary>
/// <remarks>
/// Ported from AutoLevel's <c>script.py</c> (2.0.0). Everything is staged in a
/// <see cref="LevelPlan"/> first, with its own undo history; nothing touches the model until
/// Apply, which lands as one Revit undo step. The model is reached only through
/// <see cref="IAutoLevelRepository"/>.
/// </remarks>
public sealed partial class AutoLevelViewModel : ObservableObject
{
    private const string ToolTitle = "Auto Level Manager";
    private const int GenerateLimit = 200;
    private const int PreviewLines = 6;
    private const int RenamePreviewLines = 8;

    private static readonly string?[] UnitKeys = [null, "mm", "cm", "m", "ft"];
    private static readonly double[] SnapSteps = [1, 5, 10, 25, 50, 100];

    private static readonly Dictionary<AutoLevelTab, string> TabHints = new()
    {
        [AutoLevelTab.Detect] = "Pick where the levels are written, then press Scan for levels. Nothing reaches the model — everything lands in the table first.",
        [AutoLevelTab.Generate] = "No drawing to read? Say how many levels and how tall they are; they get named to match what this model already calls its levels.",
        [AutoLevelTab.Rename] = "Tick rows in the table, then set a rule. The preview shows what every name becomes before anything is staged.",
        [AutoLevelTab.Views] = "Optionally give each new level its plan views, then read the summary of what Apply changes is about to do.",
        [AutoLevelTab.Guide] = "The whole tool on one page. Come back here whenever something is unclear.",
    };

    private readonly IAutoLevelRepository _repository;
    private readonly ICadTextReader _cadReader;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settingsStore;
    private readonly HashSet<LevelRow> _ticked = new(ReferenceEqualityComparer.Instance);
    private readonly Dictionary<double, string> _projectFormat = [];

    private AutoLevelSettings _settings;
    private LevelPlan _plan = new();
    private LevelSnapshot? _snapshot;
    private bool _scannedOnce;
    private bool _viewTypesFilled;
    private LevelRow? _dragRow;
    private double _dragStartMm;

    /// <summary>Creates the view model. Call <see cref="LoadCommand"/> to fill it.</summary>
    public AutoLevelViewModel(IAutoLevelRepository repository, ICadTextReader cadReader, IDialogService dialogs, ISettingsStore settingsStore)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _cadReader = cadReader ?? throw new ArgumentNullException(nameof(cadReader));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        _settings = _settingsStore.Load<AutoLevelSettings>(AutoLevelSettings.Key);
        ApplySettings(_settings);
        RebuildSources();
        ViewTypes.CheckedChanged += (_, _) => UpdateCounts();
    }

    // ── observable state ─────────────────────────────────────────────

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Reading the model's levels…");

    /// <summary>True while a call into Revit or a drawing read is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(ScanCommand), nameof(ApplyCommand), nameof(RefreshCommand), nameof(SelectInRevitCommand), nameof(OpenPlanCommand))]
    private bool _isBusy;

    /// <summary>Second header line: what this is and which model.</summary>
    [ObservableProperty]
    private string _subtitle = "Smart text detection";

    /// <summary>The table rows, lowest level first.</summary>
    [ObservableProperty]
    private IReadOnlyList<LevelRowItem> _rows = [];

    /// <summary>Bumped whenever the ticks or the drawing change, so the view re-syncs and redraws.</summary>
    [ObservableProperty]
    private int _tickVersion;

    /// <summary>The visible tab.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsDetectTab), nameof(IsGenerateTab), nameof(IsRenameTab), nameof(IsViewsTab), nameof(IsGuideTab), nameof(TabHint))]
    private AutoLevelTab _selectedTab;

    /// <summary>What to do next, above the table.</summary>
    [ObservableProperty]
    private string _gridHint = string.Empty;

    /// <summary>"12 level(s) · 3 change(s) · 2 ticked".</summary>
    [ObservableProperty]
    private string _liveCount = "—";

    /// <summary>What Apply is about to do.</summary>
    [ObservableProperty]
    private string _changeSummary = "No changes pending.";

    /// <summary>Undo button tooltip.</summary>
    [ObservableProperty]
    private string _undoToolTip = "Nothing staged to undo yet.";

    /// <summary>Redo button tooltip.</summary>
    [ObservableProperty]
    private string _redoToolTip = "Nothing to redo.";

    // Detect tab

    /// <summary>Scan sources: the model's own text, a drawing file, and each CAD link's file.</summary>
    [ObservableProperty]
    private IReadOnlyList<SourceOption> _sources = [];

    /// <summary>The chosen source.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourcePathText), nameof(IsFileSource))]
    private SourceOption? _selectedSource;

    /// <summary>The drawing picked with Browse.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SourcePathText))]
    private string _drawingPath = string.Empty;

    /// <summary>Drawing unit choice: 0 auto, then mm, cm, m, ft.</summary>
    [ObservableProperty]
    private int _unitIndex;

    /// <summary>Datum offset (mm), as typed.</summary>
    [ObservableProperty]
    private string _datumText = "0";

    /// <summary>Match tolerance (mm), as typed.</summary>
    [ObservableProperty]
    private string _toleranceText = "25";

    /// <summary>Drawing layers, comma separated.</summary>
    [ObservableProperty]
    private string _layersText = string.Empty;

    /// <summary>A bare number needs a level word or a sign.</summary>
    [ObservableProperty]
    private bool _requireEvidence = true;

    /// <summary>Cross-check text positions.</summary>
    [ObservableProperty]
    private bool _crossCheckPositions = true;

    /// <summary>Rename matching levels to the drawing's name.</summary>
    [ObservableProperty]
    private bool _adoptNames = true;

    /// <summary>The paste box.</summary>
    [ObservableProperty]
    private string _pasteText = string.Empty;

    /// <summary>What the last scan found.</summary>
    [ObservableProperty]
    private string _detectSummary = "Nothing scanned yet. Open a section or elevation, then Scan — Revit stays interactive while this window is open.";

    // Generate tab

    /// <summary>How many levels to add, as typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamePreview))]
    private string _countText = "4";

    /// <summary>Storey height (mm), as typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamePreview))]
    private string _heightText = "3000";

    /// <summary>"Top of the stack", then every live level.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _baseOptions = ["Top of the stack"];

    /// <summary>Which level the new ones stack on.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamePreview))]
    private int _baseIndex;

    /// <summary>Continue the model's naming (else the template).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamePreview), nameof(UseTemplate))]
    private bool _followNaming = true;

    /// <summary>Generate's naming template.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamePreview))]
    private string _templateText = "Level {n}";

    /// <summary>First index, as typed; empty carries on from the model.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NamePreview))]
    private string _startText = string.Empty;

    /// <summary>Editing an elevation pushes the levels above it.</summary>
    [ObservableProperty]
    private bool _pushAbove;

    /// <summary>Drag snap choice.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SnapMm))]
    private int _snapIndex = 2;

    // Rename tab

    /// <summary>Rename prefix.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview))]
    private string _prefix = string.Empty;

    /// <summary>Rename suffix.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview))]
    private string _suffix = string.Empty;

    /// <summary>Rename find text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview))]
    private string _findText = string.Empty;

    /// <summary>Rename replacement text.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview))]
    private string _replaceText = string.Empty;

    /// <summary>Rename case: keep, upper, lower, title.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview))]
    private int _caseIndex;

    /// <summary>Rename only the ticked rows (else every level).</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview), nameof(ScopeAll))]
    private bool _scopeTicked = true;

    /// <summary>Renumber from a template instead.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview), nameof(UseAffixes))]
    private bool _renameUseTemplate;

    /// <summary>Renumbering template.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview))]
    private string _renameTemplate = "{nn} {ORDINAL} FLOOR";

    /// <summary>Renumbering start, as typed.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(RenamePreview))]
    private string _renameStart = "1";

    // Views tab

    /// <summary>Give every new level plan views.</summary>
    [ObservableProperty]
    private bool _createViews;

    /// <summary>"(no template)", then every plan view template.</summary>
    [ObservableProperty]
    private IReadOnlyList<string> _viewTemplateOptions = ["(no template)"];

    /// <summary>Chosen template; 0 is none.</summary>
    [ObservableProperty]
    private int _viewTemplateIndex;

    /// <summary>Where the saved defaults stand.</summary>
    [ObservableProperty]
    private string _settingsHint = "Save as my defaults remembers every option on all four tabs.";

    // ── derived state ────────────────────────────────────────────────

    /// <summary>Plan-view types to create, ticked by the user.</summary>
    public CheckList<long> ViewTypes { get; } = new();

    /// <summary>Detect tab visible.</summary>
    public bool IsDetectTab { get => SelectedTab == AutoLevelTab.Detect; set => SetTab(AutoLevelTab.Detect, value); }

    /// <summary>Generate tab visible.</summary>
    public bool IsGenerateTab { get => SelectedTab == AutoLevelTab.Generate; set => SetTab(AutoLevelTab.Generate, value); }

    /// <summary>Rename tab visible.</summary>
    public bool IsRenameTab { get => SelectedTab == AutoLevelTab.Rename; set => SetTab(AutoLevelTab.Rename, value); }

    /// <summary>Views tab visible.</summary>
    public bool IsViewsTab { get => SelectedTab == AutoLevelTab.Views; set => SetTab(AutoLevelTab.Views, value); }

    /// <summary>Guide tab visible.</summary>
    public bool IsGuideTab { get => SelectedTab == AutoLevelTab.Guide; set => SetTab(AutoLevelTab.Guide, value); }

    /// <summary>What the visible tab is for.</summary>
    public string TabHint => TabHints[SelectedTab];

    /// <summary>Drawing-unit choices.</summary>
    public IReadOnlyList<string> UnitChoices { get; } = ["Auto-detect", "Millimetres (mm)", "Centimetres (cm)", "Metres (m)", "Feet (ft)"];

    /// <summary>Case choices.</summary>
    public IReadOnlyList<string> CaseChoices { get; } = ["Keep the case", "UPPERCASE", "lowercase", "Title Case"];

    /// <summary>Snap choices.</summary>
    public IReadOnlyList<string> SnapChoices { get; } = ["1 mm", "5 mm", "10 mm", "25 mm", "50 mm", "100 mm"];

    /// <summary>Drag snap step in millimetres.</summary>
    public double SnapMm => SnapSteps[Math.Clamp(SnapIndex, 0, SnapSteps.Length - 1)];

    /// <summary>True when the source is a file the user picks.</summary>
    public bool IsFileSource => SelectedSource?.Kind == SourceKind.DrawingFile;

    /// <summary>The line under the source list.</summary>
    public string SourcePathText => SelectedSource?.Kind switch
    {
        SourceKind.DrawingFile => DrawingPath.Length > 0 ? DrawingPath : "Pick a DXF or DWG with Browse…",
        SourceKind.CadLink => SelectedSource.Path,
        SourceKind.Selection => "Select the level tags in Revit — the window stays open while you do.",
        SourceKind.Document => "Reads every text note in the model. Slower, and noisier.",
        _ => "Scans text notes and spot elevations in the active view.",
    };

    /// <summary>Name from the template (the inverse of <see cref="FollowNaming"/>).</summary>
    public bool UseTemplate { get => !FollowNaming; set => FollowNaming = !value; }

    /// <summary>Rename every level (the inverse of <see cref="ScopeTicked"/>).</summary>
    public bool ScopeAll { get => !ScopeTicked; set => ScopeTicked = !value; }

    /// <summary>Prefix/suffix/find/replace apply (not renumbering).</summary>
    public bool UseAffixes => !RenameUseTemplate;

    /// <summary>What Generate would add.</summary>
    public string NamePreview => BuildGeneratePreview();

    /// <summary>What Rename would do.</summary>
    public string RenamePreview => BuildRenamePreview();

    // ── loading ──────────────────────────────────────────────────────

    /// <summary>Reads the model's levels.</summary>
    [RelayCommand]
    private Task LoadAsync() => RunAsync("Reading the model's levels…", ReloadAsync);

    private bool NotBusy() => !IsBusy;

    /// <summary>Re-reads the model, discarding anything staged after asking.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task RefreshAsync()
    {
        var changes = _plan.Summary().Changes;
        if (changes > 0 && !_dialogs.Confirm(ToolTitle, $"Re-reading the model discards {Plural(changes, "pending change")}. Carry on?", "Re-read"))
        {
            return;
        }

        await RunAsync("Re-reading the model…", ReloadAsync).ConfigureAwait(true);
    }

    private async Task ReloadAsync()
    {
        var snapshot = await _repository.LoadAsync().ConfigureAwait(true);
        OnSnapshot(snapshot);
        Status = StatusMessage.Info($"{Plural(snapshot.Levels.Count, "level")} in \"{snapshot.Title}\".");
    }

    private void OnSnapshot(LevelSnapshot snapshot)
    {
        _snapshot = snapshot;
        Subtitle = $"Smart text detection · {snapshot.Title}";
        _projectFormat.Clear();
        foreach (var level in snapshot.Levels)
        {
            _projectFormat[Math.Round(level.ElevationMm, 3)] = level.ProjectText;
        }

        _plan = new LevelPlan().LoadExisting(snapshot.Levels);
        _ticked.Clear();
        RebuildSources();
        FillViewLists();
        StackFitRequested?.Invoke(this, EventArgs.Empty);
        Refresh();
    }

    /// <summary>Raised when a new stack loads, so the drawing starts fitted.</summary>
    public event EventHandler? StackFitRequested;

    // ── the table ────────────────────────────────────────────────────

    /// <summary>
    /// Recomputes every row, count, hint and preview from the plan. Call after any change.
    /// </summary>
    public void Refresh()
    {
        _plan.RefreshDisplay(FormatProject);
        _ticked.IntersectWith(_plan.Rows);
        Rows = _plan.Rows.Select(r => new LevelRowItem(r, _ticked.Contains(r))).ToList();
        RebuildBaseOptions();
        TickVersion++;
        UpdateCounts();
    }

    /// <summary>The rows ticked in the table (the view reports its selection here).</summary>
    public void SetTicked(IEnumerable<LevelRowItem> items)
    {
        ArgumentNullException.ThrowIfNull(items);
        _ticked.Clear();
        foreach (var item in items)
        {
            _ticked.Add(item.Row);
        }

        foreach (var item in Rows)
        {
            item.IsChecked = _ticked.Contains(item.Row);
        }

        TickVersion++;
        UpdateCounts();
    }

    /// <summary>Ticks only <paramref name="item"/> (a click in the drawing).</summary>
    public void TickOnly(LevelRowItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        SetTicked([item]);
    }

    /// <summary>
    /// Commits an inline edit through the plan, not through a binding: that is what enforces
    /// unique names, reads "3.5 m" as readily as "3500", and keeps the history honest. The view
    /// refreshes the rows once the grid has finished its own edit.
    /// </summary>
    /// <returns>True when the plan took the edit.</returns>
    public bool CommitEdit(LevelRowItem item, LevelColumn column, string? text)
    {
        ArgumentNullException.ThrowIfNull(item);
        var row = item.Row;
        bool ok;
        string message;
        switch (column)
        {
            case LevelColumn.Name:
                _plan.Checkpoint($"rename \"{row.Name}\"");
                (ok, message) = _plan.Rename(row, text);
                break;
            case LevelColumn.Elevation:
                _plan.Checkpoint($"move \"{row.Name}\"");
                (ok, message) = _plan.SetElevation(row, text, PushAbove);
                if (ok && PushAbove)
                {
                    message = $"Moved \"{row.Name}\" and everything above it.";
                }

                break;
            default:
                // A gap is a storey height, so everything above always comes with it;
                // otherwise this would just be a second elevation column.
                _plan.Checkpoint($"set the gap under \"{row.Name}\"");
                (ok, message) = _plan.SetGapBelow(row, text);
                if (ok && _plan.RowBelow(row) is { } below)
                {
                    message = $"\"{row.Name}\" now sits {ElevationText.FormatMm(row.ElevationMm - below.ElevationMm)} mm above the level below, and everything above it moved with it.";
                }

                break;
        }

        if (ok)
        {
            // Typing a cell's own value back is not a change worth undoing.
            _plan.DropCheckpointIfUnchanged();
            Status = StatusMessage.Success(message.Length > 0 ? message : $"Updated \"{row.Name}\".");
        }
        else
        {
            _plan.DropCheckpoint(); // A rejected edit is not a history step.
            Status = StatusMessage.Error(message);
        }

        return ok;
    }

    // ── the stack drawing ────────────────────────────────────────────

    /// <summary>
    /// Starts dragging a level in the drawing. One history step for the whole drag, not one per
    /// mouse move. Returns false for a row staged for deletion.
    /// </summary>
    public bool BeginDrag(LevelRowItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Row.State == LevelState.Delete)
        {
            return false;
        }

        _plan.Checkpoint($"move \"{item.Row.Name}\"");
        _dragRow = item.Row;
        _dragStartMm = item.Row.ElevationMm;
        return true;
    }

    /// <summary>Moves the dragged level (already snapped by the drawing).</summary>
    public void DragTo(double elevationMm)
    {
        if (_dragRow is null)
        {
            return;
        }

        var (ok, message) = _plan.SetElevation(_dragRow, elevationMm, PushAbove);
        if (!ok)
        {
            Status = StatusMessage.Error(message);
            return;
        }

        var moved = _dragRow.ElevationMm - _dragStartMm;
        Status = StatusMessage.Info(string.Create(CultureInfo.InvariantCulture,
            $"{_dragRow.Name} → {ElevationText.FormatMm(_dragRow.ElevationMm)} mm ({(moved >= 0 ? "+" : string.Empty)}{moved:F0}){(PushAbove ? ", pushing the levels above" : string.Empty)}"));
    }

    /// <summary>
    /// Ends a drag. The table only catches up here: rebuilding it on every mouse move would
    /// make it crawl.
    /// </summary>
    public void EndDrag()
    {
        if (_dragRow is not { } dragged)
        {
            return;
        }

        _dragRow = null;
        var moved = Math.Abs(dragged.ElevationMm - _dragStartMm) >= 0.5;
        if (!moved)
        {
            _plan.DropCheckpoint(); // A click, not a move.
        }

        Refresh();
        Status = moved
            ? StatusMessage.Success($"Moved \"{dragged.Name}\" to {ElevationText.FormatMm(dragged.ElevationMm)} mm — staged, not applied.")
            : StatusMessage.Info($"\"{dragged.Name}\" selected.");
    }

    // ── detect ───────────────────────────────────────────────────────

    /// <summary>Asks for a drawing file.</summary>
    [RelayCommand]
    private void Browse()
    {
        var folder = DrawingPath.Length > 0 && File.Exists(DrawingPath) ? Path.GetDirectoryName(DrawingPath) : null;
        var path = _dialogs.OpenFile("Pick a drawing to read levels from", "Drawings (*.dxf;*.dwg)|*.dxf;*.dwg|All files (*.*)|*.*", folder);
        if (path is not null)
        {
            DrawingPath = path;
        }
    }

    /// <summary>Reads the chosen source and stages what it finds.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task ScanAsync()
    {
        var source = SelectedSource ?? Sources[0];
        if (source.Kind is SourceKind.DrawingFile or SourceKind.CadLink)
        {
            await ScanDrawingAsync(source.Kind == SourceKind.CadLink ? source.Path : DrawingPath).ConfigureAwait(true);
            return;
        }

        if (_snapshot is null)
        {
            Status = StatusMessage.Error("Open a model first.");
            return;
        }

        var scope = source.Kind switch
        {
            SourceKind.Selection => TextScope.Selection,
            SourceKind.Document => TextScope.Document,
            _ => TextScope.ActiveView,
        };
        await RunAsync("Reading the model's annotation…", async () =>
        {
            var scan = await _repository.ScanTextAsync(_snapshot.Document, scope).ConfigureAwait(true);
            Absorb(scan.Entries, scan.Exact, $"{scan.Origin} · {scan.Note}");
        }).ConfigureAwait(true);
    }

    private async Task ScanDrawingAsync(string path)
    {
        if (string.IsNullOrWhiteSpace(path))
        {
            Status = StatusMessage.Error("Pick a DXF or DWG first.");
            return;
        }

        var layers = LayersText.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        var name = Path.GetFileName(path);
        await RunAsync($"Reading {name}…", async () =>
        {
            // File reading only: no Revit call, so it runs off the UI thread.
            var read = await Task.Run(() => _cadReader.Read(path, layers)).ConfigureAwait(true);
            Absorb(read.Entries, [], $"{name} · {read.Note}");
        }).ConfigureAwait(true);
    }

    /// <summary>Reads the paste box instead of the source.</summary>
    [RelayCommand]
    private void ParsePaste()
    {
        var lines = PasteText.Replace('\r', '\n').Split('\n').Where(l => !string.IsNullOrWhiteSpace(l)).ToList();
        if (lines.Count == 0)
        {
            Status = StatusMessage.Error("The paste box is empty.");
            return;
        }

        Absorb(lines.Select(l => new TextEntry(l, "Pasted")).ToList(), [], $"pasted text · {lines.Count} line(s)");
    }

    /// <summary>Runs detection over the entries and folds the result into the plan.</summary>
    private void Absorb(IReadOnlyList<TextEntry> entries, IReadOnlyList<ExactElevation> exact, string origin)
    {
        var datum = ParseMm(DatumText, 0.0);
        var options = new DetectionOptions(
            UnitHint: UnitKeys[Math.Clamp(UnitIndex, 0, UnitKeys.Length - 1)],
            RequireEvidence: RequireEvidence,
            DatumOffsetMm: datum,
            UsePositions: CrossCheckPositions);
        var result = ElevationDetector.Detect(entries, options);

        var candidates = result.Candidates.ToList();
        foreach (var item in exact)
        {
            candidates.Add(new ElevationCandidate(string.Empty, item.ElevationMm - datum, "spot elevation", 100, ["read straight from Revit"], item.Source));
        }

        var merged = ElevationDetector.MergeCandidates(candidates);
        if (merged.Count == 0)
        {
            DetectSummary = $"Nothing that looked like a level in {origin}.\n\nTry turning off \"Need a level word or a sign\", or set the drawing unit by hand.";
            Status = StatusMessage.Error("No levels detected.");
            return;
        }

        _plan.Checkpoint($"read {Plural(merged.Count, "level")} from {origin.Split(" · ")[0]}");
        var (created, matched, renamed) = _plan.AddCandidates(merged, ParseMm(ToleranceText, LevelPlan.DefaultMatchToleranceMm), AdoptNames);
        _scannedOnce = true;
        Refresh();

        var lines = new List<string>
        {
            origin,
            string.Create(CultureInfo.InvariantCulture, $"{merged.Count} level(s) detected — {created} new, {matched} already in the model"),
        };
        if (renamed > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{renamed} existing level(s) took the drawing's name"));
        }

        lines.AddRange(result.Notes);
        var low = merged.Count(c => c.Confidence < 45);
        if (low > 0)
        {
            lines.Add(string.Create(CultureInfo.InvariantCulture, $"{low} low-confidence row(s) — check them before applying"));
        }

        DetectSummary = string.Join('\n', lines);
        Status = StatusMessage.Success(string.Create(CultureInfo.InvariantCulture, $"Detected {merged.Count} level(s): {created} new, {matched} matched."));
    }

    // ── generate ─────────────────────────────────────────────────────

    /// <summary>Stages the new levels.</summary>
    [RelayCommand]
    private void Generate()
    {
        var count = ParseInt(CountText) ?? 0;
        if (count <= 0)
        {
            Status = StatusMessage.Error("How many levels? Put a number in.");
            return;
        }

        if (count > GenerateLimit)
        {
            Status = StatusMessage.Error($"That's more than {GenerateLimit} levels — narrow it down.");
            return;
        }

        var height = ParseMm(HeightText, LevelPlan.DefaultStoreyMm);
        if (height <= 0)
        {
            Status = StatusMessage.Error("A storey height has to be more than zero.");
            return;
        }

        _plan.Checkpoint($"add {Plural(count, "level")}");
        var (added, note) = _plan.Generate(count, height, BaseElevation(), FollowNaming, TemplateOrDefault(), ParseInt(StartText));
        Refresh();
        Status = StatusMessage.Success($"Added {Plural(added, "level")} — {note}.");
    }

    /// <summary>Spaces the ticked levels evenly; the lowest ticked one stays put.</summary>
    [RelayCommand]
    private void Respace()
    {
        var height = ParseMm(HeightText, LevelPlan.DefaultStoreyMm);
        if (height <= 0)
        {
            Status = StatusMessage.Error("A storey height has to be more than zero.");
            return;
        }

        var targets = TickedRows().Where(r => r.State != LevelState.Delete).ToList();
        if (targets.Count < 2)
        {
            Status = StatusMessage.Error("Tick at least two levels to re-space — the lowest ticked one stays where it is.");
            return;
        }

        _plan.Checkpoint(string.Create(CultureInfo.InvariantCulture, $"re-space {targets.Count} level(s) at {height:F0} mm"));
        var changed = _plan.Respace(height, targets);
        if (changed == 0)
        {
            _plan.DropCheckpoint();
        }

        Refresh();
        Status = changed > 0
            ? StatusMessage.Success(string.Create(CultureInfo.InvariantCulture, $"Re-spaced {changed} of the {targets.Count} ticked level(s) at {height:F0} mm; \"{targets[0].Name}\" stayed put."))
            : StatusMessage.Info("Those levels are already at that spacing.");
    }

    private string BuildGeneratePreview()
    {
        var count = ParseInt(CountText) ?? 0;
        if (count <= 0)
        {
            return "Set how many levels to add.";
        }

        var height = ParseMm(HeightText, LevelPlan.DefaultStoreyMm);
        var baseMm = BaseElevation();
        var shown = Math.Min(count, PreviewLines);
        var (names, note) = _plan.ProposeNames(shown, baseMm, height, FollowNaming, TemplateOrDefault(), ParseInt(StartText));
        var text = new StringBuilder();
        for (var i = 0; i < names.Count; i++)
        {
            var name = names[i].Length > 26 ? names[i][..26] : names[i];
            text.Append(CultureInfo.InvariantCulture, $"{name,-26}{baseMm + (height * (i + 1)),10:F0}").Append('\n');
        }

        if (count > shown)
        {
            text.Append(CultureInfo.InvariantCulture, $"… and {count - shown} more").Append('\n');
        }

        return text.Append('\n').Append(note).ToString();
    }

    private double BaseElevation()
    {
        var live = _plan.LiveRows();
        if (BaseIndex > 0 && BaseIndex - 1 < live.Count)
        {
            return live[BaseIndex - 1].ElevationMm;
        }

        return live.Count > 0 ? live[^1].ElevationMm : 0.0;
    }

    private string TemplateOrDefault() => string.IsNullOrWhiteSpace(TemplateText) ? "Level {n}" : TemplateText;

    // ── rename ───────────────────────────────────────────────────────

    /// <summary>Stages the renames. A name that would clash is skipped and reported, never forced.</summary>
    [RelayCommand]
    private void ApplyRename()
    {
        var targets = RenameTargets();
        if (targets.Count == 0)
        {
            Status = StatusMessage.Error("Tick the rows to rename first.");
            return;
        }

        _plan.Checkpoint($"rename {Plural(targets.Count, "level")}");
        var (changed, collisions) = _plan.BatchRename(targets, CurrentRenameRule());
        if (changed == 0)
        {
            _plan.DropCheckpoint();
        }

        Refresh();
        if (collisions.Count > 0)
        {
            Status = StatusMessage.Error(string.Create(CultureInfo.InvariantCulture, $"Renamed {changed}; skipped {collisions.Count} that would have clashed ({collisions[0]})."));
        }
        else
        {
            Status = changed > 0
                ? StatusMessage.Success($"Renamed {Plural(changed, "level")} in the plan — Apply changes writes them to the model.")
                : StatusMessage.Info("Nothing to change with that rule.");
        }
    }

    private RenameRule CurrentRenameRule() => new(
        Prefix, Suffix, FindText, ReplaceText, (NameCase)Math.Clamp(CaseIndex, 0, 3),
        RenameUseTemplate, RenameTemplate, ParseInt(RenameStart) ?? 1);

    private List<LevelRow> RenameTargets() =>
        ScopeAll ? _plan.LiveRows() : TickedRows().Where(r => r.State != LevelState.Delete).ToList();

    private string BuildRenamePreview()
    {
        var targets = RenameTargets();
        if (targets.Count == 0)
        {
            return "Tick the rows to rename, or switch \"Apply to\" to every level.";
        }

        var rule = CurrentRenameRule();
        var text = new StringBuilder();
        for (var offset = 0; offset < Math.Min(targets.Count, RenamePreviewLines); offset++)
        {
            var row = targets[offset];
            var proposed = rule.Propose(row, offset);
            var arrow = proposed != row.Name ? "→" : "=";
            text.Append(CultureInfo.InvariantCulture, $"{Clip(row.Name, 22),-22} {arrow} {Clip(proposed, 22)}").Append('\n');
        }

        if (targets.Count > RenamePreviewLines)
        {
            text.Append(CultureInfo.InvariantCulture, $"… and {targets.Count - RenamePreviewLines} more");
        }

        return text.ToString().TrimEnd('\n');
    }

    // ── views, reset, settings ───────────────────────────────────────

    /// <summary>Discards everything staged and goes back to the model's own levels.</summary>
    [RelayCommand]
    private void Reset()
    {
        var changes = _plan.Summary().Changes;
        if (changes == 0)
        {
            Status = StatusMessage.Info("There is nothing pending to discard.");
            return;
        }

        if (!_dialogs.Confirm(ToolTitle, $"Discard {Plural(changes, "pending change")} and go back to what the model actually has?", "Discard"))
        {
            return;
        }

        _plan.Checkpoint($"discard {Plural(changes, "change")}");
        _plan.RemoveProposed();
        Refresh();
        DetectSummary = "Plan reset to the model.";
        Status = StatusMessage.Success("Back to the model's own levels.");
    }

    /// <summary>Remembers every option on all four tabs for next time.</summary>
    [RelayCommand]
    private void SaveSettings()
    {
        _settings = CollectSettings();
        _settingsStore.Save(AutoLevelSettings.Key, _settings);
        SettingsHint = "Saved as your defaults. Preferences only — view types are remembered by name.";
        Status = StatusMessage.Success("Saved as your defaults.");
    }

    /// <summary>Back to the built-in defaults, and forgets the saved ones.</summary>
    [RelayCommand]
    private void ForgetSettings()
    {
        _settings = new AutoLevelSettings();
        _settingsStore.Save(AutoLevelSettings.Key, _settings);
        ApplySettings(_settings);
        _viewTypesFilled = false;
        FillViewLists();
        RebuildSources();
        SettingsHint = "Back to the built-in defaults.";
        Status = StatusMessage.Success("Back to the built-in defaults.");
    }

    private AutoLevelSettings CollectSettings() => new()
    {
        SourceIndex = SelectedSource is { Kind: not SourceKind.CadLink } source ? (int)source.Kind : 0,
        UnitIndex = UnitIndex,
        DatumMm = DatumText,
        ToleranceMm = ToleranceText,
        Layers = LayersText,
        RequireEvidence = RequireEvidence,
        CrossCheckPositions = CrossCheckPositions,
        AdoptNames = AdoptNames,
        Count = CountText,
        StoreyHeightMm = HeightText,
        NamingFollow = FollowNaming,
        Template = TemplateText,
        StartIndex = StartText,
        PushAbove = PushAbove,
        SnapIndex = SnapIndex,
        Prefix = Prefix,
        Suffix = Suffix,
        Find = FindText,
        Replace = ReplaceText,
        CaseIndex = CaseIndex,
        ScopeSelected = ScopeTicked,
        RenameUseTemplate = RenameUseTemplate,
        RenameTemplate = RenameTemplate,
        RenameStart = RenameStart,
        CreateViews = CreateViews,
        ViewTypeNames = ViewTypes.Items.Where(i => i.IsChecked).Select(i => i.Label).ToList(),
        ViewTemplateName = ViewTemplateIndex > 0 && ViewTemplateIndex < ViewTemplateOptions.Count ? ViewTemplateOptions[ViewTemplateIndex] : string.Empty,
    };

    private void ApplySettings(AutoLevelSettings s)
    {
        UnitIndex = Math.Clamp(s.UnitIndex, 0, UnitChoices.Count - 1);
        CaseIndex = Math.Clamp(s.CaseIndex, 0, CaseChoices.Count - 1);
        SnapIndex = Math.Clamp(s.SnapIndex, 0, SnapChoices.Count - 1);
        DatumText = s.DatumMm;
        ToleranceText = s.ToleranceMm;
        LayersText = s.Layers;
        RequireEvidence = s.RequireEvidence;
        CrossCheckPositions = s.CrossCheckPositions;
        AdoptNames = s.AdoptNames;
        CountText = s.Count;
        HeightText = s.StoreyHeightMm;
        FollowNaming = s.NamingFollow;
        TemplateText = s.Template;
        StartText = s.StartIndex;
        PushAbove = s.PushAbove;
        Prefix = s.Prefix;
        Suffix = s.Suffix;
        FindText = s.Find;
        ReplaceText = s.Replace;
        ScopeTicked = s.ScopeSelected;
        RenameUseTemplate = s.RenameUseTemplate;
        RenameTemplate = s.RenameTemplate;
        RenameStart = s.RenameStart;
        CreateViews = s.CreateViews;
    }

    /// <summary>
    /// Rebuilds the view-type ticks and the template list, keeping the user's ticks. The first
    /// fill uses the saved names (a view type id means nothing in the next project, but
    /// "Structural Plan" still does), else ticks the floor plans.
    /// </summary>
    private void FillViewLists()
    {
        if (_snapshot is null)
        {
            return;
        }

        var previous = ViewTypes.CheckedValues.ToHashSet();
        var saved = _settings.ViewTypeNames.ToHashSet(StringComparer.Ordinal);
        ViewTypes.Reset(
            _snapshot.ViewTypes.Select(t => new SelectableItem<long>(t.Id, t.Label, isChecked:
                _viewTypesFilled ? previous.Contains(t.Id)
                : saved.Count > 0 ? saved.Contains(t.Label)
                : t.Family == "FloorPlan")),
            keepOrder: true);
        _viewTypesFilled = true;

        var previousTemplate = ViewTemplateIndex > 0 && ViewTemplateIndex < ViewTemplateOptions.Count ? ViewTemplateOptions[ViewTemplateIndex] : null;
        ViewTemplateOptions = ["(no template)", .. _snapshot.ViewTemplates.Select(t => t.Name)];
        var wanted = previousTemplate ?? (_settings.ViewTemplateName.Length > 0 ? _settings.ViewTemplateName : null);
        var index = wanted is null ? -1 : ViewTemplateOptions.ToList().IndexOf(wanted);
        ViewTemplateIndex = Math.Max(0, index);
    }

    /// <summary>
    /// Rebuilds the source list, keeping the chosen source. Only the fixed entries are restored
    /// from settings: a CAD slot holds a different file in the next model, and silently scanning
    /// the wrong drawing is worse than starting on the active view.
    /// </summary>
    private void RebuildSources()
    {
        var previous = SelectedSource;
        var options = new List<SourceOption>
        {
            new("Active view — text notes + spot elevations", SourceKind.ActiveView),
            new("Current selection in Revit", SourceKind.Selection),
            new("Whole model — every text note", SourceKind.Document),
            new("Drawing file on disk (DXF / DWG)…", SourceKind.DrawingFile),
        };
        foreach (var link in _snapshot?.CadLinks ?? [])
        {
            var extension = Path.GetExtension(link.Path);
            if (extension.Equals(".dxf", StringComparison.OrdinalIgnoreCase) || extension.Equals(".dwg", StringComparison.OrdinalIgnoreCase))
            {
                options.Add(new SourceOption($"CAD · {link.Name}", SourceKind.CadLink, link.Path));
            }
        }

        Sources = options;
        SelectedSource = options.FirstOrDefault(o => o == previous)
            ?? options[Math.Clamp(_settings.SourceIndex, 0, (int)SourceKind.DrawingFile)];
    }

    // ── undo / redo over the staged plan ─────────────────────────────

    /// <summary>Steps back through the changes staged here (not Revit's undo).</summary>
    [RelayCommand]
    private void Undo() => AfterHistoryMove(_plan.Undo(), "Undone", "undo");

    /// <summary>Steps forward again.</summary>
    [RelayCommand]
    private void Redo() => AfterHistoryMove(_plan.Redo(), "Redone", "redo");

    private void AfterHistoryMove(string? label, string done, string verb)
    {
        Refresh();
        Status = label is null ? StatusMessage.Info($"Nothing to {verb}.") : StatusMessage.Success($"{done}: {label}.");
    }

    // ── table toolbar ────────────────────────────────────────────────

    /// <summary>Ticks every row.</summary>
    [RelayCommand]
    private void TickAll() => SetTicked(Rows);

    /// <summary>Unticks every row.</summary>
    [RelayCommand]
    private void ClearTicks() => SetTicked([]);

    /// <summary>Selects the ticked levels in Revit itself.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task SelectInRevitAsync()
    {
        var ids = TickedRows().Where(r => r.Id is not null).Select(r => r.Id!.Value).ToList();
        if (ids.Count == 0 || _snapshot is null)
        {
            Status = StatusMessage.Error("Tick some levels that already exist in the model.");
            return;
        }

        await RunAsync("Selecting in Revit…", async () =>
        {
            var selected = await _repository.SelectAsync(_snapshot.Document, ids).ConfigureAwait(true);
            Status = StatusMessage.Success($"Selected {Plural(selected, "level")} in Revit.");
        }).ConfigureAwait(true);
    }

    /// <summary>Opens a plan view of the first ticked level: the reason the window is modeless.</summary>
    [RelayCommand(CanExecute = nameof(NotBusy))]
    private async Task OpenPlanAsync()
    {
        var row = TickedRows().FirstOrDefault(r => r.Id is not null);
        if (row is null || _snapshot is null)
        {
            Status = StatusMessage.Error("Tick one level that exists in the model.");
            return;
        }

        await RunAsync("Opening the plan…", async () =>
        {
            var name = await _repository.OpenPlanAsync(_snapshot.Document, row.Id!.Value).ConfigureAwait(true);
            Status = name is null ? StatusMessage.Error("No plan view exists for that level yet.") : StatusMessage.Success($"Opened \"{name}\".");
        }).ConfigureAwait(true);
    }

    /// <summary>Stages the ticked levels for deletion, after saying what is hosted on them.</summary>
    [RelayCommand]
    private void MarkDelete()
    {
        var rows = TickedRows();
        if (rows.Count == 0)
        {
            Status = StatusMessage.Error("Tick the levels to remove.");
            return;
        }

        var hosted = rows.Where(r => !r.IsNew).Sum(r => r.Elements);
        if (hosted > 0 && !_dialogs.ConfirmWarning(ToolTitle,
                $"{Plural(hosted, "element")} are hosted on the level(s) you ticked.\n\nDeleting a level in Revit deletes what sits on it and the views that belong to it. Mark them for deletion anyway?"))
        {
            Status = StatusMessage.Info("Left alone.");
            return;
        }

        _plan.Checkpoint($"mark {Plural(rows.Count, "level")} for delete");
        var count = _plan.MarkDelete(rows);
        Refresh();
        Status = StatusMessage.Success($"{Plural(count, "level")} marked — Apply changes carries it out.");
    }

    /// <summary>Takes a Mark for delete back on the ticked rows.</summary>
    [RelayCommand]
    private void Restore()
    {
        var rows = TickedRows().Where(r => r.State == LevelState.Delete).ToList();
        if (rows.Count == 0)
        {
            Status = StatusMessage.Info("Nothing ticked that is marked for deletion.");
            return;
        }

        _plan.Checkpoint($"restore {Plural(rows.Count, "level")}");
        _plan.MarkDelete(rows, deleted: false);
        Refresh();
        Status = StatusMessage.Success($"Restored {Plural(rows.Count, "level")}.");
    }

    // ── apply ────────────────────────────────────────────────────────

    private bool CanApply() => !IsBusy && _plan.Summary().Changes > 0;

    /// <summary>Writes everything staged to the model, as one undo step.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        _plan.RefreshDisplay(FormatProject);
        if (_plan.Issues.FirstOrDefault(i => i.IsError) is { } blocking)
        {
            Status = StatusMessage.Error($"Fix this first — {blocking.Message}");
            return;
        }

        var counts = _plan.Summary();
        if (counts.Changes == 0 || _snapshot is null)
        {
            Status = StatusMessage.Info("Nothing to apply.");
            return;
        }

        var viewTypeIds = CreateViews ? ViewTypes.CheckedValues : [];
        if (CreateViews && viewTypeIds.Count == 0)
        {
            Status = StatusMessage.Error("Tick at least one view type, or turn plan views off.");
            return;
        }

        var body = new StringBuilder("Apply to the model?\n\n");
        foreach (var (n, label) in new[] { (counts.New, "create"), (counts.Rename, "rename"), (counts.Move, "move"), (counts.Edit, "rename and move"), (counts.Delete, "DELETE") })
        {
            if (n > 0)
            {
                body.Append(CultureInfo.InvariantCulture, $"  {n} level(s) to {label}\n");
            }
        }

        if (CreateViews)
        {
            body.Append(CultureInfo.InvariantCulture, $"  plan views for every new level ({viewTypeIds.Count} type(s))\n");
        }

        var warnings = _plan.Issues.Where(i => !i.IsError).Select(i => i.Message).Take(4).ToList();
        if (warnings.Count > 0)
        {
            body.Append("\nWorth a look:\n  ").Append(string.Join("\n  ", warnings)).Append('\n');
        }

        body.Append("\nIt lands as one undo step.");
        if (!_dialogs.Confirm(ToolTitle, body.ToString(), "Apply"))
        {
            Status = StatusMessage.Info("Nothing applied.");
            return;
        }

        long? templateId = ViewTemplateIndex > 0 && ViewTemplateIndex - 1 < _snapshot.ViewTemplates.Count
            ? _snapshot.ViewTemplates[ViewTemplateIndex - 1].Id
            : null;
        var changes = _plan.ToChangeSet(CreateViews, viewTypeIds, templateId);
        var document = _snapshot.Document;

        await RunAsync("Writing to the model…", async () =>
        {
            var report = await _repository.ApplyAsync(document, changes).ConfigureAwait(true);
            OnSnapshot(await _repository.LoadAsync().ConfigureAwait(true)); // rebuild from what the model now has
            DetectSummary = "Applied. Scan again to detect more levels.";
            ShowApplied(report);
        }).ConfigureAwait(true);
    }

    private void ShowApplied(LevelApplyReport report)
    {
        var parts = new List<string>();
        foreach (var (n, label) in new[] { (report.Created, "created"), (report.Renamed, "renamed"), (report.Moved, "moved"), (report.Deleted, "deleted"), (report.Views, "plan views") })
        {
            if (n > 0)
            {
                parts.Add(string.Create(CultureInfo.InvariantCulture, $"{n} {label}"));
            }
        }

        var summary = parts.Count > 0 ? string.Join(", ", parts) : "no changes landed";
        if (report.Errors.Count > 0)
        {
            Status = StatusMessage.Error(string.Create(CultureInfo.InvariantCulture, $"{summary}. {report.Errors.Count} problem(s): {report.Errors[0]}"));
            var run = new RunReport($"{ToolTitle} — problems") { Headline = $"Applied with problems: {summary}.", Outcome = RunOutcome.Partial };
            foreach (var error in report.Errors)
            {
                run.Failure(error);
            }

            foreach (var warning in report.Warnings)
            {
                run.Detail(warning);
            }

            _dialogs.ShowReport(run);
        }
        else if (report.Warnings.Count > 0)
        {
            Status = StatusMessage.Success($"{summary}. {report.Warnings[0]}");
        }
        else
        {
            Status = StatusMessage.Success($"Done — {summary}.");
        }
    }

    // ── counts, hints ────────────────────────────────────────────────

    private void UpdateCounts()
    {
        var counts = _plan.Summary();
        LiveCount = string.Create(CultureInfo.InvariantCulture, $"{counts.Total} level(s) · {counts.Changes} change(s) · {_ticked.Count} ticked");
        GridHint = NextStep(counts);
        UndoToolTip = _plan.UndoLabel is { } undo ? $"Undo: {undo}. Ctrl+Z. Nothing has reached the model yet." : "Nothing staged to undo yet.";
        RedoToolTip = _plan.RedoLabel is { } redo ? $"Redo: {redo}. Ctrl+Y." : "Nothing to redo.";
        UndoCommand.NotifyCanExecuteChanged();
        RedoCommand.NotifyCanExecuteChanged();
        ApplyCommand.NotifyCanExecuteChanged();

        if (counts.Changes > 0)
        {
            var parts = new[] { (counts.New, "create"), (counts.Rename, "rename"), (counts.Move, "move"), (counts.Edit, "rename + move"), (counts.Delete, "delete") }
                .Where(p => p.Item1 > 0)
                .Select(p => string.Create(CultureInfo.InvariantCulture, $"{p.Item1} to {p.Item2}"));
            var summary = string.Join(" · ", parts);
            if (_plan.Issues.FirstOrDefault(i => i.IsError) is { } blocking)
            {
                summary += $"\n\nFix first: {blocking.Message}";
            }

            ChangeSummary = summary;
        }
        else
        {
            ChangeSummary = "No changes pending.";
        }

        OnPropertyChanged(nameof(NamePreview));
        OnPropertyChanged(nameof(RenamePreview));
    }

    /// <summary>
    /// One line above the table saying what to do next. The tool has four tabs and a dozen
    /// options; without this the first question is always "so what do I press".
    /// </summary>
    private string NextStep(PlanSummary counts)
    {
        if (_plan.Rows.Count == 0)
        {
            return "Next — this model has no levels. Add some on 2 · Generate, or read the Guide tab.";
        }

        if (_plan.Issues.FirstOrDefault(i => i.IsError) is { } blocking)
        {
            return $"Next — fix this, then Apply: {blocking.Message}";
        }

        if (counts.Changes > 0)
        {
            return string.Create(CultureInfo.InvariantCulture, $"Next — press Apply changes to write {counts.Changes} staged change(s) to the model.");
        }

        return _scannedOnce
            ? "Nothing staged. Detect, Generate or Rename to stage a change — or drag a level in the drawing."
            : "Next — on 1 · Detect pick a source and press Scan for levels. Nothing reaches the model until you Apply.";
    }

    // ── helpers ──────────────────────────────────────────────────────

    /// <summary>Runs a Revit call or file read with the busy bar, turning every failure into the status badge.</summary>
    private async Task RunAsync(string busyText, Func<Task> work)
    {
        IsBusy = true;
        Status = StatusMessage.Info(busyText);
        try
        {
            await work().ConfigureAwait(true);
        }
        catch (ModelChangedException ex)
        {
            Status = StatusMessage.Error(ex.Message);
            await TryReloadAsync().ConfigureAwait(true);
        }
        catch (InvalidOperationException ex)
        {
            // Expected refusals (nothing selected, unreadable drawing): the message says why.
            FileLog.Info($"{ToolTitle}: {ex.Message}");
            Status = StatusMessage.Error(ex.Message);
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle} failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
            UpdateCounts();
        }
    }

    /// <summary>Reloads after a model switch; a failure here only leaves the old plan.</summary>
    private async Task TryReloadAsync()
    {
        try
        {
            OnSnapshot(await _repository.LoadAsync().ConfigureAwait(true));
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: reload failed", ex);
        }
    }

    /// <summary>
    /// Project-unit text for a level, from the snapshot. Revit formats on its own thread;
    /// anything moved since then falls back to plain metres rather than a stale string.
    /// </summary>
    private string FormatProject(double millimetres) =>
        _projectFormat.TryGetValue(Math.Round(millimetres, 3), out var known) && known.Length > 0
            ? known
            : ElevationText.FormatMetres(millimetres);

    private List<LevelRow> TickedRows() => _plan.Rows.Where(_ticked.Contains).ToList();

    private void RebuildBaseOptions()
    {
        var keep = BaseIndex;
        BaseOptions = ["Top of the stack", .. _plan.LiveRows().Select(r => string.Create(CultureInfo.InvariantCulture, $"{r.Name}  ({r.ElevationMm:F0})"))];
        BaseIndex = keep < BaseOptions.Count ? keep : 0;
    }

    private void SetTab(AutoLevelTab tab, bool selected)
    {
        if (selected)
        {
            SelectedTab = tab;
        }
    }

    partial void OnSelectedTabChanged(AutoLevelTab value)
    {
        OnPropertyChanged(nameof(NamePreview));
        OnPropertyChanged(nameof(RenamePreview));
    }

    private static double ParseMm(string? text, double fallback) => ElevationText.ParseElevationInput(text) ?? fallback;

    private static int? ParseInt(string? text) =>
        int.TryParse((text ?? string.Empty).Trim(), NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var value) ? value : null;

    private static string Clip(string text, int length) => text.Length > length ? text[..length] : text;

    private static string Plural(int count, string noun) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {noun}{(count == 1 ? string.Empty : "s")}");
}
