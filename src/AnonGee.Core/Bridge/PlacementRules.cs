using System.Globalization;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;

namespace AnonGee.Core.Bridge;

/// <summary>A column's section as a beam sees it: where its faces are.</summary>
/// <param name="WidthMm">Width.</param>
/// <param name="DepthMm">Depth.</param>
/// <param name="RotationDegrees">Rotation in plan.</param>
public sealed record ColumnFace(double? WidthMm, double? DepthMm, double RotationDegrees);

/// <summary>
/// The pure geometry of the placement commands: pad outlines, beam cut-backs at column faces,
/// slab insets at beam faces, and the sentences a run ends with.
/// </summary>
/// <remarks>
/// Ported from <c>commands/{footings,beams,slabs,stairs,_placement}.py</c>. Everything here is
/// decided from the workbook alone; the Revit half only places what it is given.
/// </remarks>
public static class PlacementRules
{
    /// <summary>Where a pad's, column's, beam's, slab's and stair's sizes come from.</summary>
    public const string FootingTypes = "FOOTING_TYPES";

    /// <summary>Column sections.</summary>
    public const string ColumnTypes = "COLUMN_TYPES";

    /// <summary>Beam sections.</summary>
    public const string BeamTypes = "BEAM_TYPES";

    /// <summary>Slab thicknesses.</summary>
    public const string SlabTypes = "SLAB_TYPES";

    /// <summary>Stair sizes.</summary>
    public const string StairTypes = "STAIR_TYPES";

    /// <summary>EdgeRule / EndPrep: stop at the column or beam face (the default, and the BIM-correct one).</summary>
    public const string ColumnFace = "column face";

    /// <summary>EdgeRule: leave the edge on the grid line.</summary>
    public const string GridLine = "grid line";

    /// <summary>EdgeRule: inset to the inner face of the beam on each edge (the slab default).</summary>
    public const string InnerFace = "inner face of beam";

    /// <summary>EdgeRule: push out to the outer face.</summary>
    public const string OuterFace = "outer face of beam";

    /// <summary><c>"0,0; 2400,0; 2400,2400"</c> as corners, or null when it cannot be read or has fewer than three.</summary>
    public static IReadOnlyList<Point2>? ParseOutline(string? text)
    {
        var points = new List<Point2>();
        foreach (var raw in (text ?? string.Empty).Replace('\n', ';').Split(';'))
        {
            var part = raw.Trim();
            if (part.Length == 0)
            {
                continue;
            }

            var bits = part.Replace("(", string.Empty, StringComparison.Ordinal).Replace(")", string.Empty, StringComparison.Ordinal).Split(',');
            if (bits.Length != 2
                || !double.TryParse(bits[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var x)
                || !double.TryParse(bits[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var y))
            {
                return null;
            }

            points.Add(new Point2(x, y));
        }

        return points.Count >= 3 ? points : null;
    }

    /// <summary>A pad's rectangle about its own centre from the type's Length (along X) and Width.</summary>
    public static IReadOnlyList<Point2> PadRectangle(double lengthMm, double widthMm)
    {
        var halfLength = lengthMm / 2.0;
        var halfWidth = widthMm / 2.0;
        return [new(-halfLength, -halfWidth), new(halfLength, -halfWidth), new(halfLength, halfWidth), new(-halfLength, halfWidth)];
    }

    /// <summary>
    /// Every column's faces, keyed on the level its top reaches (the level a beam sits on) and
    /// its two grids. Read once from COLUMN_PLACEMENT and COLUMN_TYPES.
    /// </summary>
    public static IReadOnlyDictionary<string, ColumnFace> ColumnFaces(IEnumerable<PlacementRow> columns, IReadOnlyDictionary<string, TypeSizes> sections)
    {
        ArgumentNullException.ThrowIfNull(columns);
        ArgumentNullException.ThrowIfNull(sections);
        var faces = new Dictionary<string, ColumnFace>(StringComparer.Ordinal);
        foreach (var row in columns)
        {
            var section = sections.GetValueOrDefault(ScheduleText.Fold(row.TypeMark));
            if (section?.WidthMm is null or 0 && section?.DepthMm is null or 0)
            {
                continue;
            }

            faces[Key(row.TopLevel, row.GridX, row.GridY)] = new ColumnFace(section!.WidthMm, section.DepthMm, row.RotationDegrees ?? 0.0);
        }

        return faces;
    }

    /// <summary>
    /// How far to pull each end of a beam back so it stops at the column face: half the
    /// column's dimension along the beam's own direction (swapped when the column is turned).
    /// An end with no column under it stays on the grid; <paramref name="missing"/> says which.
    /// </summary>
    public static (double Start, double End) Cutback(PlacementRow row, IReadOnlyDictionary<string, ColumnFace> faces, out IReadOnlyList<string> missing)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(faces);
        var lacking = new List<string>();
        missing = lacking;
        if (ScheduleText.Fold(row.EdgeRule) == ScheduleText.Fold(GridLine))
        {
            return (0.0, 0.0);
        }

        var dx = row.StartMm is { } s && row.EndMm is { } e ? e.X - s.X : 0.0;
        var dy = row.StartMm is { } s2 && row.EndMm is { } e2 ? e2.Y - s2.Y : 0.0;
        var alongX = Math.Abs(dx) >= Math.Abs(dy);
        var found = new List<double>();
        foreach (var (nameX, nameY, which) in new[] { (row.FromGridX, row.FromGridY, "start"), (row.ToGridX, row.ToGridY, "end") })
        {
            if (!faces.TryGetValue(Key(row.Level, nameX, nameY), out var column))
            {
                lacking.Add(which);
                found.Add(0.0);
                continue;
            }

            // A column turned 90 degrees presents its other face to the beam.
            var turned = Math.Abs(PythonModulo(column.RotationDegrees, 180.0) - 90.0) < 45.0;
            var across = alongX ? (turned ? column.DepthMm : column.WidthMm) : (turned ? column.WidthMm : column.DepthMm);
            found.Add((across ?? 0.0) / 2.0);
        }

        return (found[0], found[1]);
    }

    /// <summary>The note for a beam with an end that has no column under it.</summary>
    public static string NoColumnNote(PlacementRow row, IReadOnlyList<string> missing) =>
        $"'{row.Mark}' has no column under its {string.Join(" and ", missing)} in {Placement.SheetColumns}, so that end is left on the grid line. Beams are cut back by half the column's dimension along their own direction.";

    /// <summary>Pulls each end in along the beam's own direction. Unchanged when the cut-backs would meet.</summary>
    public static (Point2 Start, Point2 End) Trim(Point2 start, Point2 end, (double Start, double End) cutback)
    {
        var length = (end - start).Length;
        if (length <= 0 || cutback.Start + cutback.End >= length)
        {
            return (start, end);
        }

        var unit = (end - start) * (1.0 / length);
        return (start + (unit * cutback.Start), end - (unit * cutback.End));
    }

    /// <summary>
    /// Every beam's width, keyed on its level and both grid pairs. Read once from BEAM_PLACEMENT
    /// and BEAM_TYPES, because forty panels asking four questions each is a lot of lookups.
    /// </summary>
    public static IReadOnlyDictionary<string, double> BeamWidths(IEnumerable<PlacementRow> beams, IReadOnlyDictionary<string, TypeSizes> sections)
    {
        ArgumentNullException.ThrowIfNull(beams);
        ArgumentNullException.ThrowIfNull(sections);
        var widths = new Dictionary<string, double>(StringComparer.Ordinal);
        foreach (var row in beams)
        {
            if (sections.GetValueOrDefault(ScheduleText.Fold(row.TypeMark))?.WidthMm is { } width && width != 0)
            {
                widths[Key(row.Level, row.FromGridX, row.FromGridY, row.ToGridX, row.ToGridY)] = width;
            }
        }

        return widths;
    }

    /// <summary>
    /// The four corners of one slab panel, inset per its EdgeRule: inner face (default) pulls
    /// each edge in by half the width of the beam actually on that edge, outer face pushes it
    /// out, grid line leaves it. Null when nothing is left; <paramref name="missingEdges"/> names
    /// edges with no beam.
    /// </summary>
    public static IReadOnlyList<Point2>? SlabPanel(PlacementRow row, IReadOnlyDictionary<string, double> widths, out IReadOnlyList<string> missingEdges)
    {
        ArgumentNullException.ThrowIfNull(row);
        ArgumentNullException.ThrowIfNull(widths);
        missingEdges = [];
        if (row.StartMm is not { } start || row.EndMm is not { } end)
        {
            return null;
        }

        var rule = ScheduleText.Fold(row.EdgeRule);
        if (rule.Length == 0)
        {
            rule = ScheduleText.Fold(InnerFace);
        }

        if (rule == ScheduleText.Fold(GridLine))
        {
            return Placement.Rectangle(start, end);
        }

        var sign = rule == ScheduleText.Fold(InnerFace) ? 1.0 : -1.0;
        var halves = Insets(row, widths, out missingEdges);
        return Placement.Rectangle(start, end, sign * halves[0], sign * halves[1], sign * halves[2], sign * halves[3]);
    }

    /// <summary>The note for a panel with an edge that has no beam on it.</summary>
    public static string NoBeamNote(PlacementRow row, IReadOnlyList<string> missing) =>
        $"'{row.Mark}' has no beam on its {string.Join("/", missing)} edge in {Placement.SheetBeams}, so that edge is left on the grid line. Slabs are inset by half the width of the beam actually there.";

    /// <summary>The unit vector a flight climbs along in plan, or null.</summary>
    public static Point2? Direction(Point2? start, Point2? end)
    {
        if (start is not { } s || end is not { } e)
        {
            return null;
        }

        var length = (e - s).Length;
        return length <= 0 ? null : (e - s) * (1.0 / length);
    }

    /// <summary>The distance between two points, or null.</summary>
    public static double? Distance(Point2? start, Point2? end) =>
        start is { } s && end is { } e ? (e - s).Length : null;

    /// <summary>
    /// Why there was nothing to do: every row matched, or not one could be located. They used to
    /// read the same, which reported a run that found no grid as a model already up to date.
    /// </summary>
    public static string NothingToDo(PlanCounts counts, string what, string reading)
    {
        ArgumentNullException.ThrowIfNull(counts);
        if (counts.Invalid > 0 && counts.Matched == 0)
        {
            return $"nothing was placed: not one of the {counts.Invalid} row(s) could be located. Nothing in the model was checked, so this is not a run that found everything already there. ({reading})";
        }

        if (counts.Invalid > 0)
        {
            return $"every {what} that could be located is already there, but {counts.Invalid} row(s) could not be located at all — see the findings ({reading})";
        }

        return $"every {what} the sheet describes is already there";
    }

    /// <summary>What happened, the shortfall first when there is one.</summary>
    public static string WhatHappened(int written, int planned, string what, string reading) =>
        written >= planned
            ? $"{written} {what}(s) written, as one undo step ({reading})"
            : $"{written} of {planned} {what}(s) written — {planned - written} did NOT happen and each one is in the findings. Read those before running anything else, because the next command overwrites them. ({reading})";

    /// <summary>The dry-run sentence.</summary>
    public static string DryRun(int doing, string what, string reading) =>
        $"dry run: {doing} {what}(s) would be placed or changed, and nothing was written. Set Write? to Yes to build. ({reading})";

    /// <summary>A key of folded parts.</summary>
    public static string Key(params string[] parts) => string.Join("\u001f", parts.Select(ScheduleText.Fold));

    private static double[] Insets(PlacementRow row, IReadOnlyDictionary<string, double> widths, out IReadOnlyList<string> missing)
    {
        var edges = new (string Name, string[] Span)[]
        {
            ("left", [row.FromGridX, row.FromGridY, row.FromGridX, row.ToGridY]),
            ("right", [row.ToGridX, row.FromGridY, row.ToGridX, row.ToGridY]),
            ("bottom", [row.FromGridX, row.FromGridY, row.ToGridX, row.FromGridY]),
            ("top", [row.FromGridX, row.ToGridY, row.ToGridX, row.ToGridY]),
        };
        var lacking = new List<string>();
        var found = new double[4];
        for (var i = 0; i < edges.Length; i++)
        {
            var span = edges[i].Span;
            if (widths.TryGetValue(Key(row.Level, span[0], span[1], span[2], span[3]), out var width)
                || widths.TryGetValue(Key(row.Level, span[2], span[3], span[0], span[1]), out width))
            {
                found[i] = width / 2.0;
            }
            else
            {
                lacking.Add(edges[i].Name);
            }
        }

        missing = lacking;
        return found;
    }

    private static double PythonModulo(double value, double divisor)
    {
        var result = value % divisor;
        return result < 0 ? result + divisor : result;
    }
}
