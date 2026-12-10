namespace AnonGee.Core.Geometry2D;

/// <summary>Finds the faces (closed regions) of a <see cref="PlanarGraph"/>.</summary>
/// <remarks>
/// Ported from Draw Floor 1.4.1 <c>trace_faces</c>. Each directed half-edge is walked once: at
/// every node the walk turns to the neighbour just before the one it came from in
/// counter-clockwise order, which traces the face on one side of each edge. The result holds
/// every face, the unbounded outer outline of each connected part included; callers pick the
/// smallest face containing a point, so an outer outline never wins over a bay inside it.
/// </remarks>
public static class FaceTracer
{
    /// <summary>Every face with three or more nodes, as node index cycles.</summary>
    public static IReadOnlyList<int[]> Trace(PlanarGraph graph)
    {
        ArgumentNullException.ThrowIfNull(graph);
        var points = graph.Points;
        var ordered = new Dictionary<int, int[]>();
        var position = new Dictionary<int, Dictionary<int, int>>();
        foreach (var (node, neighbours) in graph.Adjacency)
        {
            var ring = neighbours
                .OrderBy(other => Math.Atan2(points[other].Y - points[node].Y, points[other].X - points[node].X))
                .ToArray();
            ordered[node] = ring;
            var index = new Dictionary<int, int>(ring.Length);
            for (var i = 0; i < ring.Length; i++)
            {
                index[ring[i]] = i;
            }

            position[node] = index;
        }

        var visited = new HashSet<(int, int)>();
        var faces = new List<int[]>();
        var guard = graph.Adjacency.Values.Sum(v => v.Count) + 10;

        foreach (var (start, neighbours) in graph.Adjacency)
        {
            foreach (var first in neighbours)
            {
                if (visited.Contains((start, first)))
                {
                    continue;
                }

                var cycle = new List<int>();
                int a = start, b = first, steps = 0;
                while (true)
                {
                    visited.Add((a, b));
                    cycle.Add(a);
                    var ring = ordered[b];
                    var idx = position[b][a];
                    var next = ring[((idx - 1) % ring.Length + ring.Length) % ring.Length];
                    (a, b) = (b, next);
                    steps++;
                    if (a == start && b == first)
                    {
                        break;
                    }

                    if (steps > guard)
                    {
                        cycle.Clear();
                        break;
                    }
                }

                if (cycle.Count >= 3)
                {
                    faces.Add([.. cycle]);
                }
            }
        }

        return faces;
    }
}

/// <summary>Area, containment and centroid of node cycles.</summary>
public static class Polygon
{
    /// <summary>Signed shoelace area: positive for counter-clockwise cycles.</summary>
    public static double SignedArea(IReadOnlyList<Point2> points, IReadOnlyList<int> cycle)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(cycle);
        var total = 0.0;
        for (var i = 0; i < cycle.Count; i++)
        {
            var p = points[cycle[i]];
            var q = points[cycle[(i + 1) % cycle.Count]];
            total += (p.X * q.Y) - (q.X * p.Y);
        }

        return total * 0.5;
    }

    /// <summary>Even-odd ray test: true when (<paramref name="x"/>, <paramref name="y"/>) is inside the cycle.</summary>
    public static bool Contains(IReadOnlyList<Point2> points, IReadOnlyList<int> cycle, double x, double y)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(cycle);
        var inside = false;
        for (var i = 0; i < cycle.Count; i++)
        {
            var p = points[cycle[i]];
            var q = points[cycle[(i + 1) % cycle.Count]];
            if ((p.Y > y) != (q.Y > y) && p.X + ((y - p.Y) * (q.X - p.X) / (q.Y - p.Y)) > x)
            {
                inside = !inside;
            }
        }

        return inside;
    }

    /// <summary>Average of the cycle's nodes (not the area centroid; matches the Python diagnostics).</summary>
    public static Point2 VertexCentre(IReadOnlyList<Point2> points, IReadOnlyList<int> cycle)
    {
        ArgumentNullException.ThrowIfNull(points);
        ArgumentNullException.ThrowIfNull(cycle);
        double x = 0, y = 0;
        foreach (var n in cycle)
        {
            x += points[n].X;
            y += points[n].Y;
        }

        return new Point2(x / cycle.Count, y / cycle.Count);
    }
}
