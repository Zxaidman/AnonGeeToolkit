namespace AnonGee.Core.Geometry2D;

/// <summary>
/// An undirected planar graph built from split segments: end points within a snap distance
/// merge into one node, and dead ends are pruned so only edges that can bound a region remain.
/// </summary>
/// <remarks>Ported from Draw Floor 1.4.1 (<c>NodeStore</c>, <c>build_graph</c>).</remarks>
public sealed class PlanarGraph
{
    private PlanarGraph(
        IReadOnlyList<Point2> points,
        Dictionary<int, HashSet<int>> adjacency,
        Dictionary<(int, int), int> edgeSources,
        int rawNodeCount)
    {
        Points = points;
        Adjacency = adjacency;
        EdgeSources = edgeSources;
        RawNodeCount = rawNodeCount;
    }

    /// <summary>Every node position ever created (pruned nodes keep their slot; indices stay valid).</summary>
    public IReadOnlyList<Point2> Points { get; }

    /// <summary>Neighbours of each surviving node.</summary>
    public IReadOnlyDictionary<int, HashSet<int>> Adjacency { get; }

    /// <summary>The curve source of each edge, keyed by <see cref="EdgeKey"/>.</summary>
    public IReadOnlyDictionary<(int, int), int> EdgeSources { get; }

    /// <summary>Nodes before dead ends were pruned.</summary>
    public int RawNodeCount { get; }

    /// <summary>Nodes after pruning.</summary>
    public int NodeCount => Adjacency.Count;

    /// <summary>The undirected key of the edge between <paramref name="a"/> and <paramref name="b"/>.</summary>
    public static (int, int) EdgeKey(int a, int b) => a < b ? (a, b) : (b, a);

    /// <summary>The source of the edge <paramref name="a"/>–<paramref name="b"/>, straight when unknown.</summary>
    public int SourceOf(int a, int b) =>
        EdgeSources.TryGetValue(EdgeKey(a, b), out var source) ? source : CurveSourceTable.Line;

    /// <summary>Builds the graph from <paramref name="pieces"/> (already split at every crossing).</summary>
    /// <param name="pieces">Output of <see cref="SegmentSplitter.Split"/>.</param>
    /// <param name="snap">End points closer than this become the same node.</param>
    public static PlanarGraph Build(IEnumerable<Segment2> pieces, double snap)
    {
        ArgumentNullException.ThrowIfNull(pieces);
        var nodes = new NodeStore(snap);
        var adjacency = new Dictionary<int, HashSet<int>>();
        var sources = new Dictionary<(int, int), int>();

        foreach (var piece in pieces)
        {
            var a = nodes.Add(piece.A);
            var b = nodes.Add(piece.B);
            if (a == b)
            {
                continue;
            }

            Neighbours(adjacency, a).Add(b);
            Neighbours(adjacency, b).Add(a);
            var key = EdgeKey(a, b);

            // An arc source wins over a straight one on the same edge.
            if (piece.Source != CurveSourceTable.Line || !sources.ContainsKey(key))
            {
                sources[key] = piece.Source;
            }
        }

        var raw = adjacency.Count;
        PruneDeadEnds(adjacency);
        return new PlanarGraph(nodes.Points, adjacency, sources, raw);
    }

    private static HashSet<int> Neighbours(Dictionary<int, HashSet<int>> adjacency, int node)
    {
        if (!adjacency.TryGetValue(node, out var set))
        {
            set = [];
            adjacency[node] = set;
        }

        return set;
    }

    /// <summary>Repeatedly removes nodes with one neighbour or none: they cannot bound a region.</summary>
    private static void PruneDeadEnds(Dictionary<int, HashSet<int>> adjacency)
    {
        var changed = true;
        while (changed)
        {
            changed = false;
            foreach (var node in adjacency.Keys.ToList())
            {
                if (!adjacency.TryGetValue(node, out var neighbours) || neighbours.Count > 1)
                {
                    continue;
                }

                foreach (var other in neighbours)
                {
                    adjacency[other].Remove(node);
                }

                adjacency.Remove(node);
                changed = true;
            }
        }
    }

    /// <summary>Snaps points to existing nodes within a distance, using a hash grid of cell 2 × snap.</summary>
    private sealed class NodeStore(double snap)
    {
        private readonly double _cell = snap * 2.0;
        private readonly Dictionary<(int, int), List<int>> _buckets = [];
        private readonly List<Point2> _points = [];

        public IReadOnlyList<Point2> Points => _points;

        public int Add(Point2 point)
        {
            var kx = (int)Math.Floor(point.X / _cell);
            var ky = (int)Math.Floor(point.Y / _cell);
            int? best = null;
            var bestDistance = snap;
            for (var i = kx - 1; i <= kx + 1; i++)
            {
                for (var j = ky - 1; j <= ky + 1; j++)
                {
                    if (!_buckets.TryGetValue((i, j), out var list))
                    {
                        continue;
                    }

                    foreach (var index in list)
                    {
                        var d = _points[index].DistanceTo(point);
                        if (d <= bestDistance)
                        {
                            bestDistance = d;
                            best = index;
                        }
                    }
                }
            }

            if (best is { } found)
            {
                return found;
            }

            var created = _points.Count;
            _points.Add(point);
            if (!_buckets.TryGetValue((kx, ky), out var bucket))
            {
                bucket = [];
                _buckets[(kx, ky)] = bucket;
            }

            bucket.Add(created);
            return created;
        }
    }
}
