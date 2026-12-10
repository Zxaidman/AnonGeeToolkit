using System.Collections.ObjectModel;
using System.Globalization;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.DistanceRounding;
using AnonGee.Core.Results;
using AnonGee.Core.Settings;
using AnonGee.Core.Text;
using AnonGee.Core.Units;
using AnonGee.Revit.Documents;
using AnonGee.UI.Lists;
using AnonGee.UI.Status;
using AnonGee.UI.Windows;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace AnonGee.Features.Structural.RoundElementDist;

/// <summary>One measured row as the window lists it.</summary>
/// <param name="Row">The measurement.</param>
/// <param name="GroupLabel">"90.00 deg".</param>
/// <param name="JoinedSet">"set 2!" or "-".</param>
public sealed record DistanceLine(DistanceRow Row, string GroupLabel, string JoinedSet);

/// <summary>
/// Round Element Distance: check element distances against one correct datum per direction
/// group, round them to a design value, and move only what the user approves.
/// </summary>
/// <remarks>
/// Ported from RoundElementDist 1.1.0. The pyRevit tool chained four modal forms (settings,
/// direction groups, report, approval); here they are the sections of one modeless window,
/// worked top to bottom: Select, Check, Apply. Changing a setting discards the measurements
/// so a stale report can never be applied.
/// </remarks>
public sealed partial class RoundElementDistViewModel : ObservableObject
{
    /// <summary>Settings key in <see cref="ISettingsStore"/>.</summary>
    public const string SettingsKey = "RoundElementDist";

    private const string ToolTitle = "Round Element Distance";

    private readonly IElementDistanceService _service;
    private readonly IDialogService _dialogs;
    private readonly ISettingsStore _settingsStore;
    private DistanceSelection? _selection;
    private IReadOnlyList<DirectionGroup> _groups = [];
    private List<GroupMeasurement> _measured = [];
    private IReadOnlyList<CorrectionAction> _actions = [];
    private bool _loading;

    /// <summary>Creates the view model with the last-used settings.</summary>
    public RoundElementDistViewModel(IElementDistanceService service, IDialogService dialogs, ISettingsStore settingsStore)
    {
        _service = service ?? throw new ArgumentNullException(nameof(service));
        _dialogs = dialogs ?? throw new ArgumentNullException(nameof(dialogs));
        _settingsStore = settingsStore ?? throw new ArgumentNullException(nameof(settingsStore));
        Groups.CheckedChanged += (_, _) => CheckCommand.NotifyCanExecuteChanged();
        Fixes.CheckedChanged += (_, _) => ApplyCommand.NotifyCanExecuteChanged();
        LoadSettings(settingsStore.Load<DistanceRoundingSettings>(SettingsKey));
    }

    /// <summary>Window title.</summary>
    public string Title { get; } = ToolTitle;

    /// <summary>Datum choices.</summary>
    public IReadOnlyList<string> DatumOptions { get; } = ["Pick a correct ELEMENT per group", "Pick a correct POINT per group"];

    /// <summary>Reference choices.</summary>
    public IReadOnlyList<string> ReferenceOptions { get; } = ["Centre to centre (walls: core centreline)", "Face to face (walls: core faces)"];

    /// <summary>Rounding mode choices.</summary>
    public IReadOnlyList<string> ModeOptions { get; } = ["Nearest multiple", "Decimal places"];

    /// <summary>Increment choices, mm.</summary>
    public IReadOnlyList<string> IncrementOptions { get; } =
        DistanceRoundingSettings.Increments.Select(i => i.ToString(CultureInfo.InvariantCulture)).ToList();

    /// <summary>Decimal-place choices.</summary>
    public IReadOnlyList<string> DecimalOptions { get; } =
        DistanceRoundingSettings.DecimalChoices.Select(i => i.ToString(CultureInfo.InvariantCulture)).ToList();

    /// <summary>Selected datum option.</summary>
    [ObservableProperty]
    private int _datumIndex;

    /// <summary>Selected reference option.</summary>
    [ObservableProperty]
    private int _referenceIndex;

    /// <summary>Selected rounding mode.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsMultiple), nameof(IsDecimals))]
    private int _modeIndex;

    /// <summary>Selected increment.</summary>
    [ObservableProperty]
    private int _incrementIndex;

    /// <summary>Selected decimal places.</summary>
    [ObservableProperty]
    private int _decimalsIndex;

    /// <summary>Maximum automatic shift, as typed.</summary>
    [ObservableProperty]
    private string _maxShiftText = string.Empty;

    /// <summary>Direction tolerance in degrees, as typed.</summary>
    [ObservableProperty]
    private string _angleToleranceText = string.Empty;

    /// <summary>Place dimensions for corrected elements.</summary>
    [ObservableProperty]
    private bool _placeDimensions;

    /// <summary>True when rounding to a multiple (the increment box is active).</summary>
    public bool IsMultiple => ModeIndex == 0;

    /// <summary>True when rounding to decimals (the decimals box is active).</summary>
    public bool IsDecimals => ModeIndex == 1;

    /// <summary>Direction groups of the selection; ticked ones are checked.</summary>
    public CheckList<int> Groups { get; } = new();

    /// <summary>Datum of each measured group.</summary>
    public ObservableCollection<string> Datums { get; } = [];

    /// <summary>Every measured distance, by group then distance.</summary>
    public ObservableCollection<DistanceLine> Rows { get; } = [];

    /// <summary>Proposed moves; ticked ones are applied.</summary>
    public CheckList<int> Fixes { get; } = new();

    /// <summary>"24 elements selected" or a hint to select.</summary>
    [ObservableProperty]
    private string _selectionText = "Nothing selected yet.";

    /// <summary>Footer badge.</summary>
    [ObservableProperty]
    private StatusMessage _status = StatusMessage.Info("Select the elements to check.");

    /// <summary>True while a call into Revit is running.</summary>
    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(SelectCommand), nameof(CheckCommand), nameof(ApplyCommand))]
    private bool _isBusy;

    /// <summary>The settings as currently entered (bad numbers fall back to the defaults, as in the pyRevit form).</summary>
    public DistanceRoundingSettings CurrentSettings()
    {
        var defaults = new DistanceRoundingSettings();
        return new DistanceRoundingSettings
        {
            Datum = DatumIndex == 1 ? DatumKind.Point : DatumKind.Element,
            Reference = ReferenceIndex == 1 ? DistanceReference.FaceToFace : DistanceReference.CentreToCentre,
            Mode = ModeIndex == 1 ? RoundingMode.DecimalPlaces : RoundingMode.NearestMultiple,
            Increment = DistanceRoundingSettings.Increments[Math.Clamp(IncrementIndex, 0, DistanceRoundingSettings.Increments.Count - 1)],
            Decimals = DistanceRoundingSettings.DecimalChoices[Math.Clamp(DecimalsIndex, 0, DistanceRoundingSettings.DecimalChoices.Count - 1)],
            MaxShiftMm = Math.Abs(Length.ParseMillimetres(MaxShiftText) ?? defaults.MaxShiftMm),
            AngleToleranceDegrees = Math.Abs(ParseNumber(AngleToleranceText) ?? defaults.AngleToleranceDegrees),
            PlaceDimensions = PlaceDimensions,
        };
    }

    private bool CanSelect() => !IsBusy;

    /// <summary>Reads the selection (or asks for a pick) and sorts it into direction groups.</summary>
    [RelayCommand(CanExecute = nameof(CanSelect))]
    private async Task SelectAsync()
    {
        IsBusy = true;
        Status = StatusMessage.Info("Select the elements to check in the model, then Finish...");
        try
        {
            var selection = await _service.SelectAsync().ConfigureAwait(true);
            if (selection is null)
            {
                Status = StatusMessage.Info("Nothing selected.");
                return;
            }

            _selection = selection;
            var sets = selection.Clusters.Clusters.Count(c => c.Count > 1);
            SelectionText = $"{Plural.Of(selection.Elements.Count, "element")} selected"
                + (sets > 0 ? $", {Plural.Of(sets, "joined set")}" : string.Empty);
            RebuildGroups();
        }
#pragma warning disable CA1031 // Show every failure in the window; an exception escaping an async command would reach Revit.
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: selection failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanCheck() => !IsBusy && _selection is not null && Groups.CheckedCount > 0;

    /// <summary>Asks for a datum per ticked group, measures, and lists the proposed fixes.</summary>
    [RelayCommand(CanExecute = nameof(CanCheck))]
    private async Task CheckAsync()
    {
        if (_selection is not { } selection)
        {
            return;
        }

        var settings = CurrentSettings();
        _settingsStore.Save(SettingsKey, settings);
        ClearResults();
        IsBusy = true;
        try
        {
            var measured = new List<GroupMeasurement>();
            var skipped = 0;
            foreach (var group in Groups.CheckedValues.Select(i => _groups[i]))
            {
                Status = StatusMessage.Info($"Group {group.Label}: pick the correct {(settings.Datum == DatumKind.Point ? "point" : "element")} in the model (Esc skips the group).");
                var result = await _service.MeasureAsync(selection, group, settings).ConfigureAwait(true);
                if (result is null)
                {
                    skipped++;
                    continue;
                }

                var index = measured.Count;
                measured.Add(result with { Rows = result.Rows.Select(r => r with { Group = index }).ToList() });
            }

            Show(selection, measured, settings);
            var fixes = _actions.Count;
            var text = measured.Count == 0
                ? "No groups processed."
                : fixes == 0
                    ? $"Nothing to correct in {Plural.Of(Rows.Count, "distance")}."
                    : $"{Plural.Of(fixes, "fix", "fixes")} proposed; untick any you do not want, then Apply.";
            Status = skipped > 0 ? StatusMessage.Info($"{text} ({Plural.Of(skipped, "group")} skipped.)") : StatusMessage.Info(text);
        }
        catch (ModelChangedException ex)
        {
            ForgetSelection();
            Status = StatusMessage.Error(ex.Message.Replace("The list has been refreshed; check it", "Select the elements again", StringComparison.Ordinal));
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: check failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    private bool CanApply() => !IsBusy && Fixes.CheckedCount > 0;

    /// <summary>Moves the ticked fixes in one transaction.</summary>
    [RelayCommand(CanExecute = nameof(CanApply))]
    private async Task ApplyAsync()
    {
        if (_selection is not { } selection)
        {
            return;
        }

        var approved = Fixes.CheckedValues.Select(i => _actions[i]).ToList();
        var placeDimensions = CurrentSettings().PlaceDimensions;
        IsBusy = true;
        Status = StatusMessage.Info($"Moving {Plural.Of(approved.Count, "fix", "fixes")}...");
        try
        {
            var result = await _service.ApplyAsync(selection.Document, approved, _measured, placeDimensions).ConfigureAwait(true);
            ClearResults();
            var text = $"Moved {Plural.Of(result.Moved, "element")} ({Plural.Of(result.SetsMoved, "joined set")} rigidly)";
            if (placeDimensions)
            {
                text += result.ViewIsPlan ? $", {Plural.Of(result.Dimensions, "dimension")} placed" : "; no dimensions (the active view is not a plan)";
            }

            if (result.Failures.Count > 0)
            {
                var report = new RunReport(ToolTitle) { Headline = text + "." };
                foreach (var failure in result.Failures)
                {
                    report.Failure(failure);
                }

                _dialogs.ShowReport(report);
                Status = StatusMessage.Error($"{text}; {Plural.Of(result.Failures.Count, "move")} failed.");
            }
            else
            {
                Status = StatusMessage.Success(text + ". Check again to verify.");
            }
        }
        catch (ModelChangedException ex)
        {
            ForgetSelection();
            Status = StatusMessage.Error(ex.Message.Replace("The list has been refreshed; check it", "Select the elements again", StringComparison.Ordinal));
        }
#pragma warning disable CA1031
        catch (Exception ex)
#pragma warning restore CA1031
        {
            FileLog.Error($"{ToolTitle}: apply failed", ex);
            Status = StatusMessage.Error(ex.Message);
        }
        finally
        {
            IsBusy = false;
        }
    }

    partial void OnDatumIndexChanged(int value) => OnSettingChanged();

    partial void OnReferenceIndexChanged(int value) => OnSettingChanged();

    partial void OnModeIndexChanged(int value) => OnSettingChanged();

    partial void OnIncrementIndexChanged(int value) => OnSettingChanged();

    partial void OnDecimalsIndexChanged(int value) => OnSettingChanged();

    partial void OnMaxShiftTextChanged(string value) => OnSettingChanged();

    partial void OnPlaceDimensionsChanged(bool value)
    {
        // Dimensions are placed at Apply time; the measurements stay valid.
    }

    partial void OnAngleToleranceTextChanged(string value)
    {
        if (_loading)
        {
            return;
        }

        RebuildGroups();
    }

    private void OnSettingChanged()
    {
        if (_loading || Rows.Count == 0)
        {
            return;
        }

        ClearResults();
        Status = StatusMessage.Info("Settings changed: check the distances again.");
    }

    private void LoadSettings(DistanceRoundingSettings settings)
    {
        _loading = true;
        DatumIndex = settings.Datum == DatumKind.Point ? 1 : 0;
        ReferenceIndex = settings.Reference == DistanceReference.FaceToFace ? 1 : 0;
        ModeIndex = settings.Mode == RoundingMode.DecimalPlaces ? 1 : 0;
        IncrementIndex = Math.Max(0, DistanceRoundingSettings.Increments.ToList().IndexOf(settings.Increment));
        DecimalsIndex = Math.Max(0, DistanceRoundingSettings.DecimalChoices.ToList().IndexOf(settings.Decimals));
        MaxShiftText = settings.MaxShiftMm.ToString("0.###", CultureInfo.CurrentCulture);
        AngleToleranceText = settings.AngleToleranceDegrees.ToString("0.###", CultureInfo.CurrentCulture);
        PlaceDimensions = settings.PlaceDimensions;
        _loading = false;
    }

    private void RebuildGroups()
    {
        ClearResults();
        if (_selection is null)
        {
            return;
        }

        _groups = DirectionGrouper.Build(_selection.Directed, CurrentSettings().AngleToleranceDegrees);
        Groups.Reset(
            _groups.Select((g, i) => new SelectableItem<int>(i, g.Label, Plural.Of(g.MemberIds.Count, "element"), isChecked: true)),
            keepOrder: true);
        Status = _groups.Count == 0
            ? StatusMessage.Error("Could not read any direction from the selection.")
            : StatusMessage.Info($"{Plural.Of(_groups.Count, "direction group")}. Each ticked group gets its own datum and is measured along its own normal.");
        CheckCommand.NotifyCanExecuteChanged();
    }

    private void Show(DistanceSelection selection, List<GroupMeasurement> measured, DistanceRoundingSettings settings)
    {
        _measured = measured;
        foreach (var group in measured)
        {
            Datums.Add($"Group {group.Group.Label}: datum {group.Datum.Description}"
                + (group.Datum.NotParallel ? " (not parallel to this group)" : string.Empty));
        }

        Datums.Add($"Reference: {(settings.Reference == DistanceReference.FaceToFace ? "face to face" : "centre to centre")}  |  "
            + $"Rounding: {settings.DescribeRounding()}  |  Max shift: {settings.MaxShiftMm.ToString("0.###", CultureInfo.InvariantCulture)} mm");

        var rows = measured.SelectMany(m => m.Rows).OrderBy(r => r.Group).ThenBy(r => r.CurrentMm).ToList();
        foreach (var row in rows)
        {
            Rows.Add(new DistanceLine(row, measured[row.Group].Group.Label, selection.Clusters.Describe(row.Cluster)));
        }

        _actions = CorrectionPlanner.Plan(rows, selection.Clusters, measured.Select(m => m.Group).ToList());
        Fixes.Reset(_actions.Select((a, i) => new SelectableItem<int>(i, a.Text, a.IsSet ? "joined set" : string.Empty, isChecked: true)), keepOrder: true);
    }

    private void ClearResults()
    {
        _measured = [];
        _actions = [];
        Datums.Clear();
        Rows.Clear();
        Fixes.Reset([]);
    }

    private void ForgetSelection()
    {
        _selection = null;
        _groups = [];
        Groups.Reset([]);
        ClearResults();
        SelectionText = "Nothing selected yet.";
    }

    private static double? ParseNumber(string? text) =>
        double.TryParse(text, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
        || double.TryParse(text, NumberStyles.Float, CultureInfo.InvariantCulture, out value)
            ? value
            : null;
}
