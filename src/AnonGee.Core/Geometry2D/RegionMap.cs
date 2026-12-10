namespace AnonGee.Core.Geometry2D;

/// <summary>
/// Closed plan regions bounded by a set of outlines: split, graph, faces and a point index,
/// built once and queried per click.
/// </summary>
/// <remarks>
/// The pipeline of Draw Floor 1.4.1 <c>build_regions</c> without the Revit reading: segments in,
/// regions out. Arc identity is carried through <see cref="Sources"/>.
/// </remarks>
public sealed class RegionMap
{
    /// <summary>Faces smaller than this (ft²) are slivers, not regions.</summary>
    public const double MinFaceArea = 0.01;

    private RegionMap(CurveSourceTable sources, PlanarGraph graph, IReadOnlyList<int[]> faces, int segments, int pieces, int traced)
    {
        Sources = sources;
        Graph = graph;
        Faces = faces;
        Index = new FaceIndex(graph.Points, faces);
        SegmentCount = segments;
        PieceCount = pieces;
        TracedFaceCount = traced;
    }

    /// <summary>The curve sources the segments refer to.</summary>
    public CurveSourceTable Sources { get; }

    /// <summary>The pruned graph.</summary>
    public PlanarGraph Graph { get; }

    /// <summary>Faces at least <see cref="MinFaceArea"/> in area.</summary>
    public IReadOnlyList<int[]> Faces { get; }

    /// <summary>Point lookup over <see cref="Faces"/>.</summary>
    public FaceIndex Index { get; }

    /// <summary>Input segments.</summary>
    public int SegmentCount { get; }

    /// <summary>Segments after splitting.</summary>
    public int PieceCount { get; }

    /// <summary>Faces traced before the area filter.</summary>
    public int TracedFaceCount { get; }

    /// <summary>Builds the regions bounded by <paramref name="segments"/>.</summary>
    /// <param name="segments">Outline segments of every bounding element, in feet.</param>
    /// <param name="sources">The table the segments' sources index into.</param>
    /// <param name="snap">Node merge distance (Revit's short-curve tolerance).</param>
    /// <param name="shortCurve">Pieces this short or shorter are dropped.</param>
    public static RegionMap Build(IReadOnlyList<Segment2> segments, CurveSourceTable sources, double snap, double shortCurve)
    {
        ArgumentNullException.ThrowIfNull(segments);
        ArgumentNullException.ThrowIfNull(sources);
        var pieces = SegmentSplitter.Split(segments, snap, shortCurve);
        var graph = PlanarGraph.Build(pieces, snap);
        var traced = graph.NodeCount == 0 ? [] : FaceTracer.Trace(graph);
        var usable = traced.Where(f => Math.Abs(Polygon.SignedArea(graph.Points, f)) >= MinFaceArea).ToList();
        return new RegionMap(sources, graph, usable, segments.Count, pieces.Count, traced.Count);
    }

    /// <summary>The region under (<paramref name="x"/>, <paramref name="y"/>), or null.</summary>
    public FaceHit? Find(double x, double y) => Index.Find(x, y);

    /// <summary>The boundary of <paramref name="hit"/> as runs ready to become curves.</summary>
    public IReadOnlyList<BoundaryRun> Boundary(FaceHit hit, bool rebuildArcs = true)
    {
        ArgumentNullException.ThrowIfNull(hit);
        return BoundaryPlanner.Plan(Graph, hit.Cycle, Sources, rebuildArcs);
    }
}
