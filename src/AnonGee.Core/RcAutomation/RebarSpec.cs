using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;

namespace AnonGee.Core.RcAutomation;

/// <summary>What a bar is for.</summary>
public enum BarRole
{
    /// <summary>A footing layer bar.</summary>
    FootingLayer,

    /// <summary>A column main bar.</summary>
    ColumnMain,

    /// <summary>A column tie.</summary>
    ColumnTie,
}

/// <summary>One bar: its centreline in millimetres, local to its host (Z up from the bottom face).</summary>
/// <param name="Points">The centreline, every leg.</param>
/// <param name="DiameterMm">Bar diameter.</param>
/// <param name="BarType">The schedule's bar type name.</param>
/// <param name="ShapeCode">BS 8666 shape code.</param>
/// <param name="Role">What it is for.</param>
/// <param name="Label">A label for reports.</param>
public sealed record BarSpec(IReadOnlyList<Point3> Points, double? DiameterMm, string BarType, string? ShapeCode, BarRole Role, string Label)
{
    /// <summary>Centreline length, following every leg.</summary>
    public double LengthMm
    {
        get
        {
            var total = 0.0;
            for (var i = 0; i < Points.Count - 1; i++)
            {
                var a = Points[i];
                var b = Points[i + 1];
                total += Math.Sqrt(((a.X - b.X) * (a.X - b.X)) + ((a.Y - b.Y) * (a.Y - b.Y)) + ((a.Z - b.Z) * (a.Z - b.Z)));
            }

            return total;
        }
    }
}

/// <summary>One bar repeated: a single Revit element standing for a whole run.</summary>
/// <param name="Bar">The bar Revit repeats.</param>
/// <param name="Count">How many.</param>
/// <param name="SpacingMm">Spacing, if scheduled.</param>
/// <param name="LayoutRule">Which layout rule.</param>
/// <param name="ArrayVector">The direction the run is arrayed in.</param>
/// <param name="ArrayLengthMm">The distribution length.</param>
/// <param name="Varying">Whether Revit should length each bar from its constraints.</param>
public sealed record BarSetSpec(BarSpec Bar, int Count, double? SpacingMm, LayoutRule? LayoutRule, Point3? ArrayVector, double? ArrayLengthMm, bool Varying = false);

/// <summary>Every bar of one scheduled run (or one region of it), and whether it can ship as a set.</summary>
public sealed class LayerPlan
{
    /// <summary>Creates a plan.</summary>
    public LayerPlan(FootingRebarRow row, IEnumerable<BarSpec> bars, bool uniform, Point3? arrayVector = null, double? arrayLengthMm = null, IEnumerable<string>? notes = null, string region = "")
    {
        Row = row;
        Bars = [.. bars];
        Uniform = uniform;
        ArrayVector = arrayVector;
        ArrayLengthMm = arrayLengthMm;
        Notes = [.. notes ?? []];
        Region = region;
    }

    /// <summary>The schedule row.</summary>
    public FootingRebarRow Row { get; }

    /// <summary>Every bar.</summary>
    public IReadOnlyList<BarSpec> Bars { get; }

    /// <summary>True when every bar is the same length.</summary>
    public bool Uniform { get; }

    /// <summary>The array direction.</summary>
    public Point3? ArrayVector { get; }

    /// <summary>The distribution length.</summary>
    public double? ArrayLengthMm { get; }

    /// <summary>What a report should say about this run.</summary>
    public List<string> Notes { get; }

    /// <summary>Which stretch of the layer this set covers, when cut at vertices; empty otherwise.</summary>
    public string Region { get; }

    /// <summary>How many bars.</summary>
    public int Count => Bars.Count;

    /// <summary>How many Revit elements this becomes: one set, uniform or not.</summary>
    public int ElementCount => Bars.Count > 0 ? 1 : 0;

    /// <summary>True when this run needs Revit's varying-length behaviour.</summary>
    public bool Varying => Bars.Count > 0 && !Uniform;

    /// <summary>A set for the whole run: the first bar carries the shape and Revit repeats it.</summary>
    public BarSetSpec? AsSet() =>
        Bars.Count == 0 ? null : new BarSetSpec(Bars[0], Bars.Count, Row.SpacingMm, Row.LayoutRule(), ArrayVector, ArrayLengthMm, Varying);
}

/// <summary>
/// Turns a schedule row into bar geometry in millimetres, with no Revit in sight. Ported from
/// <c>rc_automation/rebar_spec.py</c>.
/// </summary>
/// <remarks>
/// A set only works when every bar in it is the same, so uniform runs collapse to a set and
/// varying runs are flagged. A bar count does not describe an arrangement, so
/// <see cref="ArrangeColumnBars"/> puts one in each corner and shares the rest by face length.
/// Coordinates are local to the element; placing and rotating happens once, later.
/// </remarks>
public static class RebarSpec
{
    /// <summary>Two lengths within this are the same length.</summary>
    public const double UniformToleranceMm = 1.0;

    /// <summary>Anything shorter is not a bar but a sliver from clipping a corner.</summary>
    public const double MinBarLengthMm = 100.0;

    /// <summary>A leg shorter than this is a nub, and the bar is built straight.</summary>
    public const double MinLegMm = 75.0;

    /// <summary>Straight bar.</summary>
    public const string ShapeStraight = "00";

    /// <summary>One end bent up.</summary>
    public const string ShapeOneBend = "11";

    /// <summary>U-bar.</summary>
    public const string ShapeUBar = "21";

    /// <summary>Codes whose footing geometry bends.</summary>
    public static readonly IReadOnlyList<string> BentShapeCodes = [ShapeOneBend, ShapeUBar];

    /// <summary>(minX, minY, maxX, maxY) of a polygon.</summary>
    public static (double MinX, double MinY, double MaxX, double MaxY) Bounds(IReadOnlyList<Point2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        return (points.Min(p => p.X), points.Min(p => p.Y), points.Max(p => p.X), points.Max(p => p.Y));
    }

    /// <summary>A rectangle centred on the origin, length along X and width along Y.</summary>
    public static IReadOnlyList<Point2> Rectangle(double lengthMm, double widthMm, Point2 origin = default)
    {
        var hl = lengthMm / 2.0;
        var hw = widthMm / 2.0;
        return [new(origin.X - hl, origin.Y - hw), new(origin.X + hl, origin.Y - hw), new(origin.X + hl, origin.Y + hw), new(origin.X - hl, origin.Y + hw)];
    }

    /// <summary>
    /// Where a line across the polygon at <paramref name="position"/> is inside it. A list,
    /// because a non-convex pad can put two separate runs on one scan line.
    /// </summary>
    public static IReadOnlyList<(double Start, double End)> ScanSegments(IReadOnlyList<Point2> points, double position, string axis = "X")
    {
        ArgumentNullException.ThrowIfNull(points);
        var alongX = axis == "X";
        var crossings = new List<double>();
        for (var index = 0; index < points.Count; index++)
        {
            var a = points[index];
            var b = points[(index + 1) % points.Count];
            var aAcross = alongX ? a.Y : a.X;
            var bAcross = alongX ? b.Y : b.X;
            if (aAcross == bAcross)
            {
                continue; // Parallel to the scan line.
            }

            // Half-open, so a vertex shared by two edges is counted once.
            if (!(Math.Min(aAcross, bAcross) <= position && position < Math.Max(aAcross, bAcross)))
            {
                continue;
            }

            var ratio = (position - aAcross) / (bAcross - aAcross);
            var aAlong = alongX ? a.X : a.Y;
            var bAlong = alongX ? b.X : b.Y;
            crossings.Add(aAlong + (ratio * (bAlong - aAlong)));
        }

        crossings.Sort();
        var segments = new List<(double, double)>();
        for (var i = 0; i < crossings.Count - 1; i += 2)
        {
            segments.Add((crossings[i], crossings[i + 1]));
        }

        return segments;
    }

    /// <summary>Pulls both ends of a span in, or null when less than a bar is left.</summary>
    public static (double Low, double High)? InsetSegment(double start, double end, double insetMm)
    {
        var low = Math.Min(start, end) + insetMm;
        var high = Math.Max(start, end) - insetMm;
        return high - low < MinBarLengthMm ? null : (low, high);
    }

    /// <summary>
    /// Where the bars of one run sit across low..high, the way Revit spaces them: count and
    /// spacing centred; count only spread evenly half a gap in; spacing only as many as fit.
    /// </summary>
    public static IReadOnlyList<double> BarPositions(double low, double high, int? count = null, double? spacingMm = null)
    {
        var span = high - low;
        if (span <= 0)
        {
            return [];
        }

        var hasCount = count is not null and not 0;
        var hasSpacing = spacingMm is not null and not 0;
        if (hasCount && hasSpacing)
        {
            var used = (count!.Value - 1) * spacingMm!.Value;
            var start = low + ((span - used) / 2.0);
            return Enumerable.Range(0, count.Value).Select(i => start + (i * spacingMm.Value)).ToList();
        }

        if (hasCount)
        {
            if (count == 1)
            {
                return [(low + high) / 2.0];
            }

            var gap = span / count!.Value;
            return Enumerable.Range(0, count.Value).Select(i => low + (gap / 2.0) + (i * gap)).ToList();
        }

        if (hasSpacing)
        {
            var fits = (int)Math.Floor(span / spacingMm!.Value) + 1;
            var used = (fits - 1) * spacingMm.Value;
            var start = low + ((span - used) / 2.0);
            return Enumerable.Range(0, fits).Select(i => start + (i * spacingMm.Value)).ToList();
        }

        return [];
    }

    /// <summary>
    /// The length and width the schedule expects the pad to measure: an outline wins over the
    /// type's Length and Width.
    /// </summary>
    public static (double? Length, double? Width) ScheduledExtentMm(FootingType footingType, FootingPlacement? placement = null)
    {
        ArgumentNullException.ThrowIfNull(footingType);
        if (placement?.Outline is { Count: > 0 } points)
        {
            return (points.Max(p => p.X) - points.Min(p => p.X), points.Max(p => p.Y) - points.Min(p => p.Y));
        }

        return (footingType.LengthMm, footingType.WidthMm);
    }

    /// <summary>The pad's plan shape: its scheduled outline, else its Length x Width.</summary>
    public static IReadOnlyList<Point2> OutlineFor(FootingType footingType, FootingPlacement? placement = null)
    {
        ArgumentNullException.ThrowIfNull(footingType);
        return placement?.Outline is { Count: > 0 } points ? [.. points] : Rectangle(footingType.LengthMm ?? 0.0, footingType.WidthMm ?? 0.0);
    }

    /// <summary>
    /// Centreline height of one layer above the pad's bottom face. Layers stack outward-in,
    /// and the other layer's diameter is looked up rather than assumed equal to this one's.
    /// </summary>
    public static double LayerElevation(FootingRebarRow row, IReadOnlyList<FootingRebarRow> rows, double thicknessMm, double coverTopMm, double coverBottomMm)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(rows);
        var index = row.LayerIndex() ?? 0;
        var own = row.DiameterMm ?? 0.0;
        var beneath = 0.0;
        if (index != 0)
        {
            var outer = row.IsBottom ? RcWorkbook.LayerB1 : RcWorkbook.LayerT1;
            beneath = rows.FirstOrDefault(o => o.Layer == outer && o.DiameterMm is not null and not 0)?.DiameterMm ?? 0.0;
            beneath = beneath != 0 ? beneath : own;
        }

        return row.IsBottom ? coverBottomMm + beneath + (own / 2.0) : thicknessMm - coverTopMm - beneath - (own / 2.0);
    }

    /// <summary>
    /// How far a footing bar's end leg turns up from its centreline: up to the top cover plane
    /// and not past it, so Revit can hold the leg at distance-to-cover zero.
    /// </summary>
    public static double LegHeightMm(double zMm, double? thicknessMm, double? coverTopMm) =>
        Math.Max(0.0, (thicknessMm ?? 0.0) - (coverTopMm ?? 0.0) - zMm);

    /// <summary>
    /// How much further in a bend sits than a plain bar end: half a diameter, because a leg
    /// presents its barrel to the cover plane where a straight end presents its end face.
    /// </summary>
    public static double BendInsetMm(double? diameterMm) => (diameterMm ?? 0.0) / 2.0;

    /// <summary>
    /// The centreline of one footing bar, bent by its shape code: 00 straight, 11 one end up,
    /// 21 both ends up (a U-bar). Bent ends are pulled back from the cover plane by the inset.
    /// </summary>
    public static IReadOnlyList<Point3> BarPoints(string? shapeCode, double startMm, double endMm, double positionMm, double zMm, string axis = "X", double legMm = 0.0, double insetMm = 0.0)
    {
        Point3 P(double along, double height) => axis == "X" ? new Point3(along, positionMm, height) : new Point3(positionMm, along, height);

        if (legMm < MinLegMm || shapeCode is null || !BentShapeCodes.Contains(shapeCode))
        {
            return [P(startMm, zMm), P(endMm, zMm)];
        }

        var inset = Math.Max(0.0, insetMm);
        var bends = shapeCode == ShapeUBar ? 2 : 1;
        if (endMm - startMm - (bends * inset) < MinBarLengthMm)
        {
            inset = 0.0;
        }

        if (shapeCode == ShapeUBar)
        {
            var low = startMm + inset;
            var high = endMm - inset;
            return [P(low, zMm + legMm), P(low, zMm), P(high, zMm), P(high, zMm + legMm)];
        }

        var end = endMm - inset;
        return [P(startMm, zMm), P(end, zMm), P(end, zMm + legMm)];
    }

    /// <summary>
    /// Where a layer's bar length changes behaviour along the array axis: the outline's vertices.
    /// A varying set must not span a vertex, or Revit fans bars out past the concrete.
    /// </summary>
    public static IReadOnlyList<double> RegionBreaks(IReadOnlyList<Point2> outline, string axis = "X")
    {
        ArgumentNullException.ThrowIfNull(outline);
        return outline.Select(p => Math.Round(axis == "X" ? p.Y : p.X, 6)).Distinct().Order().ToList();
    }

    /// <summary>Groups bar positions into the stretches between breaks; empty stretches are dropped.</summary>
    public static IReadOnlyList<(string Label, IReadOnlyList<double> Positions)> SplitIntoRegions(IReadOnlyList<double> positions, IReadOnlyList<double> breaks)
    {
        ArgumentNullException.ThrowIfNull(positions);
        ArgumentNullException.ThrowIfNull(breaks);
        if (positions.Count == 0)
        {
            return [];
        }

        var inner = breaks.Where(v => positions[0] < v && v < positions[^1]).ToList();
        if (inner.Count == 0)
        {
            return [(string.Empty, positions)];
        }

        var regions = new List<(string, IReadOnlyList<double>)>();
        var remaining = positions.ToList();
        double? lower = null;
        foreach (var boundary in inner.Select(v => (double?)v).Append(null))
        {
            List<double> taken;
            if (boundary is null)
            {
                taken = remaining;
                remaining = [];
            }
            else
            {
                taken = remaining.Where(p => p < boundary).ToList();
                remaining = remaining.Where(p => p >= boundary).ToList();
            }

            if (taken.Count > 0)
            {
                regions.Add((RegionLabel(lower, boundary), taken));
            }

            lower = boundary;
        }

        return regions;
    }

    /// <summary>
    /// One scheduled footing layer as one plan per distribution region. Each bar's length
    /// comes from its own scan line through the outline, less the side cover.
    /// </summary>
    public static IReadOnlyList<LayerPlan> PlanFootingLayer(
        FootingRebarRow row, IReadOnlyList<Point2> outline, double thicknessMm, double coverTopMm, double coverBottomMm, double coverSideMm, IReadOnlyList<FootingRebarRow>? siblingRows = null)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(outline);
        siblingRows ??= [];
        var notes = new List<string>();
        var axis = RcWorkbook.Directions.Contains(row.Direction) ? row.Direction : "X";
        var (minX, minY, maxX, maxY) = Bounds(outline);
        var (acrossLow, acrossHigh) = axis == "X" ? (minY, maxY) : (minX, maxX);
        var span = InsetSegment(acrossLow, acrossHigh, coverSideMm);
        if (span is null)
        {
            return [new LayerPlan(row, [], false, notes: [$"side cover of {ScheduleText.G(coverSideMm)} mm leaves no room to array bars across the pad"])];
        }

        var (spanLow, spanHigh) = span.Value;
        var z = LayerElevation(row, siblingRows.Count > 0 ? siblingRows : [row], thicknessMm, coverTopMm, coverBottomMm);
        var positions = BarPositions(spanLow, spanHigh, row.Count, row.SpacingMm);

        // A count and spacing needing more room than the pad has: Revit lays the set out past
        // the cover and nothing in the model looks wrong, so the schedule has to say so.
        if (positions.Count > 0 && (positions[0] < spanLow - 0.5 || positions[^1] > spanHigh + 0.5))
        {
            notes.Add(
                $"{positions.Count} bars at {ScheduleText.G(row.SpacingMm ?? 0.0)} mm need {ScheduleText.F0(positions[^1] - positions[0])} mm, and only {ScheduleText.F0(spanHigh - spanLow)} mm is available between the side cover — the run overhangs it by {ScheduleText.F0(Math.Max(spanLow - positions[0], positions[^1] - spanHigh))} mm at each end");
        }

        var leg = LegHeightMm(z, thicknessMm, coverTopMm);
        var inset = BendInsetMm(row.DiameterMm);
        if (row.ShapeCode is not null && BentShapeCodes.Contains(row.ShapeCode))
        {
            if (leg < MinLegMm)
            {
                notes.Add($"shape {row.ShapeCode} asks for end legs, but only {ScheduleText.F0(leg)} mm is available between this layer and the top cover — placed straight");
            }
            else
            {
                notes.Add($"shape {row.ShapeCode}: {ScheduleText.F0(leg)} mm end legs, turned up {ScheduleText.F0(inset)} mm inside the side cover so the outside of the bend lands on it");
                if (row.IsBottom && siblingRows.Any(o => o.IsTop))
                {
                    notes.Add("these legs reach the top cover, where the top mat also sits — check the top layer's end cover if the two should not cross");
                }
            }
        }

        var breaks = RegionBreaks(outline, axis);
        var acrossVector = axis == "X" ? new Point3(0, 1, 0) : new Point3(1, 0, 0);
        var plans = new List<LayerPlan>();
        var skipped = 0;
        foreach (var (label, regionPositions) in SplitIntoRegions(positions, breaks))
        {
            var bars = new List<BarSpec>();
            var used = new List<double>();
            foreach (var position in regionPositions)
            {
                foreach (var (start, end) in ScanSegments(outline, position, axis))
                {
                    var extent = InsetSegment(start, end, coverSideMm);
                    if (extent is null)
                    {
                        skipped++;
                        continue;
                    }

                    var points = BarPoints(row.ShapeCode, extent.Value.Low, extent.Value.High, position, z, axis, leg, inset);
                    bars.Add(new BarSpec(points, row.DiameterMm, row.BarType, row.ShapeCode, BarRole.FootingLayer,
                        $"{row.TypeMark} {row.Layer}{row.Direction}{(label.Length > 0 ? " " + label : string.Empty)}"));
                    used.Add(position);
                }
            }

            if (bars.Count == 0)
            {
                continue;
            }

            var regionNotes = new List<string>(notes);
            var uniform = LengthsAgree(bars);
            if (!uniform)
            {
                regionNotes.Add("bars vary across this region — placed as a varying set so Revit lengths each one from its constraints");
            }

            // Across the positions that produced a bar, not the ones considered: counting an
            // empty position stretched the distribution by a whole spacing.
            var length = used[^1] - used[0];
            if (length == 0)
            {
                length = spanHigh - spanLow;
            }

            plans.Add(new LayerPlan(row, bars, uniform, acrossVector, length, regionNotes, label));
        }

        if (skipped > 0)
        {
            foreach (var plan in plans)
            {
                plan.Notes.Add($"{skipped} bar position(s) fell outside the pad once side cover was taken off");
            }
        }

        if (plans.Count == 0)
        {
            return [new LayerPlan(row, [], false, acrossVector, spanHigh - spanLow, notes)];
        }

        if (plans.Count > 1)
        {
            foreach (var plan in plans)
            {
                plan.Notes.Add($"one of {plans.Count} region(s) in this layer");
            }
        }

        return plans;
    }

    /// <summary>
    /// Every layer of one footing type in schedule order. <paramref name="outline"/> overrides
    /// the placement's, so bars and pad share one local frame.
    /// </summary>
    public static IReadOnlyList<LayerPlan> PlanFooting(FootingType footingType, IEnumerable<FootingRebarRow> rows, FootingPlacement? placement = null, IReadOnlyList<Point2>? outline = null)
    {
        ArgumentNullException.ThrowIfNull(footingType);
        ArgumentNullException.ThrowIfNull(rows);
        outline ??= OutlineFor(footingType, placement);
        var list = rows.ToList();
        var plans = new List<LayerPlan>();
        foreach (var row in list)
        {
            plans.AddRange(PlanFootingLayer(
                row,
                outline,
                footingType.ThicknessMm ?? 0.0,
                footingType.CoverTopMm ?? 0.0,
                footingType.CoverBottomMm ?? 0.0,
                row.EndCoverMm ?? footingType.CoverSideMm ?? 0.0,
                list));
        }

        return plans;
    }

    /// <summary>
    /// Where <paramref name="count"/> main bars sit in the section, corners first, the rest
    /// shared between the faces by length. Bar centres relative to the section centre.
    /// </summary>
    public static IReadOnlyList<Point2> ArrangeColumnBars(int count, double widthMm, double depthMm, double coverMm, double tieDiameterMm, double mainDiameterMm)
    {
        var inset = coverMm + tieDiameterMm + (mainDiameterMm / 2.0);
        var hw = (widthMm / 2.0) - inset;
        var hd = (depthMm / 2.0) - inset;
        if (count <= 0 || hw <= 0 || hd <= 0)
        {
            return [];
        }

        var corners = new List<Point2> { new(-hw, -hd), new(hw, -hd), new(hw, hd), new(-hw, hd) };
        if (count <= 4)
        {
            return corners.Take(count).ToList();
        }

        var remaining = count - 4;
        var xFace = 2 * hw;
        var yFace = 2 * hd;
        var total = xFace + yFace;
        var perX = total != 0 ? (int)Math.Round(remaining * (xFace / total) / 2.0, MidpointRounding.ToEven) : 0;
        perX = Math.Max(0, Math.Min(perX, remaining / 2));
        var perY = (remaining - (2 * perX)) / 2;
        var leftover = remaining - (2 * perX) - (2 * perY);
        var positions = new List<Point2>(corners);
        for (var i = 0; i < perX; i++)
        {
            var offset = -hw + ((i + 1) * (xFace / (perX + 1.0)));
            positions.Add(new Point2(offset, -hd));
            positions.Add(new Point2(offset, hd));
        }

        for (var i = 0; i < perY; i++)
        {
            var offset = -hd + ((i + 1) * (yFace / (perY + 1.0)));
            positions.Add(new Point2(-hw, offset));
            positions.Add(new Point2(hw, offset));
        }

        // An odd leftover goes on a long face, where a detailer would put it.
        for (var i = 0; i < leftover; i++)
        {
            positions.Add(new Point2(0.0, i % 2 == 0 ? hd : -hd));
        }

        return positions.Take(count).ToList();
    }

    /// <summary>
    /// Straight vertical bars for one main-bar group. Laps and starters are deliberately absent.
    /// </summary>
    public static IReadOnlyList<BarSpec> PlanColumnMains(ColumnRebarRow row, ColumnType columnType, double heightMm, double tieDiameterMm = 0.0, double baseZ = 0.0)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(columnType);
        return ArrangeColumnBars(row.Count ?? 0, columnType.WidthMm ?? 0.0, columnType.DepthMm ?? 0.0, columnType.CoverMm ?? 0.0, tieDiameterMm, row.DiameterMm ?? 0.0)
            .Select(p => new BarSpec([new Point3(p.X, p.Y, baseZ), new Point3(p.X, p.Y, baseZ + heightMm)], row.DiameterMm, row.BarType, row.ShapeCode, BarRole.ColumnMain, $"{row.TypeMark} main"))
            .ToList();
    }

    /// <summary>The closed link's centreline: the section inset by cover and half a tie, closed.</summary>
    public static IReadOnlyList<Point3>? TieOutline(ColumnType columnType, double tieDiameterMm, double z)
    {
        ArgumentNullException.ThrowIfNull(columnType);
        var inset = (columnType.CoverMm ?? 0.0) + (tieDiameterMm / 2.0);
        var hw = ((columnType.WidthMm ?? 0.0) / 2.0) - inset;
        var hd = ((columnType.DepthMm ?? 0.0) / 2.0) - inset;
        if (hw <= 0 || hd <= 0)
        {
            return null;
        }

        return [new(-hw, -hd, z), new(hw, -hd, z), new(hw, hd, z), new(-hw, hd, z), new(-hw, -hd, z)];
    }

    /// <summary>
    /// The tie sets for one column: confined ends and a looser middle when the row carries
    /// SpacingEnd and ConfinementLength, one set otherwise.
    /// </summary>
    public static IReadOnlyList<BarSetSpec> PlanColumnTies(ColumnRebarRow row, ColumnType columnType, double heightMm, double baseZ = 0.0)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(columnType);
        if (row.SpacingMm is null or 0)
        {
            return [];
        }

        BarSetSpec? Build(double start, double end, double spacing, string label)
        {
            var span = end - start;
            if (span <= 0)
            {
                return null;
            }

            var points = TieOutline(columnType, row.DiameterMm ?? 0.0, start);
            if (points is null)
            {
                return null;
            }

            var count = Math.Max(1, (int)Math.Floor(span / spacing) + 1);
            var bar = new BarSpec(points, row.DiameterMm, row.BarType, row.ShapeCode, BarRole.ColumnTie, $"{row.TypeMark} tie {label}");
            return new BarSetSpec(bar, count, spacing, LayoutRule.NumberWithSpacing, new Point3(0, 0, 1), span);
        }

        var top = baseZ + heightMm;
        if (!row.HasConfinement)
        {
            return new[] { Build(baseZ, top, row.SpacingMm.Value, "full") }.OfType<BarSetSpec>().ToList();
        }

        var zone = Math.Min(row.ConfinementLengthMm!.Value, heightMm / 2.0);
        return new[]
        {
            Build(baseZ, baseZ + zone, row.SpacingEndMm!.Value, "bottom"),
            Build(baseZ + zone, top - zone, row.SpacingMm.Value, "middle"),
            Build(top - zone, top, row.SpacingEndMm.Value, "top"),
        }.OfType<BarSetSpec>().ToList();
    }

    private static bool LengthsAgree(List<BarSpec> bars)
    {
        if (bars.Count < 2)
        {
            return bars.Count > 0;
        }

        var lengths = bars.Select(b => b.LengthMm).ToList();
        return lengths.Max() - lengths.Min() <= UniformToleranceMm;
    }

    private static string RegionLabel(double? lower, double? upper) => (lower, upper) switch
    {
        (null, null) => string.Empty,
        (null, { } u) => $"up to {ScheduleText.F0(u)}",
        ({ } l, null) => $"from {ScheduleText.F0(l)}",
        ({ } l, { } u) => $"{ScheduleText.F0(l)}–{ScheduleText.F0(u)}",
    };
}
