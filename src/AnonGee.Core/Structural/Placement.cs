using AnonGee.Core.Geometry2D;
namespace AnonGee.Core.Structural;

/// <summary>
/// One row of a placement sheet, coerced and remembering where it came from. One class for
/// columns, footings, beams, slabs and stairs, because they differ in what they span rather
/// than in how they are found. Text the sheet did not carry is empty; a number it did not
/// carry is null, and null means "the sheet did not say", never zero.
/// </summary>
public sealed class PlacementRow
{
    /// <summary>The schedule label. Repeats on purpose.</summary>
    public string Mark { get; set; } = string.Empty;

    /// <summary>The type the row places.</summary>
    public string TypeMark { get; set; } = string.Empty;

    /// <summary>The grid along X (usually a letter).</summary>
    public string GridX { get; set; } = string.Empty;

    /// <summary>The grid along Y (usually a number).</summary>
    public string GridY { get; set; } = string.Empty;

    /// <summary>Offset from the intersection, or the absolute X when no grid is named, mm.</summary>
    public double? OffsetXMm { get; set; }

    /// <summary>Offset from the intersection, or the absolute Y when no grid is named, mm.</summary>
    public double? OffsetYMm { get; set; }

    /// <summary>The storey a column belongs to.</summary>
    public string Storey { get; set; } = string.Empty;

    /// <summary>A column's base level.</summary>
    public string BaseLevel { get; set; } = string.Empty;

    /// <summary>A column's or flight's top level.</summary>
    public string TopLevel { get; set; } = string.Empty;

    /// <summary>A column's base offset, mm.</summary>
    public double? BaseOffsetMm { get; set; }

    /// <summary>A column's or footing's top offset, mm.</summary>
    public double? TopOffsetMm { get; set; }

    /// <summary>The level a footing, beam, slab or flight sits on.</summary>
    public string Level { get; set; } = string.Empty;

    /// <summary>Rotation in degrees.</summary>
    public double? RotationDegrees { get; set; }

    /// <summary>The rebar schedule a column names.</summary>
    public string Rebar { get; set; } = string.Empty;

    /// <summary>A footing's outline text.</summary>
    public string Outline { get; set; } = string.Empty;

    /// <summary>Free text.</summary>
    public string Comments { get; set; } = string.Empty;

    /// <summary>Excel row number.</summary>
    public int? Row { get; set; }

    /// <summary>Start grid along X of a span.</summary>
    public string FromGridX { get; set; } = string.Empty;

    /// <summary>Start grid along Y of a span.</summary>
    public string FromGridY { get; set; } = string.Empty;

    /// <summary>End grid along X of a span.</summary>
    public string ToGridX { get; set; } = string.Empty;

    /// <summary>End grid along Y of a span.</summary>
    public string ToGridY { get; set; } = string.Empty;

    /// <summary>A span's label within its group.</summary>
    public string Span { get; set; } = string.Empty;

    /// <summary>What the element does where it meets another one.</summary>
    public string EdgeRule { get; set; } = string.Empty;

    /// <summary>Vertical offset of a beam, slab or flight, mm.</summary>
    public double? OffsetMm { get; set; }

    /// <summary>Filled in by <see cref="Placement.Locate"/>, once the grids are known.</summary>
    public Point2? PointMm { get; set; }

    /// <summary>The first end of a beam, or a corner of a panel.</summary>
    public Point2? StartMm { get; set; }

    /// <summary>The other end of a beam, or the opposite corner of a panel.</summary>
    public Point2? EndMm { get; set; }

    /// <summary>
    /// What a second run matches on: position and storey, not the mark, which repeats by
    /// design. A row with no storey (a footing) keys on position alone.
    /// </summary>
    public string Key => string.Join(
        "\u001f",
        GridX,
        GridY,
        Storey,
        ScheduleText.Fixed(Math.Round(OffsetXMm ?? 0.0, 1), 1),
        ScheduleText.Fixed(Math.Round(OffsetYMm ?? 0.0, 1), 1));

    /// <summary>What identifies a beam or a panel: the two grid pairs and the level.</summary>
    public string SpanKey => string.Join("\u001f", Level, FromGridX, FromGridY, ToGridX, ToGridY);

    /// <summary>
    /// What goes in Revit's Mark, which Revit expects to be unique per instance: the schedule
    /// label plus where it stands and its storey or level, unless the mark already carries it
    /// (for example <c>C1-A1-S1</c>).
    /// </summary>
    public string UniqueMark
    {
        get
        {
            var parts = new List<string> { Mark.Length > 0 ? Mark : "?" };
            var where = GridX + GridY;
            if (where.Length == 0 && FromGridX.Length > 0)
            {
                where = FromGridX + FromGridY + ToGridX + ToGridY;
            }

            if (where.Length > 0)
            {
                parts.Add(where);
            }

            var suffix = Storey.Length > 0
                ? Storey
                : (Level.Length > 0 ? Level.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries).FirstOrDefault() ?? string.Empty : string.Empty);
            if (suffix.Length > 0 && !Mark.Contains(suffix, StringComparison.Ordinal))
            {
                parts.Add(suffix);
            }

            return string.Join("-", parts);
        }
    }

    /// <inheritdoc />
    public override string ToString() => $"PlacementRow '{Mark}' at {GridX}{GridY}";
}

/// <summary>Something already in the model, as the placement planner sees it.</summary>
/// <param name="Key">The caller's handle for it (an element id in Revit).</param>
/// <param name="Point">Where it stands, mm.</param>
/// <param name="Level">The level it is on.</param>
/// <param name="TypeName">Its type's name.</param>
public sealed record ExistingPlacement(long Key, Point2? Point, string Level, string TypeName);

/// <summary>What one placement row means for the model.</summary>
/// <param name="Row">The row.</param>
/// <param name="Action">What to do.</param>
/// <param name="Reason">Why.</param>
/// <param name="Existing">The element already there, if any.</param>
public sealed record PlacementPlan(PlacementRow Row, PlanAction Action, string Reason = "", long? Existing = null)
{
    /// <summary>True when this row changes the model.</summary>
    public bool WillWrite => Action is PlanAction.Create or PlanAction.Modify;
}

/// <summary>What a TYPES sheet row says about a type's size, mm. Null means the sheet did not say.</summary>
/// <param name="LengthMm">Length.</param>
/// <param name="WidthMm">Width.</param>
/// <param name="DepthMm">Depth.</param>
/// <param name="ThicknessMm">Thickness.</param>
public sealed record TypeSizes(double? LengthMm, double? WidthMm, double? DepthMm, double? ThicknessMm);

/// <summary>A STAIR_TYPES row, mm. The riser is nominal: the built riser divides the rise evenly.</summary>
/// <param name="WidthMm">Flight width.</param>
/// <param name="WaistMm">Waist thickness.</param>
/// <param name="TreadMm">Going per tread.</param>
/// <param name="RiserMm">Nominal rise per step.</param>
public sealed record StairTypeSizes(double? WidthMm, double? WaistMm, double? TreadMm, double? RiserMm);

/// <summary>
/// Where a column, footing, beam, slab or stair goes, decided before any of it touches Revit.
/// Pure: rows in, plans out. Ported from <c>rc_automation/placement.py</c>.
/// </summary>
/// <remarks>
/// The key is the position, not the mark: a column at A1 marked C1 is C1 all the way up, so
/// a mark cannot be what a second run matches on. Nothing is deleted, ever. Nothing is moved
/// by default: a column found nowhere near where the sheet wants one is not the same column.
/// </remarks>
public static class Placement
{
    /// <summary>Sheet name.</summary>
    public const string SheetColumns = "COLUMN_PLACEMENT";

    /// <summary>Sheet name.</summary>
    public const string SheetFootings = "FOOTING_PLACEMENT";

    /// <summary>Sheet name.</summary>
    public const string SheetBeams = "BEAM_PLACEMENT";

    /// <summary>Sheet name.</summary>
    public const string SheetSlabs = "SLAB_PLACEMENT";

    /// <summary>Sheet name.</summary>
    public const string SheetStairs = "STAIR_PLACEMENT";

    /// <summary>Two positions within this are the same position. Generous on purpose.</summary>
    public const double PositionToleranceMm = 5.0;

    private static readonly string[] MarkNames = ["mark", "id", "ref"];
    private static readonly string[] TypeMarkNames = ["typemark", "type", "section", "size"];
    private static readonly string[] GridXNames = ["gridx", "gridalongx", "gridletter", "grid1"];
    private static readonly string[] GridYNames = ["gridy", "gridalongy", "gridnumber", "grid2"];
    private static readonly string[] OffsetXNames = ["offsetx", "dx", "ex"];
    private static readonly string[] OffsetYNames = ["offsety", "dy", "ey"];
    private static readonly string[] StoreyNames = ["storey", "story", "lift", "stage"];
    private static readonly string[] BaseLevelNames = ["baselevel", "frombase", "bottomlevel"];
    private static readonly string[] TopLevelNames = ["toplevel", "totop", "uptolevel"];
    private static readonly string[] BaseOffsetNames = ["baseoffset", "bottomoffset"];
    private static readonly string[] TopOffsetNames = ["topoffset", "toffset"];
    private static readonly string[] LevelNames = ["level", "onlevel", "atlevel"];
    private static readonly string[] RotationNames = ["rotation", "angle", "turn"];
    private static readonly string[] RebarNames = ["rebarschedule", "rebar", "cage", "schedule"];
    private static readonly string[] OutlineNames = ["outline", "polygon", "shape"];
    private static readonly string[] CommentNames = ["comment", "note"];
    private static readonly string[] FromGridXNames = ["fromgridx", "startgridx", "gridxfrom"];
    private static readonly string[] FromGridYNames = ["fromgridy", "startgridy", "gridyfrom"];
    private static readonly string[] ToGridXNames = ["togridx", "endgridx", "gridxto"];
    private static readonly string[] ToGridYNames = ["togridy", "endgridy", "gridyto"];
    private static readonly string[] SpanNames = ["span", "bay", "segment"];
    private static readonly string[] EdgeRuleNames = ["edgerule", "endprep", "edge", "rule", "end"];
    private static readonly string[] OffsetNames = ["offset", "z", "drop"];

    // Every pair that shares a prefix is ordered longest-first.
    private static readonly (string Field, string[] Names)[] ColumnFields =
    [
        ("type_mark", TypeMarkNames), ("rebar", RebarNames),
        ("base_offset_mm", BaseOffsetNames), ("top_offset_mm", TopOffsetNames),
        ("base_level", BaseLevelNames), ("top_level", TopLevelNames),
        ("offset_x_mm", OffsetXNames), ("offset_y_mm", OffsetYNames),
        ("grid_x", GridXNames), ("grid_y", GridYNames),
        ("storey", StoreyNames), ("rotation_deg", RotationNames),
        ("mark", MarkNames), ("comments", CommentNames),
    ];

    private static readonly (string Field, string[] Names)[] FootingFields =
    [
        ("type_mark", TypeMarkNames),
        ("top_offset_mm", TopOffsetNames),
        ("offset_x_mm", OffsetXNames), ("offset_y_mm", OffsetYNames),
        ("grid_x", GridXNames), ("grid_y", GridYNames),
        ("level", LevelNames), ("rotation_deg", RotationNames),
        ("outline", OutlineNames), ("mark", MarkNames), ("comments", CommentNames),
    ];

    private static readonly (string Field, string[] Names)[] BeamFields =
    [
        ("type_mark", TypeMarkNames), ("span", SpanNames), ("edge_rule", EdgeRuleNames),
        ("from_grid_x", FromGridXNames), ("from_grid_y", FromGridYNames),
        ("to_grid_x", ToGridXNames), ("to_grid_y", ToGridYNames),
        ("level", LevelNames), ("offset_mm", OffsetNames),
        ("mark", MarkNames), ("comments", CommentNames),
    ];

    private static readonly (string Field, string[] Names)[] SlabFields =
    [
        ("type_mark", TypeMarkNames), ("edge_rule", EdgeRuleNames),
        ("from_grid_x", FromGridXNames), ("from_grid_y", FromGridYNames),
        ("to_grid_x", ToGridXNames), ("to_grid_y", ToGridYNames),
        ("level", LevelNames), ("offset_mm", OffsetNames),
        ("mark", MarkNames), ("comments", CommentNames),
    ];

    private static readonly (string Field, string[] Names)[] StairFields =
    [
        ("type_mark", TypeMarkNames), ("span", SpanNames),
        ("from_grid_x", FromGridXNames), ("from_grid_y", FromGridYNames),
        ("to_grid_x", ToGridXNames), ("to_grid_y", ToGridYNames),
        ("level", LevelNames), ("top_level", TopLevelNames),
        ("offset_mm", OffsetNames),
        ("mark", MarkNames), ("comments", CommentNames),
    ];

    // Depth and thickness are kept apart: a column is Width x Depth, a pad is
    // Length x Width x Thickness.
    private static readonly (string Field, string[] Names)[] TypeFields =
    [
        ("type_mark", TypeMarkNames), ("thickness_mm", ["thickness", "t"]),
        ("depth_mm", ["depth", "d"]), ("length_mm", ["length", "l"]),
        ("width_mm", ["width", "w", "breadth", "b"]),
    ];

    private static readonly (string Field, string[] Names)[] StairTypeFields =
    [
        ("type_mark", TypeMarkNames), ("waist_mm", ["waist", "waistthickness", "waistthk"]),
        ("tread_mm", ["tread", "going", "goingpertread"]), ("riser_mm", ["riser", "rise", "riseperstep"]),
        ("width_mm", ["width", "w", "breadth", "b"]),
    ];

    /// <summary>
    /// Reads a placement sheet. <paramref name="required"/> are the fields the header row must
    /// have to be the header. A blank row is skipped, not failed.
    /// </summary>
    public static (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) Parse(
        IReadOnlyList<IReadOnlyList<string>>? grid,
        IReadOnlyList<(string Field, string[] Names)> fields,
        IReadOnlyList<string> required,
        string sheet,
        SheetUnit units = SheetUnit.Millimetres)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(required);
        var issues = new List<ScheduleIssue>();
        var rows = grid ?? [];
        var (headerAt, columns) = Datum.FindHeader(rows, fields, [.. required]);
        if (headerAt is null)
        {
            issues.Add(ScheduleIssue.Error($"No header row with {string.Join(" and a ", required)}.", sheet));
            return ([], issues);
        }

        var unitFor = Datum.ColumnUnits(rows[headerAt.Value], columns, units);
        var found = new List<PlacementRow>();
        for (var offset = 0; offset < rows.Count - headerAt.Value - 1; offset++)
        {
            var values = Datum.Values(rows[headerAt.Value + 1 + offset], columns);
            if (!values.Values.Any(v => SheetValues.Text(v).Length > 0))
            {
                continue;
            }

            var row = new PlacementRow { Row = headerAt.Value + offset + 2 };
            foreach (var (field, _) in fields)
            {
                var value = values.GetValueOrDefault(field);
                if (field.EndsWith("_mm", StringComparison.Ordinal))
                {
                    SetNumber(row, field, SheetValues.ToMm(SheetValues.Number(value), unitFor.GetValueOrDefault(field, units)));
                }
                else if (field.EndsWith("_deg", StringComparison.Ordinal))
                {
                    SetNumber(row, field, SheetValues.Number(value));
                }
                else
                {
                    SetText(row, field, SheetValues.Text(value));
                }
            }

            found.Add(row);
        }

        if (found.Count == 0)
        {
            issues.Add(ScheduleIssue.Warning("The sheet places nothing.", sheet));
        }

        return (found, issues);
    }

    /// <summary>Reads COLUMN_PLACEMENT.</summary>
    public static (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) ParseColumns(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = SheetColumns, SheetUnit units = SheetUnit.Millimetres) =>
        Parse(grid, ColumnFields, ["mark", "grid_x"], sheet, units);

    /// <summary>Reads FOOTING_PLACEMENT.</summary>
    public static (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) ParseFootings(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = SheetFootings, SheetUnit units = SheetUnit.Millimetres) =>
        Parse(grid, FootingFields, ["mark", "grid_x"], sheet, units);

    /// <summary>Reads SLAB_PLACEMENT.</summary>
    public static (IReadOnlyList<PlacementRow> Rows, IReadOnlyList<ScheduleIssue> Issues) ParseSlabs(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = SheetSlabs, SheetUnit units = SheetUnit.Millimetres) =>
        Parse(grid, SlabFields, ["mark", "from_grid_x"], sheet, units);

    /// <summary>
    /// Reads BEAM_PLACEMENT into groups, not rows: a blank row separates one beam from the
    /// next, and a continuous beam is a group of rows sharing a mark. The blank rows are
    /// load-bearing, so this parser must not skip them.
    /// </summary>
    public static (IReadOnlyList<IReadOnlyList<PlacementRow>> Groups, IReadOnlyList<ScheduleIssue> Issues) ParseBeams(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = SheetBeams, SheetUnit units = SheetUnit.Millimetres) =>
        ParseGroups(grid, BeamFields, sheet, units);

    /// <summary>
    /// Reads STAIR_PLACEMENT into groups exactly like beams: a straight flight is one row, a
    /// dog-leg is two rows sharing a mark with a blank row after them.
    /// </summary>
    public static (IReadOnlyList<IReadOnlyList<PlacementRow>> Groups, IReadOnlyList<ScheduleIssue> Issues) ParseStairs(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = SheetStairs, SheetUnit units = SheetUnit.Millimetres) =>
        ParseGroups(grid, StairFields, sheet, units);

    /// <summary>Reads a TYPES sheet: folded type mark to sizes in millimetres.</summary>
    public static (IReadOnlyDictionary<string, TypeSizes> Types, IReadOnlyList<ScheduleIssue> Issues) ParseTypes(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = "", SheetUnit units = SheetUnit.Millimetres)
    {
        var (raw, issues) = ParseTypeSheet(grid, TypeFields, ["length_mm", "width_mm", "depth_mm", "thickness_mm"], sheet, units);
        var types = raw.ToDictionary(
            p => p.Key,
            p => new TypeSizes(p.Value["length_mm"], p.Value["width_mm"], p.Value["depth_mm"], p.Value["thickness_mm"]),
            StringComparer.Ordinal);
        return (types, issues);
    }

    /// <summary>Reads STAIR_TYPES: folded type mark to width, waist, tread and nominal riser.</summary>
    public static (IReadOnlyDictionary<string, StairTypeSizes> Types, IReadOnlyList<ScheduleIssue> Issues) ParseStairTypes(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = "STAIR_TYPES", SheetUnit units = SheetUnit.Millimetres)
    {
        var (raw, issues) = ParseTypeSheet(grid, StairTypeFields, ["width_mm", "waist_mm", "tread_mm", "riser_mm"], sheet, units);
        var types = raw.ToDictionary(
            p => p.Key,
            p => new StairTypeSizes(p.Value["width_mm"], p.Value["waist_mm"], p.Value["tread_mm"], p.Value["riser_mm"]),
            StringComparer.Ordinal);
        return (types, issues);
    }

    /// <summary>
    /// Fills in <see cref="PlacementRow.PointMm"/> on every row. <paramref name="intersection"/>
    /// crosses two grids by name. The grid is asked first and the offset added; a row naming
    /// no grid reads its offsets as absolute coordinates; a row naming a grid the model does
    /// not have is reported and left without a point.
    /// </summary>
    public static IReadOnlyList<ScheduleIssue> Locate(
        IEnumerable<PlacementRow> rows, Func<string, string, (Point2? Point, string Note)> intersection, string sheet = SheetColumns)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(intersection);
        var issues = new List<ScheduleIssue>();
        foreach (var row in rows)
        {
            var label = row.Mark.Length > 0 ? row.Mark : "this row";
            if (row.GridX.Length > 0 && row.GridY.Length > 0)
            {
                var (point, note) = intersection(row.GridX, row.GridY);
                if (point is null)
                {
                    issues.Add(ScheduleIssue.Error($"'{label}': {note}", sheet, row.Row, "GridX"));
                    continue;
                }

                row.PointMm = new Point2(point.Value.X + (row.OffsetXMm ?? 0.0), point.Value.Y + (row.OffsetYMm ?? 0.0));
                continue;
            }

            if (row.OffsetXMm is null || row.OffsetYMm is null)
            {
                issues.Add(ScheduleIssue.Error($"'{label}' names no grid and gives no coordinates, so there is nowhere to put it.", sheet, row.Row, "GridX"));
                continue;
            }

            row.PointMm = new Point2(row.OffsetXMm.Value, row.OffsetYMm.Value);
            issues.Add(ScheduleIssue.Info($"'{label}' names no grid, so its offsets are being read as absolute coordinates.", sheet, row.Row, "OffsetX"));
        }

        return issues;
    }

    /// <summary>
    /// Fills in <see cref="PlacementRow.StartMm"/> and <see cref="PlacementRow.EndMm"/> (and the
    /// midpoint) on rows spanning two intersections. A grid the model lacks leaves the row
    /// unplaceable and says so.
    /// </summary>
    public static IReadOnlyList<ScheduleIssue> LocateSpan(
        IEnumerable<PlacementRow> rows, Func<string, string, (Point2? Point, string Note)> intersection, string sheet = SheetBeams)
    {
        ArgumentNullException.ThrowIfNull(rows);
        ArgumentNullException.ThrowIfNull(intersection);
        var issues = new List<ScheduleIssue>();
        foreach (var row in rows)
        {
            var label = row.Mark.Length > 0 ? row.Mark : "this row";
            var ends = new List<Point2>();
            foreach (var (nameX, nameY, which) in new[] { (row.FromGridX, row.FromGridY, "From"), (row.ToGridX, row.ToGridY, "To") })
            {
                if (nameX.Length == 0 || nameY.Length == 0)
                {
                    issues.Add(ScheduleIssue.Error($"'{label}' has no {which} grid reference.", sheet, row.Row, which + "GridX"));
                    ends.Clear();
                    break;
                }

                var (point, note) = intersection(nameX, nameY);
                if (point is null)
                {
                    issues.Add(ScheduleIssue.Error($"'{label}': {note}", sheet, row.Row, which + "GridX"));
                    ends.Clear();
                    break;
                }

                ends.Add(point.Value);
            }

            if (ends.Count == 2)
            {
                row.StartMm = ends[0];
                row.EndMm = ends[1];
                row.PointMm = new Point2((ends[0].X + ends[1].X) / 2.0, (ends[0].Y + ends[1].Y) / 2.0);
            }
        }

        return issues;
    }

    /// <summary>
    /// Plans columns (<paramref name="span"/> true: matched on base level) or footings
    /// (<paramref name="span"/> false: matched on level) against what the model has.
    /// </summary>
    public static (IReadOnlyList<PlacementPlan> Plans, IReadOnlyList<ScheduleIssue> Issues) Plan(
        IEnumerable<PlacementRow> rows,
        IReadOnlyList<ExistingPlacement>? existing,
        string sheet = SheetColumns,
        double toleranceMm = PositionToleranceMm,
        bool span = true)
    {
        ArgumentNullException.ThrowIfNull(rows);
        existing ??= [];
        var issues = new List<ScheduleIssue>();
        var plans = new List<PlacementPlan>();
        var seen = new Dictionary<string, int?>(StringComparer.Ordinal);
        var claimed = new HashSet<long>();
        foreach (var row in rows)
        {
            if (row.Mark.Length == 0)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "no mark"));
                continue;
            }

            if (row.PointMm is null)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "nowhere to put it"));
                continue;
            }

            if (row.TypeMark.Length == 0)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "no type"));
                issues.Add(ScheduleIssue.Error($"'{row.Mark}' names no type, so there is nothing to place.", sheet, row.Row, "TypeMark"));
                continue;
            }

            var wantedLevel = span ? row.BaseLevel : row.Level;
            if (wantedLevel.Length == 0)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "no level"));
                issues.Add(ScheduleIssue.Error($"'{row.Mark}' names no level.", sheet, row.Row, span ? "BaseLevel" : "Level"));
                continue;
            }

            if (seen.TryGetValue(row.Key, out var first))
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, $"row {first} already puts something here"));
                issues.Add(ScheduleIssue.Error($"Two rows place an element at the same spot: '{row.Mark}' and the one on row {first}. One of them is a typo.", sheet, row.Row, "GridX"));
                continue;
            }

            seen[row.Key] = row.Row;
            plans.Add(Decide(row, existing, wantedLevel, toleranceMm, claimed));
        }

        issues.AddRange(Unclaimed(existing, claimed, sheet));
        return (plans, issues);
    }

    /// <summary>
    /// Plans anything identified by its two ends (beams, panels), matched on the midpoint and
    /// the level rather than the mark.
    /// </summary>
    public static (IReadOnlyList<PlacementPlan> Plans, IReadOnlyList<ScheduleIssue> Issues) PlanSpans(
        IEnumerable<PlacementRow> rows, IReadOnlyList<ExistingPlacement>? existing, string sheet = SheetBeams, double toleranceMm = PositionToleranceMm)
    {
        ArgumentNullException.ThrowIfNull(rows);
        existing ??= [];
        var issues = new List<ScheduleIssue>();
        var plans = new List<PlacementPlan>();
        var seen = new Dictionary<string, int?>(StringComparer.Ordinal);
        var claimed = new HashSet<long>();
        foreach (var row in rows)
        {
            if (row.Mark.Length == 0)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "no mark"));
                continue;
            }

            if (row.PointMm is null)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "nowhere to put it"));
                continue;
            }

            if (row.TypeMark.Length == 0)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "no type"));
                issues.Add(ScheduleIssue.Error($"'{row.Mark}' names no type.", sheet, row.Row, "TypeMark"));
                continue;
            }

            if (row.Level.Length == 0)
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, "no level"));
                issues.Add(ScheduleIssue.Error($"'{row.Mark}' names no level.", sheet, row.Row, "Level"));
                continue;
            }

            if (seen.TryGetValue(row.SpanKey, out var first))
            {
                plans.Add(new PlacementPlan(row, PlanAction.Invalid, $"row {first} already spans this"));
                issues.Add(ScheduleIssue.Error($"Two rows span the same bay on the same level: '{row.Mark}' and the one on row {first}.", sheet, row.Row, "FromGridX"));
                continue;
            }

            seen[row.SpanKey] = row.Row;
            plans.Add(Decide(row, existing, row.Level, toleranceMm, claimed));
        }

        issues.AddRange(Unclaimed(existing, claimed, sheet));
        return (plans, issues);
    }

    /// <summary>
    /// The four corners of a panel, each edge pulled in by its own inset (left, right, bottom,
    /// top), or null when nothing is left.
    /// </summary>
    public static IReadOnlyList<Point2>? Rectangle(Point2 startMm, Point2 endMm, double left = 0, double right = 0, double bottom = 0, double top = 0)
    {
        var lowX = Math.Min(startMm.X, endMm.X) + left;
        var highX = Math.Max(startMm.X, endMm.X) - right;
        var lowY = Math.Min(startMm.Y, endMm.Y) + bottom;
        var highY = Math.Max(startMm.Y, endMm.Y) - top;
        if (highX <= lowX || highY <= lowY)
        {
            return null;
        }

        return [new Point2(lowX, lowY), new Point2(highX, lowY), new Point2(highX, highY), new Point2(lowX, highY)];
    }

    /// <summary>True when two millimetre points are the same point.</summary>
    public static bool Near(Point2? first, Point2? second, double toleranceMm = PositionToleranceMm) =>
        first is not null && second is not null
        && Math.Abs(first.Value.X - second.Value.X) <= toleranceMm
        && Math.Abs(first.Value.Y - second.Value.Y) <= toleranceMm;

    /// <summary>
    /// Whether a type name in the model is the one the sheet asked for: folded and contained,
    /// not equal, because Revit holds <c>Family : C-300x600</c> where the sheet says C-300x600.
    /// </summary>
    public static bool SameType(string modelName, string sheetName)
    {
        var model = ScheduleText.Fold(modelName);
        var wanted = ScheduleText.Fold(sheetName);
        return model.Contains(wanted, StringComparison.Ordinal) || wanted.Contains(model, StringComparison.Ordinal);
    }

    /// <summary>Counts of each action.</summary>
    public static PlanCounts Summarise(IEnumerable<PlacementPlan> plans) =>
        PlanCounts.Of((plans ?? throw new ArgumentNullException(nameof(plans))).Select(p => p.Action));

    private static PlacementPlan Decide(PlacementRow row, IReadOnlyList<ExistingPlacement> existing, string wantedLevel, double toleranceMm, HashSet<long> claimed)
    {
        var match = existing.FirstOrDefault(e =>
            !claimed.Contains(e.Key)
            && Near(e.Point, row.PointMm, toleranceMm)
            && (wantedLevel.Length == 0 || string.IsNullOrEmpty(e.Level) || ScheduleText.Fold(e.Level) == ScheduleText.Fold(wantedLevel)));
        if (match is null)
        {
            return new PlacementPlan(row, PlanAction.Create);
        }

        claimed.Add(match.Key);
        if (!string.IsNullOrEmpty(match.TypeName) && row.TypeMark.Length > 0 && !SameType(match.TypeName, row.TypeMark))
        {
            return new PlacementPlan(row, PlanAction.Modify, $"is {match.TypeName} in the model, {row.TypeMark} in the sheet", match.Key);
        }

        return new PlacementPlan(row, PlanAction.Matches, string.Empty, match.Key);
    }

    private static List<ScheduleIssue> Unclaimed(IReadOnlyList<ExistingPlacement> existing, HashSet<long> claimed, string sheet) =>
        existing.Where(e => !claimed.Contains(e.Key)).Select(e => ScheduleIssue.Info(
            $"the model has something at {Where(e.Point)} on {e.Level} that the sheet does not mention. Nothing is ever deleted, so it has been left alone.",
            sheet)).ToList();

    private static string Where(Point2? point) =>
        point is null ? "an unknown position" : $"{ScheduleText.F0(point.Value.X)}, {ScheduleText.F0(point.Value.Y)}";

    private static (IReadOnlyList<IReadOnlyList<PlacementRow>> Groups, IReadOnlyList<ScheduleIssue> Issues) ParseGroups(
        IReadOnlyList<IReadOnlyList<string>>? grid, (string Field, string[] Names)[] fields, string sheet, SheetUnit units)
    {
        var issues = new List<ScheduleIssue>();
        var rows = grid ?? [];
        var (headerAt, _) = Datum.FindHeader(rows, fields, "mark", "from_grid_x");
        if (headerAt is null)
        {
            issues.Add(ScheduleIssue.Error("No header row with a Mark and a FromGridX column.", sheet));
            return ([], issues);
        }

        var groups = new List<List<PlacementRow>> { new() };
        for (var offset = 0; offset < rows.Count - headerAt.Value - 1; offset++)
        {
            var raw = rows[headerAt.Value + 1 + offset];
            if (!raw.Any(v => SheetValues.Text(v).Length > 0))
            {
                if (groups[^1].Count > 0)
                {
                    groups.Add([]);
                }

                continue;
            }

            var (parsed, rowIssues) = Parse([rows[headerAt.Value], raw], fields, ["mark", "from_grid_x"], sheet, units);
            issues.AddRange(rowIssues);
            foreach (var item in parsed)
            {
                item.Row = headerAt.Value + offset + 2;
                groups[^1].Add(item);
            }
        }

        var kept = groups.Where(g => g.Count > 0).Select(g => (IReadOnlyList<PlacementRow>)g).ToList();
        if (kept.Count == 0)
        {
            issues.Add(ScheduleIssue.Warning("The sheet places nothing.", sheet));
        }

        return (kept, issues);
    }

    private static (Dictionary<string, Dictionary<string, double?>> Types, List<ScheduleIssue> Issues) ParseTypeSheet(
        IReadOnlyList<IReadOnlyList<string>>? grid, (string Field, string[] Names)[] fields, string[] sizesWanted, string sheet, SheetUnit units)
    {
        var issues = new List<ScheduleIssue>();
        var rows = grid ?? [];
        var (headerAt, columns) = Datum.FindHeader(rows, fields, "type_mark");
        if (headerAt is null)
        {
            issues.Add(ScheduleIssue.Warning("No header row with a TypeMark column.", sheet));
            return ([], issues);
        }

        var unitFor = Datum.ColumnUnits(rows[headerAt.Value], columns, units);
        var types = new Dictionary<string, Dictionary<string, double?>>(StringComparer.Ordinal);
        foreach (var raw in rows.Skip(headerAt.Value + 1))
        {
            var values = Datum.Values(raw, columns);
            var mark = SheetValues.Text(values.GetValueOrDefault("type_mark"));
            if (mark.Length == 0)
            {
                continue;
            }

            var sizes = new Dictionary<string, double?>(StringComparer.Ordinal);
            foreach (var field in sizesWanted)
            {
                sizes[field] = SheetValues.ToMm(SheetValues.Number(values.GetValueOrDefault(field)), unitFor.GetValueOrDefault(field, units));
            }

            types[ScheduleText.Fold(mark)] = sizes;
        }

        return (types, issues);
    }

    private static void SetNumber(PlacementRow row, string field, double? value)
    {
        switch (field)
        {
            case "offset_x_mm": row.OffsetXMm = value; break;
            case "offset_y_mm": row.OffsetYMm = value; break;
            case "base_offset_mm": row.BaseOffsetMm = value; break;
            case "top_offset_mm": row.TopOffsetMm = value; break;
            case "offset_mm": row.OffsetMm = value; break;
            case "rotation_deg": row.RotationDegrees = value; break;
            default: break;
        }
    }

    private static void SetText(PlacementRow row, string field, string value)
    {
        switch (field)
        {
            case "mark": row.Mark = value; break;
            case "type_mark": row.TypeMark = value; break;
            case "grid_x": row.GridX = value; break;
            case "grid_y": row.GridY = value; break;
            case "storey": row.Storey = value; break;
            case "base_level": row.BaseLevel = value; break;
            case "top_level": row.TopLevel = value; break;
            case "level": row.Level = value; break;
            case "rebar": row.Rebar = value; break;
            case "outline": row.Outline = value; break;
            case "comments": row.Comments = value; break;
            case "from_grid_x": row.FromGridX = value; break;
            case "from_grid_y": row.FromGridY = value; break;
            case "to_grid_x": row.ToGridX = value; break;
            case "to_grid_y": row.ToGridY = value; break;
            case "span": row.Span = value; break;
            case "edge_rule": row.EdgeRule = value; break;
            default: break;
        }
    }
}
