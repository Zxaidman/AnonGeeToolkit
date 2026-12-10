using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>
/// Decides whether a parsed workbook describes reinforcement that can be built, before any
/// transaction is opened. Ported from <c>rc_automation/validation.py</c>.
/// </summary>
/// <remarks>
/// Error blocks Create; Warning lets it proceed; Info is counts and decisions taken on the
/// user's behalf. The bounds are sanity limits that catch a metre typed for a millimetre,
/// not code compliance: nothing here checks that reinforcement is adequate for its loads.
/// </remarks>
public static class ScheduleValidator
{
    /// <summary>Sanity bound.</summary>
    public const double MinPlanDimensionMm = 300.0;

    /// <summary>Sanity bound.</summary>
    public const double MaxPlanDimensionMm = 20000.0;

    /// <summary>Sanity bound.</summary>
    public const double MinThicknessMm = 100.0;

    /// <summary>Sanity bound.</summary>
    public const double MaxThicknessMm = 5000.0;

    /// <summary>Sanity bound.</summary>
    public const double MinColumnSideMm = 150.0;

    /// <summary>Sanity bound.</summary>
    public const double MaxColumnSideMm = 5000.0;

    /// <summary>Sanity bound.</summary>
    public const double MinCoverMm = 15.0;

    /// <summary>Sanity bound.</summary>
    public const double MaxCoverMm = 150.0;

    /// <summary>Sanity bound.</summary>
    public const double MinSpacingMm = 50.0;

    /// <summary>Sanity bound.</summary>
    public const double MaxSpacingMm = 500.0;

    /// <summary>Below this clear gap, concreting around the bars is a site problem. Flagged, not blocked.</summary>
    public const double MinClearGapMm = 25.0;

    /// <summary>Fewer main bars than this is unusual enough to mention.</summary>
    public const int MinMainBars = 4;

    /// <summary>
    /// Every finding about <paramref name="data"/>, errors first. Placement is only checked
    /// when something is going to be created from it.
    /// </summary>
    public static IReadOnlyList<ScheduleIssue> Validate(WorkbookData? data, RcMode mode = RcMode.CreateAll)
    {
        var issues = new List<ScheduleIssue>();
        if (data is null || data.IsEmpty())
        {
            issues.Add(ScheduleIssue.Error("The workbook has no footing or column data to act on."));
            return ScheduleIssues.Sort(issues);
        }

        ValidateFootingTypes(data, issues);
        ValidateColumnTypes(data, issues);
        ValidateFootingRebar(data, issues);
        ValidateColumnRebar(data, issues);
        ValidateCrossReferences(data, issues);
        if (mode == RcMode.CreateAll)
        {
            ValidatePlacement(data, issues);
        }

        ReportCounts(data, issues, mode);
        return ScheduleIssues.Sort(issues);
    }

    /// <summary>The signed shoelace area, in square millimetres.</summary>
    public static double PolygonArea(IReadOnlyList<Point2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        var total = 0.0;
        for (var index = 0; index < points.Count; index++)
        {
            var a = points[index];
            var b = points[(index + 1) % points.Count];
            total += (a.X * b.Y) - (b.X * a.Y);
        }

        return total / 2.0;
    }

    private static bool Positive(double? value, string name, ISourcedRow row, List<ScheduleIssue> issues, string? column = null)
    {
        if (value is null)
        {
            issues.Add(ScheduleIssue.Error($"{name} is required.", row.Sheet, row.SourceRow, column ?? name));
            return false;
        }

        if (value <= 0)
        {
            issues.Add(ScheduleIssue.Error($"{name} must be greater than zero, found {ScheduleText.G(value.Value)}.", row.Sheet, row.SourceRow, column ?? name));
            return false;
        }

        return true;
    }

    private static void InRange(double? value, double low, double high, string name, ISourcedRow row, List<ScheduleIssue> issues, string? column = null)
    {
        if (value is null)
        {
            return;
        }

        if (value < low || value > high)
        {
            issues.Add(ScheduleIssue.Warning(
                $"{name} of {ScheduleText.G(value.Value)} mm is outside the usual {ScheduleText.G(low)}–{ScheduleText.G(high)} mm range. Check the units.",
                row.Sheet, row.SourceRow, column ?? name));
        }
    }

    private static void DuplicateMarks<T>(IEnumerable<T> rows, List<ScheduleIssue> issues, string label)
        where T : ISourcedRow
    {
        foreach (var group in rows.GroupBy(r => r.TypeMark, StringComparer.Ordinal))
        {
            var list = group.ToList();
            foreach (var duplicate in list.Skip(1))
            {
                issues.Add(ScheduleIssue.Error(
                    $"{label} '{group.Key}' is already defined on row {list[0].SourceRow}. Each type may only be described once.",
                    duplicate.Sheet, duplicate.SourceRow, "TypeMark"));
            }
        }
    }

    private static void ValidateFootingTypes(WorkbookData data, List<ScheduleIssue> issues)
    {
        DuplicateMarks(data.FootingTypes, issues, "Footing type");
        foreach (var footing in data.FootingTypes)
        {
            Positive(footing.LengthMm, "Length", footing, issues);
            Positive(footing.WidthMm, "Width", footing, issues);
            Positive(footing.ThicknessMm, "Thickness", footing, issues);
            InRange(footing.LengthMm, MinPlanDimensionMm, MaxPlanDimensionMm, "Length", footing, issues);
            InRange(footing.WidthMm, MinPlanDimensionMm, MaxPlanDimensionMm, "Width", footing, issues);
            InRange(footing.ThicknessMm, MinThicknessMm, MaxThicknessMm, "Thickness", footing, issues);
            foreach (var (value, name) in new[] { (footing.CoverTopMm, "CoverTop"), (footing.CoverBottomMm, "CoverBottom"), (footing.CoverSideMm, "CoverSide") })
            {
                if (Positive(value, name, footing, issues))
                {
                    InRange(value, MinCoverMm, MaxCoverMm, name, footing, issues);
                }
            }

            // Cover has to leave something to reinforce: both are errors, because neither
            // produces a footing, only a Revit failure mid-batch.
            if (footing.CoverTopMm is { } top && footing.CoverBottomMm is { } bottom && footing.ThicknessMm is { } thickness && top + bottom >= thickness)
            {
                issues.Add(ScheduleIssue.Error(
                    $"Top and bottom cover total {ScheduleText.G(top + bottom)} mm, which is not less than the {ScheduleText.G(thickness)} mm thickness — there is no room for bars.",
                    footing.Sheet, footing.SourceRow, "Thickness"));
            }

            var plan = new[] { footing.LengthMm, footing.WidthMm }.Where(v => v is not null and not 0).Select(v => v!.Value).ToList();
            if (footing.CoverSideMm is { } side && plan.Count > 0 && 2 * side >= plan.Min())
            {
                issues.Add(ScheduleIssue.Error(
                    $"Side cover of {ScheduleText.G(side)} mm on both faces exceeds the {ScheduleText.G(plan.Min())} mm plan dimension.",
                    footing.Sheet, footing.SourceRow, "CoverSide"));
            }
        }
    }

    private static void ValidateColumnTypes(WorkbookData data, List<ScheduleIssue> issues)
    {
        DuplicateMarks(data.ColumnTypes, issues, "Column type");
        foreach (var column in data.ColumnTypes)
        {
            Positive(column.WidthMm, "Width", column, issues);
            Positive(column.DepthMm, "Depth", column, issues);
            InRange(column.WidthMm, MinColumnSideMm, MaxColumnSideMm, "Width", column, issues);
            InRange(column.DepthMm, MinColumnSideMm, MaxColumnSideMm, "Depth", column, issues);
            if (Positive(column.CoverMm, "Cover", column, issues))
            {
                InRange(column.CoverMm, MinCoverMm, MaxCoverMm, "Cover", column, issues);
            }

            var smallest = column.SmallestDimensionMm();
            if (column.CoverMm is { } cover && smallest is { } s && s != 0 && 2 * cover >= s)
            {
                issues.Add(ScheduleIssue.Error($"Cover of {ScheduleText.G(cover)} mm on both faces exceeds the {ScheduleText.G(s)} mm section.", column.Sheet, column.SourceRow, "Cover"));
            }
        }
    }

    private static bool ValidateDiameter(RebarRow row, List<ScheduleIssue> issues)
    {
        if (row.DiameterMm is null)
        {
            issues.Add(ScheduleIssue.Error("Diameter is required.", row.Sheet, row.SourceRow, "Diameter"));
            return false;
        }

        if (!RcStandards.IsStandardDiameter(row.DiameterMm))
        {
            issues.Add(ScheduleIssue.Error(
                $"{ScheduleText.G(row.DiameterMm.Value)} mm is not a {RcStandards.StandardName} bar size. Use one of: {string.Join(", ", RcStandards.BarDiametersMm)}.",
                row.Sheet, row.SourceRow, "Diameter"));
            return false;
        }

        return true;
    }

    private static void ValidateShape(RebarRow row, List<ScheduleIssue> issues, bool allowLinks, string what)
    {
        var code = row.ShapeCode;
        if (code is null)
        {
            issues.Add(ScheduleIssue.Error("ShapeCode is required.", row.Sheet, row.SourceRow, "ShapeCode"));
            return;
        }

        if (!RcStandards.KnownShapeCodes.Contains(code))
        {
            issues.Add(ScheduleIssue.Error($"Shape code {code} is not in {RcStandards.StandardName}.", row.Sheet, row.SourceRow, "ShapeCode"));
            return;
        }

        var isLink = RcStandards.LinkShapeCodes.Contains(code);
        if (allowLinks && !isLink)
        {
            issues.Add(ScheduleIssue.Error(
                $"A tie must be a closed link — shape {code} is {RcStandards.DescribeShape(code)}. Use shape {string.Join("/", RcStandards.LinkShapeCodes)}.",
                row.Sheet, row.SourceRow, "ShapeCode"));
            return;
        }

        if (!allowLinks && isLink)
        {
            issues.Add(ScheduleIssue.Error($"Shape {code} is a closed link and cannot be used as {what}.", row.Sheet, row.SourceRow, "ShapeCode"));
            return;
        }

        if (!RcStandards.SupportedShapeCodes.Contains(code))
        {
            issues.Add(ScheduleIssue.Warning(
                $"Shape {code} ({RcStandards.DescribeShape(code)}) is scheduled but this release cannot build its geometry — the row will be reported and skipped.",
                row.Sheet, row.SourceRow, "ShapeCode"));
        }
    }

    private static void ValidateQuantity(RebarRow row, List<ScheduleIssue> issues, bool requireCount = false, bool requireSpacing = false)
    {
        if (row.Count is <= 0)
        {
            issues.Add(ScheduleIssue.Error($"Count must be greater than zero, found {row.Count}.", row.Sheet, row.SourceRow, "Count"));
        }

        if (row.SpacingMm is <= 0)
        {
            issues.Add(ScheduleIssue.Error($"Spacing must be greater than zero, found {ScheduleText.G(row.SpacingMm.Value)}.", row.Sheet, row.SourceRow, "Spacing"));
        }

        if (requireCount && row.Count is null or 0)
        {
            issues.Add(ScheduleIssue.Error("Count is required — the number of bars cannot be derived.", row.Sheet, row.SourceRow, "Count"));
        }

        if (requireSpacing && row.SpacingMm is null or 0)
        {
            issues.Add(ScheduleIssue.Error("Spacing is required.", row.Sheet, row.SourceRow, "Spacing"));
        }

        if (!(requireCount || requireSpacing) && row.LayoutRule() is null)
        {
            issues.Add(ScheduleIssue.Error("Give a Count, a Spacing, or both — with neither there is nothing to lay out.", row.Sheet, row.SourceRow, "Spacing"));
        }

        if (row.SpacingMm is { } spacing and not 0 && row.DiameterMm is { } diameter and not 0)
        {
            if (spacing <= diameter)
            {
                issues.Add(ScheduleIssue.Error(
                    $"Spacing of {ScheduleText.G(spacing)} mm is not more than the {ScheduleText.G(diameter)} mm bar — the bars would overlap.",
                    row.Sheet, row.SourceRow, "Spacing"));
            }
            else if (spacing - diameter < MinClearGapMm)
            {
                issues.Add(ScheduleIssue.Warning(
                    $"Spacing of {ScheduleText.G(spacing)} mm leaves only {ScheduleText.G(spacing - diameter)} mm clear between {ScheduleText.G(diameter)} mm bars.",
                    row.Sheet, row.SourceRow, "Spacing"));
            }
        }

        if (row.SpacingMm is { } s and not 0)
        {
            InRange(s, MinSpacingMm, MaxSpacingMm, "Spacing", row, issues);
        }
    }

    private static void ValidateFootingRebar(WorkbookData data, List<ScheduleIssue> issues)
    {
        var seen = new Dictionary<(string, string, string), int?>();
        foreach (var row in data.FootingRebar)
        {
            if (!RcWorkbook.Layers.Contains(row.Layer))
            {
                issues.Add(ScheduleIssue.Error($"Layer '{row.Layer}' is not one of {string.Join(", ", RcWorkbook.Layers)}.", row.Sheet, row.SourceRow, "Layer"));
            }

            if (!RcWorkbook.Directions.Contains(row.Direction))
            {
                issues.Add(ScheduleIssue.Error($"Direction '{row.Direction}' is not one of {string.Join(", ", RcWorkbook.Directions)}.", row.Sheet, row.SourceRow, "Direction"));
            }

            ValidateDiameter(row, issues);
            ValidateShape(row, issues, allowLinks: false, "a footing layer");
            ValidateQuantity(row, issues);

            // One layer running one way is one row; a second row is two rows disagreeing.
            var key = (row.TypeMark, row.Layer, row.Direction);
            if (seen.TryGetValue(key, out var first))
            {
                issues.Add(ScheduleIssue.Error($"Layer {row.Layer} in direction {row.Direction} is already described for {row.TypeMark} on row {first}.", row.Sheet, row.SourceRow, "Layer"));
            }
            else
            {
                seen[key] = row.SourceRow;
            }
        }
    }

    private static void ValidateColumnRebar(WorkbookData data, List<ScheduleIssue> issues)
    {
        var tieRows = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (var row in data.ColumnRebar)
        {
            if (!RcWorkbook.BarRoles.Contains(row.BarRole))
            {
                issues.Add(ScheduleIssue.Error($"BarRole '{row.BarRole}' is not one of {string.Join(", ", RcWorkbook.BarRoles)}.", row.Sheet, row.SourceRow, "BarRole"));
                continue;
            }

            ValidateDiameter(row, issues);
            if (row.IsTie)
            {
                ValidateShape(row, issues, allowLinks: true, "a tie");
                ValidateQuantity(row, issues, requireSpacing: true);
                if (tieRows.TryGetValue(row.TypeMark, out var first))
                {
                    issues.Add(ScheduleIssue.Error($"Ties for {row.TypeMark} are already described on row {first}.", row.Sheet, row.SourceRow, "BarRole"));
                }
                else
                {
                    tieRows[row.TypeMark] = row.SourceRow;
                }

                ValidateConfinement(row, issues);
            }
            else
            {
                ValidateShape(row, issues, allowLinks: false, "a column main bar");
                ValidateQuantity(row, issues, requireCount: true);
                if (row.Count is > 0 and < MinMainBars)
                {
                    issues.Add(ScheduleIssue.Warning($"{row.Count} main bars is unusual — a rectangular column normally has at least one in each corner.", row.Sheet, row.SourceRow, "Count"));
                }
            }
        }
    }

    private static void ValidateConfinement(ColumnRebarRow row, List<ScheduleIssue> issues)
    {
        var end = row.SpacingEndMm;
        var length = row.ConfinementLengthMm;
        var hasEnd = end is not null and not 0;
        var hasLength = length is not null and not 0;
        if (hasEnd && !hasLength)
        {
            issues.Add(ScheduleIssue.Error("SpacingEnd is given without a ConfinementLength, so there is no zone for it to apply to.", row.Sheet, row.SourceRow, "ConfinementLength"));
        }

        if (hasLength && !hasEnd)
        {
            issues.Add(ScheduleIssue.Error("ConfinementLength is given without a SpacingEnd, so the zone has no closer spacing to apply.", row.Sheet, row.SourceRow, "SpacingEnd"));
        }

        if (hasEnd && hasLength && row.SpacingMm is { } spacing and not 0 && end > spacing)
        {
            issues.Add(ScheduleIssue.Warning(
                $"End spacing of {ScheduleText.G(end!.Value)} mm is wider than the {ScheduleText.G(spacing)} mm mid-height spacing — confinement zones are normally tighter, not looser.",
                row.Sheet, row.SourceRow, "SpacingEnd"));
        }

        if (end is <= 0)
        {
            issues.Add(ScheduleIssue.Error($"SpacingEnd must be greater than zero, found {ScheduleText.G(end.Value)}.", row.Sheet, row.SourceRow, "SpacingEnd"));
        }
    }

    private static void ValidateCrossReferences(WorkbookData data, List<ScheduleIssue> issues)
    {
        foreach (var row in data.FootingRebar.Where(r => r.TypeMark.Length > 0 && !data.FootingTypeByMark.ContainsKey(r.TypeMark)))
        {
            issues.Add(ScheduleIssue.Error($"No footing type '{row.TypeMark}' in {RcWorkbook.SheetFootingTypes}.", row.Sheet, row.SourceRow, "TypeMark"));
        }

        foreach (var row in data.ColumnRebar.Where(r => r.TypeMark.Length > 0 && !data.ColumnTypeByMark.ContainsKey(r.TypeMark)))
        {
            issues.Add(ScheduleIssue.Error($"No column type '{row.TypeMark}' in {RcWorkbook.SheetColumnTypes}.", row.Sheet, row.SourceRow, "TypeMark"));
        }

        foreach (var footing in data.FootingTypes.Where(f => data.FootingTypeByMark.GetValueOrDefault(f.TypeMark) == f))
        {
            var rows = data.FootingRebarFor(footing.TypeMark);
            if (rows.Count == 0)
            {
                issues.Add(ScheduleIssue.Warning($"Footing type '{footing.TypeMark}' has no reinforcement scheduled.", footing.Sheet, footing.SourceRow));
                continue;
            }

            if (!rows.Any(r => r.IsBottom))
            {
                issues.Add(ScheduleIssue.Warning($"Footing type '{footing.TypeMark}' has no bottom reinforcement — a pad footing spans the other way.", footing.Sheet, footing.SourceRow));
            }
        }

        foreach (var column in data.ColumnTypes.Where(c => data.ColumnTypeByMark.GetValueOrDefault(c.TypeMark) == c))
        {
            var rows = data.ColumnRebarFor(column.TypeMark);
            if (rows.Count == 0)
            {
                issues.Add(ScheduleIssue.Warning($"Column type '{column.TypeMark}' has no reinforcement scheduled.", column.Sheet, column.SourceRow));
                continue;
            }

            var mains = rows.Where(r => r.IsMain).ToList();
            var ties = rows.Where(r => r.IsTie).ToList();
            if (mains.Count == 0)
            {
                issues.Add(ScheduleIssue.Warning($"Column type '{column.TypeMark}' has ties but no main bars.", column.Sheet, column.SourceRow));
            }

            if (ties.Count == 0)
            {
                issues.Add(ScheduleIssue.Warning($"Column type '{column.TypeMark}' has main bars but no ties.", column.Sheet, column.SourceRow));
            }

            CheckCageFits(column, mains, ties, issues);
        }
    }

    // Across the narrow face a section spends cover, a tie and a main bar twice each. If that
    // already exceeds the section, no arrangement works whatever the count.
    private static void CheckCageFits(ColumnType column, List<ColumnRebarRow> mains, List<ColumnRebarRow> ties, List<ScheduleIssue> issues)
    {
        var smallest = column.SmallestDimensionMm();
        if (smallest is null or 0 || column.CoverMm is null)
        {
            return;
        }

        var mainDia = mains.Select(r => r.DiameterMm ?? 0).DefaultIfEmpty(0).Max();
        var tieDia = ties.Select(r => r.DiameterMm ?? 0).DefaultIfEmpty(0).Max();
        if (mainDia == 0)
        {
            return;
        }

        var needed = 2 * (column.CoverMm.Value + tieDia + mainDia);
        if (needed >= smallest)
        {
            issues.Add(ScheduleIssue.Error(
                $"The cage does not fit '{column.TypeMark}': {ScheduleText.G(needed)} mm of cover, ties and main bars across a {ScheduleText.G(smallest.Value)} mm section.",
                column.Sheet, column.SourceRow));
        }
    }

    private static void ValidatePlacement(WorkbookData data, List<ScheduleIssue> issues)
    {
        DuplicateInstanceMarks(data.FootingPlacements, issues, "Footing");
        DuplicateInstanceMarks(data.ColumnPlacements, issues, "Column");
        foreach (var row in data.FootingPlacements)
        {
            ValidateLocated(row, issues);
            ValidateReferencedType(row, data.FootingTypeByMark.ContainsKey(row.TypeMark), "footing", issues);
            RequireLevel(row, row.Level, "Level", issues);
            ValidateRotation(row, issues);
            ValidatePadOutline(row, issues);
        }

        foreach (var row in data.ColumnPlacements)
        {
            ValidateLocated(row, issues);
            ValidateReferencedType(row, data.ColumnTypeByMark.ContainsKey(row.TypeMark), "column", issues);
            RequireLevel(row, row.BaseLevel, "BaseLevel", issues);
            RequireLevel(row, row.TopLevel, "TopLevel", issues);
            ValidateRotation(row, issues);
            if (row.BaseLevel.Length > 0 && row.TopLevel.Length > 0 && row.BaseLevel == row.TopLevel
                && row.BaseOffsetMm is null or 0 && row.TopOffsetMm is null or 0)
            {
                issues.Add(ScheduleIssue.Error($"Base and top are both '{row.BaseLevel}' with no offsets — the column would have no height.", row.Sheet, row.SourceRow, "TopLevel"));
            }
        }

        foreach (var footing in data.FootingTypeByMark.Values.OrderBy(f => f.SourceRow))
        {
            if (!data.FootingPlacements.Any(p => p.TypeMark == footing.TypeMark))
            {
                issues.Add(ScheduleIssue.Warning($"Footing type '{footing.TypeMark}' is never placed.", footing.Sheet, footing.SourceRow));
            }
        }

        foreach (var column in data.ColumnTypeByMark.Values.OrderBy(c => c.SourceRow))
        {
            if (!data.ColumnPlacements.Any(p => p.TypeMark == column.TypeMark))
            {
                issues.Add(ScheduleIssue.Warning($"Column type '{column.TypeMark}' is never placed.", column.Sheet, column.SourceRow));
            }
        }
    }

    private static void DuplicateInstanceMarks(IEnumerable<PlacedRow> rows, List<ScheduleIssue> issues, string label)
    {
        var seen = new Dictionary<string, int?>(StringComparer.Ordinal);
        foreach (var row in rows.Where(r => r.Mark.Length > 0))
        {
            if (seen.TryGetValue(row.Mark, out var first))
            {
                issues.Add(ScheduleIssue.Error($"{label} mark '{row.Mark}' is already placed on row {first}.", row.Sheet, row.SourceRow, "Mark"));
            }
            else
            {
                seen[row.Mark] = row.SourceRow;
            }
        }
    }

    private static void ValidateLocated(PlacedRow row, List<ScheduleIssue> issues)
    {
        if (row.IsLocatable)
        {
            if (row.HasGridReference && row.HasCoordinates)
            {
                issues.Add(ScheduleIssue.Warning("Both a grid reference and X/Y are given; the grid reference will be used.", row.Sheet, row.SourceRow, "GridX"));
            }

            return;
        }

        var halfGrid = (row.GridX.Length > 0) != (row.GridY.Length > 0);
        var halfXy = (row.XMm is null) != (row.YMm is null);
        if (halfGrid)
        {
            issues.Add(ScheduleIssue.Error("Only one grid reference is given — both GridX and GridY are needed to find an intersection.", row.Sheet, row.SourceRow, "GridX"));
        }
        else if (halfXy)
        {
            issues.Add(ScheduleIssue.Error("Only one coordinate is given — both X and Y are needed.", row.Sheet, row.SourceRow, "X"));
        }
        else
        {
            issues.Add(ScheduleIssue.Error("No position: give GridX and GridY, or X and Y in millimetres. A model with no grids in it yet needs the coordinates.", row.Sheet, row.SourceRow, "GridX"));
        }
    }

    private static void ValidateReferencedType(PlacedRow row, bool known, string label, List<ScheduleIssue> issues)
    {
        if (row.TypeMark.Length == 0)
        {
            issues.Add(ScheduleIssue.Error("TypeMark is required.", row.Sheet, row.SourceRow, "TypeMark"));
        }
        else if (!known)
        {
            issues.Add(ScheduleIssue.Error($"No {label} type '{row.TypeMark}' is described in the workbook.", row.Sheet, row.SourceRow, "TypeMark"));
        }
    }

    private static void RequireLevel(PlacedRow row, string value, string column, List<ScheduleIssue> issues)
    {
        if (value.Length == 0)
        {
            issues.Add(ScheduleIssue.Error($"{column} is required.", row.Sheet, row.SourceRow, column));
        }
    }

    private static void ValidateRotation(PlacedRow row, List<ScheduleIssue> issues)
    {
        if (row.RotationDegrees is { } rotation && (rotation <= -360 || rotation >= 360))
        {
            issues.Add(ScheduleIssue.Warning($"Rotation of {ScheduleText.G(rotation)} degrees is a whole turn or more.", row.Sheet, row.SourceRow, "Rotation"));
        }
    }

    private static void ValidatePadOutline(FootingPlacement row, List<ScheduleIssue> issues)
    {
        if (!row.HasOutline)
        {
            return;
        }

        var points = row.Outline!;
        if (points.Distinct().Count() != points.Count)
        {
            issues.Add(ScheduleIssue.Error("The outline repeats a point, which would place a zero-length edge.", row.Sheet, row.SourceRow, "Outline"));
            return;
        }

        if (Math.Abs(PolygonArea(points)) < 1.0)
        {
            issues.Add(ScheduleIssue.Error("The outline encloses no area — the points are in a straight line.", row.Sheet, row.SourceRow, "Outline"));
        }
    }

    private static void ReportCounts(WorkbookData data, List<ScheduleIssue> issues, RcMode mode)
    {
        var s = data.Summary();
        var message = $"Read {s.FootingTypes} footing types with {s.FootingRebar} bar rows, and {s.ColumnTypes} column types with {s.ColumnRebar} bar rows.";
        if (mode == RcMode.CreateAll)
        {
            message += $" Placing {s.FootingPlacement} footings and {s.ColumnPlacement} columns.";
        }

        issues.Add(ScheduleIssue.Info(message));
    }
}
