using AnonGee.Core.Geometry2D;
namespace AnonGee.Core.Structural;

/// <summary>What a datum or placement plan decided for one row.</summary>
public enum PlanAction
{
    /// <summary>Not in the model: create it.</summary>
    Create,

    /// <summary>In the model, different from the sheet: change it.</summary>
    Modify,

    /// <summary>An existing level the sheet named in RenameFrom: rename it.</summary>
    Rename,

    /// <summary>In the model and agreeing: leave it.</summary>
    Matches,

    /// <summary>Cannot be done without a decision somebody has to make on purpose.</summary>
    Blocked,

    /// <summary>The row itself is unusable.</summary>
    Invalid,
}

/// <summary>Counts of plan actions, for a run's report.</summary>
/// <param name="Created">Rows to create.</param>
/// <param name="Modified">Rows to modify.</param>
/// <param name="Renamed">Levels to rename.</param>
/// <param name="Matched">Rows already right.</param>
/// <param name="Blocked">Rows refused.</param>
/// <param name="Invalid">Unusable rows.</param>
public sealed record PlanCounts(int Created, int Modified, int Renamed, int Matched, int Blocked, int Invalid)
{
    /// <summary>Counts <paramref name="actions"/>.</summary>
    public static PlanCounts Of(IEnumerable<PlanAction> actions)
    {
        ArgumentNullException.ThrowIfNull(actions);
        var list = actions.ToList();
        return new PlanCounts(
            list.Count(a => a == PlanAction.Create),
            list.Count(a => a == PlanAction.Modify),
            list.Count(a => a == PlanAction.Rename),
            list.Count(a => a == PlanAction.Matches),
            list.Count(a => a == PlanAction.Blocked),
            list.Count(a => a == PlanAction.Invalid));
    }
}

/// <summary>One row of the LEVELS sheet, coerced and remembering where it came from.</summary>
public sealed class LevelRow
{
    /// <summary>The level's name, as the sheet writes it.</summary>
    public required string Name { get; init; }

    /// <summary>
    /// The Project Base Point elevation in millimetres: what gets written, whichever column
    /// the sheet said was authoritative (<see cref="Datum.ResolveElevations"/> makes that true).
    /// </summary>
    public double? ElevationMm { get; set; }

    /// <summary>What the survey drawing reads at this level, if the sheet said.</summary>
    public double? ElevationSurveyMm { get; init; }

    /// <summary>Which of the two the sheet means. Blank is the project base point.</summary>
    public string ElevationBase { get; init; } = string.Empty;

    /// <summary>The existing level this row renames rather than being blocked by.</summary>
    public string RenameFrom { get; init; } = string.Empty;

    /// <summary>Level type name, if given.</summary>
    public string LevelType { get; init; } = string.Empty;

    /// <summary>Building-story flag; null means the sheet did not say, and is not changed.</summary>
    public bool? Story { get; init; }

    /// <summary>Free text.</summary>
    public string Comments { get; init; } = string.Empty;

    /// <summary>Excel row number.</summary>
    public int? Row { get; init; }

    /// <inheritdoc />
    public override string ToString() => $"LevelRow '{Name}' at {ElevationMm}";
}

/// <summary>A level already in the model.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Key">The caller's handle for it (an element id in Revit).</param>
/// <param name="ElevationMm">Its elevation.</param>
public sealed record ExistingLevel(string Name, long Key, double ElevationMm);

/// <summary>What one LEVELS row means for the model.</summary>
/// <param name="Row">The row.</param>
/// <param name="Action">What to do.</param>
/// <param name="Reason">Why, for anything but a plain create or match.</param>
/// <param name="Key">The existing level acted on, if any.</param>
/// <param name="CurrentMm">The existing level's elevation, if any.</param>
public sealed record LevelPlan(LevelRow Row, PlanAction Action, string Reason = "", long? Key = null, double? CurrentMm = null)
{
    /// <summary>True when this row changes the model.</summary>
    public bool WillWrite => Action is PlanAction.Create or PlanAction.Modify or PlanAction.Rename;
}

/// <summary>One row of the GRIDS sheet.</summary>
public sealed class GridRow
{
    /// <summary>The grid's name.</summary>
    public required string Name { get; init; }

    /// <summary>Start X, mm.</summary>
    public double? X1 { get; init; }

    /// <summary>Start Y, mm.</summary>
    public double? Y1 { get; init; }

    /// <summary>End X, mm.</summary>
    public double? X2 { get; init; }

    /// <summary>End Y, mm.</summary>
    public double? Y2 { get; init; }

    /// <summary>0 along +X, 90 along +Y. Null means the row did not say.</summary>
    public double? AngleDegrees { get; init; }

    /// <summary>Length when only a start and an angle are given.</summary>
    public double? LengthMm { get; init; }

    /// <summary>Bubble at the start, if the sheet said.</summary>
    public bool? BubbleStart { get; init; }

    /// <summary>Bubble at the end, if the sheet said.</summary>
    public bool? BubbleEnd { get; init; }

    /// <summary>Free text.</summary>
    public string Comments { get; init; } = string.Empty;

    /// <summary>Excel row number.</summary>
    public int? Row { get; init; }
}

/// <summary>A grid already in the model.</summary>
/// <param name="Name">Its name.</param>
/// <param name="Key">The caller's handle for it.</param>
/// <param name="Line">Where it runs, mm.</param>
public sealed record ExistingGrid(string Name, long Key, Segment2 Line);

/// <summary>What one GRIDS row means for the model.</summary>
/// <param name="Row">The row.</param>
/// <param name="Action">What to do.</param>
/// <param name="Reason">Why.</param>
/// <param name="Key">The existing grid, if any.</param>
/// <param name="Line">Where the sheet wants it, resolved from whichever columns it filled.</param>
/// <param name="CurrentLine">Where it is now, if it exists.</param>
public sealed record GridPlan(GridRow Row, PlanAction Action, string Reason = "", long? Key = null, Segment2? Line = null, Segment2? CurrentLine = null)
{
    /// <summary>True when this row changes the model.</summary>
    public bool WillWrite => Action is PlanAction.Create or PlanAction.Modify;
}

/// <summary>
/// Levels and grids, as a sheet describes them and as a model would have to change.
/// Pure: rows in, plans out. Ported from <c>rc_automation/datum.py</c>.
/// </summary>
/// <remarks>
/// Four rules, each a refusal to be clever. <b>Never delete</b>: a level the sheet does not
/// mention is left alone and reported. <b>Match by name only</b>: exact, then case- and
/// space-insensitive; the sheet is the naming authority, so a fuzzy match would silently
/// decide two differently named things are one. <b>Never create a second level at an
/// occupied elevation</b>: it is reported with the occupant's name. <b>Never rename</b>,
/// unless the row names the level to rename in RenameFrom.
/// </remarks>
public static class Datum
{
    /// <summary>Sheet name.</summary>
    public const string SheetLevels = "LEVELS";

    /// <summary>Sheet name.</summary>
    public const string SheetGrids = "GRIDS";

    /// <summary>Two elevations within this are the same: a feet round trip never lands exactly.</summary>
    public const double ElevationToleranceMm = 0.5;

    /// <summary>Two grid points within this are the same point.</summary>
    public const double PositionToleranceMm = 1.0;

    /// <summary>Two grid directions within this many degrees are the same direction.</summary>
    public const double AngleToleranceDegrees = 0.05;

    /// <summary>How far to draw a grid that gives an angle and no extent, when nothing else says.</summary>
    public const double DefaultGridLengthMm = 20000.0;

    /// <summary>What ElevationBase may say: the default, and what Revit writes.</summary>
    public const string BaseProject = "Project Base Point";

    /// <summary>What ElevationBase may say for a survey-measured row.</summary>
    public const string BaseSurvey = "Survey Point";

    // Folded heading prefixes. "level" is a name candidate and deliberately not an
    // elevation one: a column headed Level is what the level is called.
    private static readonly (string Field, string[] Names)[] LevelFields =
    [
        // Order matters: "Elevation Survey" and "ElevationBase" both start with
        // Elevation, so the specific ones are asked first or the survey column would be
        // taken for the elevation and the level built 100 m in the air.
        ("level_type", ["leveltype", "type"]),
        ("rename_from", ["renamefrom", "replaces", "wasnamed", "oldname"]),
        ("elevation_base", ["elevationbase", "basepoint", "datum"]),
        ("elevation_survey_mm", ["elevationsurvey", "surveyelevation", "survey"]),
        ("name", ["name", "levelname", "level"]),
        ("elevation_mm", ["elevation", "height", "rl", "value"]),
        ("story", ["story", "storey", "buildingstory", "isstory"]),
        ("comments", ["comment", "note"]),
    ];

    // Longest names first, so X1 cannot eat X2.
    private static readonly (string Field, string[] Names)[] GridFields =
    [
        ("bubble_start", ["bubblestart", "startbubble", "bubble1"]),
        ("bubble_end", ["bubbleend", "endbubble", "bubble2"]),
        ("x1", ["x1", "startx", "xstart", "x"]),
        ("y1", ["y1", "starty", "ystart", "y"]),
        ("x2", ["x2", "endx", "xend"]),
        ("y2", ["y2", "endy", "yend"]),
        ("angle_deg", ["angle", "bearing", "rotation"]),
        ("length_mm", ["length", "extent", "run"]),
        ("name", ["name", "grid", "gridname"]),
        ("comments", ["comment", "note"]),
    ];

    /// <summary>Reads the LEVELS sheet. The header is found rather than assumed.</summary>
    public static (IReadOnlyList<LevelRow> Rows, IReadOnlyList<ScheduleIssue> Issues) ParseLevels(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = SheetLevels, SheetUnit units = SheetUnit.Millimetres)
    {
        var issues = new List<ScheduleIssue>();
        var rows = grid ?? [];
        var (headerAt, columns) = FindHeader(rows, LevelFields, "name", "elevation_mm");
        if (headerAt is null)
        {
            issues.Add(ScheduleIssue.Error("No header row with a Name and an Elevation column.", sheet));
            return ([], issues);
        }

        var unitFor = ColumnUnits(rows[headerAt.Value], columns, units);
        var found = new List<LevelRow>();
        for (var offset = 0; offset < rows.Count - headerAt.Value - 1; offset++)
        {
            var values = Values(rows[headerAt.Value + 1 + offset], columns);
            var name = SheetValues.Text(values.GetValueOrDefault("name"));
            if (name.Length == 0)
            {
                continue; // A blank row is not an error.
            }

            var number = SheetValues.ToMm(SheetValues.Number(values.GetValueOrDefault("elevation_mm")), unitFor.GetValueOrDefault("elevation_mm", units));
            var survey = SheetValues.ToMm(SheetValues.Number(values.GetValueOrDefault("elevation_survey_mm")), unitFor.GetValueOrDefault("elevation_survey_mm", units));
            var row = new LevelRow
            {
                Name = name,
                ElevationMm = number,
                LevelType = SheetValues.Text(values.GetValueOrDefault("level_type")),
                Story = SheetValues.YesNo(values.GetValueOrDefault("story")),
                Comments = SheetValues.Text(values.GetValueOrDefault("comments")),
                Row = headerAt.Value + offset + 2,
                ElevationSurveyMm = survey,
                ElevationBase = SheetValues.Text(values.GetValueOrDefault("elevation_base")),
                RenameFrom = SheetValues.Text(values.GetValueOrDefault("rename_from")),
            };
            if (number is null && survey is null)
            {
                issues.Add(ScheduleIssue.Error($"'{name}' has no elevation this can read.", sheet, row.Row, "Elevation"));
            }

            found.Add(row);
        }

        if (found.Count == 0)
        {
            issues.Add(ScheduleIssue.Warning("The sheet names no levels.", sheet));
        }

        return (found, issues);
    }

    /// <summary>
    /// Settles which of a row's two elevations is the one to build.
    /// </summary>
    /// <remarks>
    /// <paramref name="surveyOffsetMm"/> is what the Survey Point reads where the Project
    /// Base Point reads zero, read from the model, never assumed. A survey-measured row is
    /// converted; without the offset it is left unbuildable and says why. A row giving both
    /// that disagrees with the offset is reported and not corrected: one number is wrong and
    /// this cannot know which.
    /// </remarks>
    public static IReadOnlyList<ScheduleIssue> ResolveElevations(IEnumerable<LevelRow> rows, double? surveyOffsetMm = null, string sheet = SheetLevels)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var issues = new List<ScheduleIssue>();
        var disagreed = new List<(LevelRow Row, double Delta)>();
        foreach (var row in rows)
        {
            var wantsSurvey = ScheduleText.Fold(row.ElevationBase).StartsWith(ScheduleText.Fold(BaseSurvey), StringComparison.Ordinal);
            if (wantsSurvey)
            {
                if (row.ElevationSurveyMm is null)
                {
                    issues.Add(ScheduleIssue.Error($"'{row.Name}' is measured from the survey point and has no survey elevation.", sheet, row.Row, "Elevation Survey"));
                    row.ElevationMm = null;
                }
                else if (surveyOffsetMm is null)
                {
                    issues.Add(ScheduleIssue.Error($"'{row.Name}' is measured from the survey point, and this model would not say where its survey point is.", sheet, row.Row, "ElevationBase"));
                    row.ElevationMm = null;
                }
                else
                {
                    row.ElevationMm = row.ElevationSurveyMm - surveyOffsetMm;
                }

                continue;
            }

            if (row.ElevationSurveyMm is not null && row.ElevationMm is not null && surveyOffsetMm is not null)
            {
                var expected = row.ElevationMm.Value + surveyOffsetMm.Value;
                if (Math.Abs(expected - row.ElevationSurveyMm.Value) > ElevationToleranceMm)
                {
                    disagreed.Add((row, row.ElevationSurveyMm.Value - row.ElevationMm.Value));
                }
            }
        }

        issues.AddRange(SurveyDisagreements(disagreed, surveyOffsetMm, sheet));
        return issues;
    }

    // Seven rows each saying "the survey elevation disagrees" is one fact: the workbook and
    // the model disagree about where the survey point is. One finding when every row is
    // out by the same amount; one each when they differ.
    private static List<ScheduleIssue> SurveyDisagreements(List<(LevelRow Row, double Delta)> disagreed, double? offset, string sheet)
    {
        if (disagreed.Count == 0 || offset is null)
        {
            return [];
        }

        var deltas = disagreed.Select(d => Math.Round(d.Delta, 3)).Distinct().ToList();
        if (deltas.Count == 1)
        {
            var first = disagreed[0].Row;
            return
            [
                ScheduleIssue.Warning(
                    $"All {disagreed.Count} level(s) put the survey point {ScheduleText.G(deltas[0])} mm above the project base point, and this model puts it {ScheduleText.G(offset.Value)} mm above. "
                    + $"One number is wrong and it is the same number every time — change INFO's SURVEY_OFFSET to {ScheduleText.G(offset.Value)}, or move the model's survey point. "
                    + "The project elevations are being built, which are the ones Revit stores.",
                    sheet, first.Row, "Elevation Survey"),
            ];
        }

        return disagreed.Select(d => ScheduleIssue.Warning(
            $"'{d.Row.Name}': the survey elevation says {ScheduleText.G(d.Row.ElevationSurveyMm)} and the project elevation says {ScheduleText.G(d.Row.ElevationMm)}, "
            + $"which with this model's survey offset of {ScheduleText.G(offset.Value)} should be {ScheduleText.G(d.Row.ElevationMm!.Value + offset.Value)}. Building the project elevation; one of the two is wrong.",
            sheet, d.Row.Row, "Elevation Survey")).ToList();
    }

    /// <summary>Plans every LEVELS row against the model's levels.</summary>
    public static (IReadOnlyList<LevelPlan> Plans, IReadOnlyList<ScheduleIssue> Issues) PlanLevels(
        IEnumerable<LevelRow> rows, IReadOnlyList<ExistingLevel>? existing, double toleranceMm = ElevationToleranceMm, string sheet = SheetLevels)
    {
        ArgumentNullException.ThrowIfNull(rows);
        existing ??= [];
        var issues = new List<ScheduleIssue>();
        var byName = new Dictionary<string, ExistingLevel>(StringComparer.Ordinal);
        var byFolded = new Dictionary<string, ExistingLevel>(StringComparer.Ordinal);
        foreach (var level in existing)
        {
            byName[level.Name] = level;
            byFolded.TryAdd(ScheduleText.Fold(level.Name), level);
        }

        var plans = new List<LevelPlan>();
        var seen = new Dictionary<string, int?>(StringComparer.Ordinal);
        var claimed = new HashSet<long>();
        foreach (var row in rows)
        {
            var folded = ScheduleText.Fold(row.Name);
            if (seen.TryGetValue(folded, out var firstRow))
            {
                plans.Add(new LevelPlan(row, PlanAction.Invalid, $"the sheet already has a level called '{row.Name}' on row {firstRow}"));
                issues.Add(ScheduleIssue.Error($"'{row.Name}' appears twice.", sheet, row.Row, "Name"));
                continue;
            }

            seen[folded] = row.Row;
            if (row.ElevationMm is null)
            {
                plans.Add(new LevelPlan(row, PlanAction.Invalid, "no elevation"));
                continue;
            }

            var match = byName.GetValueOrDefault(row.Name) ?? byFolded.GetValueOrDefault(folded);
            if (match is not null)
            {
                claimed.Add(match.Key);
                if (Math.Abs(match.ElevationMm - row.ElevationMm.Value) <= toleranceMm)
                {
                    plans.Add(new LevelPlan(row, PlanAction.Matches, string.Empty, match.Key, match.ElevationMm));
                }
                else
                {
                    plans.Add(new LevelPlan(row, PlanAction.Modify, $"{ScheduleText.G(match.ElevationMm)} mm in the model, {ScheduleText.G(row.ElevationMm.Value)} mm in the sheet", match.Key, match.ElevationMm));
                }

                if (match.Name != row.Name)
                {
                    issues.Add(ScheduleIssue.Info($"matched '{row.Name}' to the model's '{match.Name}'; levels are never renamed, because a rename changes what every view and sheet refers to", sheet, row.Row, "Name"));
                }

                continue;
            }

            var occupant = existing.FirstOrDefault(l => !claimed.Contains(l.Key) && Math.Abs(l.ElevationMm - row.ElevationMm.Value) <= toleranceMm);
            if (occupant is not null)
            {
                if (row.RenameFrom.Length > 0 && ScheduleText.Fold(row.RenameFrom) == ScheduleText.Fold(occupant.Name))
                {
                    var key = existing.First(l => ScheduleText.Fold(l.Name) == ScheduleText.Fold(occupant.Name)).Key;
                    claimed.Add(key);
                    plans.Add(new LevelPlan(row, PlanAction.Rename, $"renaming '{occupant.Name}', which the sheet asked for by name", key, row.ElevationMm));
                    issues.Add(ScheduleIssue.Info(
                        $"'{occupant.Name}' is being renamed to '{row.Name}'. The sheet named it in RenameFrom, which is the only way this happens — a level is never renamed on a guess, because a rename changes what every view and sheet refers to.",
                        sheet, row.Row, "RenameFrom"));
                    continue;
                }

                plans.Add(new LevelPlan(row, PlanAction.Blocked, $"'{occupant.Name}' is already at {ScheduleText.G(row.ElevationMm.Value)} mm"));
                issues.Add(ScheduleIssue.Error(
                    $"A level called '{occupant.Name}' already sits at {ScheduleText.G(row.ElevationMm.Value)} mm. Creating a second one there would give every plan view two candidates. "
                    + $"**Put '{occupant.Name}' in this row's RenameFrom column** and it will be renamed to '{row.Name}' instead — or change the elevation.",
                    sheet, row.Row, "Elevation"));
                continue;
            }

            plans.Add(new LevelPlan(row, PlanAction.Create));
        }

        foreach (var level in existing.Where(l => !claimed.Contains(l.Key)))
        {
            issues.Add(ScheduleIssue.Info($"the model has '{level.Name}' at {ScheduleText.G(level.ElevationMm)} mm and the sheet does not mention it — left alone", sheet));
        }

        return (plans, issues);
    }

    /// <summary>Reads the GRIDS sheet. A column that names its unit is believed over the job's.</summary>
    public static (IReadOnlyList<GridRow> Rows, IReadOnlyList<ScheduleIssue> Issues) ParseGrids(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = SheetGrids, SheetUnit units = SheetUnit.Millimetres)
    {
        var issues = new List<ScheduleIssue>();
        var rows = grid ?? [];
        var (headerAt, columns) = FindHeader(rows, GridFields, "name", "x1");
        if (headerAt is null)
        {
            issues.Add(ScheduleIssue.Error("No header row with a Name and an X1 column.", sheet));
            return ([], issues);
        }

        var unitFor = ColumnUnits(rows[headerAt.Value], columns, units);
        double? Measure(Dictionary<string, string?> values, string field) =>
            SheetValues.ToMm(SheetValues.Number(values.GetValueOrDefault(field)), unitFor.GetValueOrDefault(field, units));

        var found = new List<GridRow>();
        for (var offset = 0; offset < rows.Count - headerAt.Value - 1; offset++)
        {
            var values = Values(rows[headerAt.Value + 1 + offset], columns);
            var name = SheetValues.Text(values.GetValueOrDefault("name"));
            if (name.Length == 0)
            {
                continue;
            }

            found.Add(new GridRow
            {
                Name = name,
                X1 = Measure(values, "x1"),
                Y1 = Measure(values, "y1"),
                X2 = Measure(values, "x2"),
                Y2 = Measure(values, "y2"),

                // An angle is not a length and is never scaled.
                AngleDegrees = SheetValues.Number(values.GetValueOrDefault("angle_deg")),
                LengthMm = Measure(values, "length_mm"),
                BubbleStart = SheetValues.YesNo(values.GetValueOrDefault("bubble_start")),
                BubbleEnd = SheetValues.YesNo(values.GetValueOrDefault("bubble_end")),
                Comments = SheetValues.Text(values.GetValueOrDefault("comments")),
                Row = headerAt.Value + offset + 2,
            });
        }

        if (found.Count == 0)
        {
            issues.Add(ScheduleIssue.Warning("The sheet names no grids.", sheet));
        }

        return (found, issues);
    }

    /// <summary>
    /// How long to draw a grid that gave an angle and no extent: the span of every grid in
    /// the sheet that did say, which makes a mixed sheet look deliberate rather than ragged.
    /// </summary>
    public static double DefaultLength(IEnumerable<GridRow> rows, double fallback = DefaultGridLengthMm)
    {
        ArgumentNullException.ThrowIfNull(rows);
        var points = new List<Point2>();
        foreach (var row in rows)
        {
            if (row.X1 is not null && row.Y1 is not null)
            {
                points.Add(new Point2(row.X1.Value, row.Y1.Value));
            }

            if (row.X2 is not null && row.Y2 is not null)
            {
                points.Add(new Point2(row.X2.Value, row.Y2.Value));
            }
        }

        if (points.Count < 2)
        {
            return fallback;
        }

        var span = Math.Max(points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y));
        return span > 0 ? span : fallback;
    }

    /// <summary>
    /// Where a row's grid runs, or null and why not. Both ends given is the line (an angle
    /// that disagrees is worth a word, but the points win); a start and an angle use the
    /// row's own length or the sheet's extent; anything else is not a grid yet.
    /// </summary>
    public static (Segment2? Line, string Note) GridLine(GridRow row, double? lengthMm = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        if (row.X1 is null || row.Y1 is null)
        {
            return (null, "no start point");
        }

        if (row.X2 is not null && row.Y2 is not null)
        {
            var line = new Segment2(new Point2(row.X1.Value, row.Y1.Value), new Point2(row.X2.Value, row.Y2.Value));
            if (Math.Abs(row.X2.Value - row.X1.Value) < 1e-9 && Math.Abs(row.Y2.Value - row.Y1.Value) < 1e-9)
            {
                return (null, "both ends are the same point");
            }

            if (row.AngleDegrees is not null)
            {
                var drawn = GridGeometry.AngleOf(line);
                var wanted = GridGeometry.PyMod(row.AngleDegrees.Value, 180.0);
                if (GridGeometry.AngleGap(drawn, wanted) > AngleToleranceDegrees)
                {
                    return (line, $"the points run at {ScheduleText.G(drawn)}° and the Angle column says {ScheduleText.G(row.AngleDegrees.Value)}° - the points win, because they say more");
                }
            }

            return (line, string.Empty);
        }

        if (row.AngleDegrees is null)
        {
            return (null, "no end point and no angle");
        }

        var run = row.LengthMm is > 0 ? row.LengthMm.Value : (lengthMm is > 0 ? lengthMm.Value : DefaultGridLengthMm);
        var direction = GridGeometry.Direction(row.AngleDegrees.Value);
        return (new Segment2(new Point2(row.X1.Value, row.Y1.Value), new Point2(row.X1.Value + (direction.X * run), row.Y1.Value + (direction.Y * run))), string.Empty);
    }

    /// <summary>
    /// Plans every GRIDS row against the model's grids. Besides the level rules: a grid whose
    /// line runs a different way is never redrawn, because recreating it loses anything
    /// dimensioned or constrained to it.
    /// </summary>
    public static (IReadOnlyList<GridPlan> Plans, IReadOnlyList<ScheduleIssue> Issues) PlanGrids(
        IReadOnlyList<GridRow> rows, IReadOnlyList<ExistingGrid>? existing, string sheet = SheetGrids)
    {
        ArgumentNullException.ThrowIfNull(rows);
        existing ??= [];
        var issues = new List<ScheduleIssue>();
        var byName = new Dictionary<string, ExistingGrid>(StringComparer.Ordinal);
        var byFolded = new Dictionary<string, ExistingGrid>(StringComparer.Ordinal);
        foreach (var grid in existing)
        {
            byName[grid.Name] = grid;
            byFolded.TryAdd(ScheduleText.Fold(grid.Name), grid);
        }

        var length = DefaultLength(rows);
        var plans = new List<GridPlan>();
        var seen = new Dictionary<string, int?>(StringComparer.Ordinal);
        var claimed = new HashSet<long>();
        foreach (var row in rows)
        {
            var folded = ScheduleText.Fold(row.Name);
            if (seen.TryGetValue(folded, out var firstRow))
            {
                plans.Add(new GridPlan(row, PlanAction.Invalid, $"the sheet already has a grid called '{row.Name}' on row {firstRow}"));
                issues.Add(ScheduleIssue.Error($"'{row.Name}' appears twice.", sheet, row.Row, "Name"));
                continue;
            }

            seen[folded] = row.Row;
            var (line, note) = GridLine(row, length);
            if (line is null)
            {
                plans.Add(new GridPlan(row, PlanAction.Invalid, note));
                issues.Add(ScheduleIssue.Error($"'{row.Name}': {note}.", sheet, row.Row, "X1"));
                continue;
            }

            if (note.Length > 0)
            {
                issues.Add(ScheduleIssue.Warning($"'{row.Name}': {note}", sheet, row.Row, "Angle"));
            }

            var match = byName.GetValueOrDefault(row.Name) ?? byFolded.GetValueOrDefault(folded);
            if (match is not null)
            {
                claimed.Add(match.Key);
                if (GridGeometry.SameLine(line, match.Line, PositionToleranceMm, AngleToleranceDegrees))
                {
                    plans.Add(new GridPlan(row, PlanAction.Matches, string.Empty, match.Key, line, match.Line));
                }
                else if (GridGeometry.AngleGap(GridGeometry.AngleOf(line.Value), GridGeometry.AngleOf(match.Line)) > AngleToleranceDegrees)
                {
                    plans.Add(new GridPlan(row, PlanAction.Blocked,
                        $"runs at {ScheduleText.G(GridGeometry.AngleOf(match.Line))}° in the model and {ScheduleText.G(GridGeometry.AngleOf(line.Value))}° in the sheet",
                        match.Key, line, match.Line));
                    issues.Add(ScheduleIssue.Error(
                        $"'{row.Name}' runs at a different angle in the model. Changing a grid's direction means recreating it, which loses anything dimensioned or constrained to it - so this one is left alone.",
                        sheet, row.Row, "Angle"));
                }
                else
                {
                    plans.Add(new GridPlan(row, PlanAction.Modify, "moved to the sheet's position", match.Key, line, match.Line));
                }

                if (match.Name != row.Name)
                {
                    issues.Add(ScheduleIssue.Info($"matched '{row.Name}' to the model's '{match.Name}'; grids are never renamed", sheet, row.Row, "Name"));
                }

                continue;
            }

            var occupant = existing.FirstOrDefault(g => !claimed.Contains(g.Key) && GridGeometry.SameLine(line, g.Line, PositionToleranceMm, AngleToleranceDegrees));
            if (occupant is not null)
            {
                plans.Add(new GridPlan(row, PlanAction.Blocked, $"'{occupant.Name}' is already on that line", null, line));
                issues.Add(ScheduleIssue.Error(
                    $"A grid called '{occupant.Name}' already runs along that line. Creating a second one there would put two labels on one line - rename one of them, or move it.",
                    sheet, row.Row, "Name"));
                continue;
            }

            plans.Add(new GridPlan(row, PlanAction.Create, string.Empty, null, line));
        }

        foreach (var grid in existing.Where(g => !claimed.Contains(g.Key)))
        {
            issues.Add(ScheduleIssue.Info($"the model has a grid called '{grid.Name}' that the sheet does not mention - left alone", sheet));
        }

        return (plans, issues);
    }

    internal static (int? HeaderAt, Dictionary<int, string> Columns) FindHeader(
        IReadOnlyList<IReadOnlyList<string>> rows, IReadOnlyList<(string Field, string[] Names)> fields, params string[] required)
    {
        for (var index = 0; index < rows.Count; index++)
        {
            var found = SheetValues.HeaderMap(rows[index], fields);
            if (required.All(found.ContainsValue))
            {
                return (index, found);
            }
        }

        return (null, []);
    }

    internal static Dictionary<string, SheetUnit> ColumnUnits(IReadOnlyList<string> header, Dictionary<int, string> columns, SheetUnit units)
    {
        var byField = new Dictionary<string, SheetUnit>(StringComparer.Ordinal);
        foreach (var (index, field) in columns)
        {
            byField[field] = (index < header.Count ? SheetValues.UnitInHeader(header[index]) : null) ?? units;
        }

        return byField;
    }

    internal static Dictionary<string, string?> Values(IReadOnlyList<string> row, Dictionary<int, string> columns)
    {
        var values = new Dictionary<string, string?>(StringComparer.Ordinal);
        foreach (var (index, field) in columns)
        {
            values[field] = SheetValues.Cell(row, index);
        }

        return values;
    }
}
