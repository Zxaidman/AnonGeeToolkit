namespace AnonGee.Core.Geometry2D;

/// <summary>
/// One stretch of a face boundary whose edges share a source curve: either a run of chords off
/// one arc (rebuilt as a single arc) or straight edges (collinear points merged).
/// </summary>
/// <param name="IsArc">True when every edge of the run came from the same arc.</param>
/// <param name="Points">The run's node positions, in order, first and last included.</param>
/// <param name="Simplified">The same run with collinear interior points dropped: the chords to use as lines.</param>
public sealed record BoundaryRun(bool IsArc, IReadOnlyList<Point2> Points, IReadOnlyList<Point2> Simplified)
{
    /// <summary>A run needs at least this many points (two chords) to be rebuilt as an arc.</summary>
    public const int ArcMinPoints = 3;

    /// <summary>
    /// The start, a middle point and the end for rebuilding the arc, or null when the run is not an
    /// arc, too short, or closes on itself (a full circle, which one arc cannot represent).
    /// </summary>
    public (Point2 Start, Point2 Middle, Point2 End)? ArcThrough(double shortCurve)
    {
        if (!IsArc || Points.Count < ArcMinPoints)
        {
            return null;
        }

        var start = Points[0];
        var end = Points[^1];
        var middle = Points[Points.Count / 2];
        if (start.DistanceTo(end) <= shortCurve || start.DistanceTo(middle) <= shortCurve)
        {
            return null;
        }

        return (start, middle, end);
    }
}

/// <summary>Turns a traced face into boundary runs ready to become Revit curves.</summary>
/// <remarks>Ported from Draw Floor 1.4.1 (<c>group_runs</c>, <c>simplify_line_run</c>, <c>build_loop</c>).</remarks>
public static class BoundaryPlanner
{
    /// <summary>Sine of the angle under which three points count as collinear.</summary>
    public const double CollinearTolerance = 1.0e-6;

    /// <summary>Splits <paramref name="cycle"/> into runs of edges with one source each.</summary>
    /// <param name="graph">The graph the cycle belongs to.</param>
    /// <param name="cycle">Node indices of the face.</param>
    /// <param name="sources">The curve sources recorded while reading geometry.</param>
    /// <param name="rebuildArcs">False treats the whole cycle as one straight run.</param>
    public static IReadOnlyList<BoundaryRun> Plan(PlanarGraph graph, IReadOnlyList<int> cycle, CurveSourceTable sources, bool rebuildArcs = true)
    {
        ArgumentNullException.ThrowIfNull(graph);
        ArgumentNullException.ThrowIfNull(cycle);
        ArgumentNullException.ThrowIfNull(sources);

        IEnumerable<(int Source, List<int> Nodes)> runs = rebuildArcs
            ? GroupRuns(cycle, (a, b) => graph.SourceOf(a, b))
            : [(CurveSourceTable.Line, [.. cycle, cycle[0]])];

        var result = new List<BoundaryRun>();
        foreach (var (source, nodes) in runs)
        {
            var points = nodes.Select(n => graph.Points[n]).ToList();
            result.Add(new BoundaryRun(rebuildArcs && sources.IsArc(source), points, SimplifyLineRun(points)));
        }

        return result;
    }

    /// <summary>Splits the ring into consecutive runs sharing one source; each run lists its end nodes too.</summary>
    internal static List<(int Source, List<int> Nodes)> GroupRuns(IReadOnlyList<int> cycle, Func<int, int, int> sourceOf)
    {
        var count = cycle.Count;
        var edgeSources = new int[count];
        for (var i = 0; i < count; i++)
        {
            edgeSources[i] = sourceOf(cycle[i], cycle[(i + 1) % count]);
        }

        // Rotate so index 0 starts a run, otherwise the wrap-around splits one run in two.
        var offset = 0;
        for (var i = 0; i < count; i++)
        {
            if (edgeSources[i] != edgeSources[(i - 1 + count) % count])
            {
                offset = i;
                break;
            }
        }

        var runs = new List<(int, List<int>)>();
        int? currentSource = null;
        var current = new List<int>();
        for (var k = 0; k < count; k++)
        {
            var i = (offset + k) % count;
            var source = edgeSources[i];
            if (source != currentSource && current.Count > 0)
            {
                runs.Add((currentSource!.Value, current));
                current = [];
            }

            currentSource = source;
            if (current.Count == 0)
            {
                current.Add(cycle[i]);
            }

            current.Add(cycle[(i + 1) % count]);
        }

        if (current.Count > 0)
        {
            runs.Add((currentSource!.Value, current));
        }

        return runs;
    }

    /// <summary>Drops collinear interior points, keeping both ends.</summary>
    internal static IReadOnlyList<Point2> SimplifyLineRun(IReadOnlyList<Point2> ring)
    {
        if (ring.Count <= 2)
        {
            return ring;
        }

        var kept = new List<Point2> { ring[0] };
        for (var i = 1; i < ring.Count - 1; i++)
        {
            var u = ring[i] - kept[^1];
            var v = ring[i + 1] - ring[i];
            double lu = u.Length, lv = v.Length;
            if (lu < 1.0e-9 || lv < 1.0e-9)
            {
                continue;
            }

            if (Math.Abs(u.Cross(v)) / (lu * lv) > CollinearTolerance)
            {
                kept.Add(ring[i]);
            }
        }

        kept.Add(ring[^1]);
        return kept;
    }
}
