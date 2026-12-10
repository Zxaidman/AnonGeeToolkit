using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Tests.Geometry2D;

public sealed class GraphPrimitivesTests
{
    private const double Snap = 0.00256;

    private static Segment2 S(double x0, double y0, double x1, double y1, int source = 0) => new(new Point2(x0, y0), new Point2(x1, y1), source);

    [Fact]
    public void Crossing_segments_split_into_four_pieces()
    {
        var pieces = SegmentSplitter.Split([S(0, 0, 10, 0), S(5, -5, 5, 5)], Snap, Snap);

        Assert.Equal(4, pieces.Count);
        Assert.All(pieces, p => Assert.Equal(5.0, p.Length, 9));
    }

    [Fact]
    public void T_junction_splits_only_the_through_segment()
    {
        var pieces = SegmentSplitter.Split([S(0, 0, 10, 0), S(4, 0, 4, 6)], Snap, Snap);

        Assert.Equal(3, pieces.Count);
        Assert.Contains(pieces, p => Math.Abs(p.Length - 4.0) < 1e-9);
        Assert.Contains(pieces, p => Math.Abs(p.Length - 6.0) < 1e-9);
    }

    [Fact]
    public void Collinear_overlap_is_cut_at_the_other_segments_ends()
    {
        var pieces = SegmentSplitter.Split([S(0, 0, 10, 0), S(4, 0, 14, 0)], Snap, Snap);

        // 0-4, 4-10 from the first; 4-10, 10-14 from the second.
        Assert.Equal(4, pieces.Count);
        Assert.Equal(2, pieces.Count(p => Math.Abs(p.Length - 6.0) < 1e-9));
    }

    [Fact]
    public void Parallel_segments_further_apart_than_snap_do_not_cut()
    {
        var pieces = SegmentSplitter.Split([S(0, 0, 10, 0), S(4, 0.01, 14, 0.01)], Snap, Snap);

        Assert.Equal(2, pieces.Count);
    }

    [Fact]
    public void Pieces_keep_their_source()
    {
        var pieces = SegmentSplitter.Split([S(0, 0, 10, 0, source: 3), S(5, -5, 5, 5)], Snap, Snap);

        Assert.Equal(2, pieces.Count(p => p.Source == 3));
    }

    [Fact]
    public void Graph_merges_end_points_within_snap_and_prunes_dead_ends()
    {
        var graph = PlanarGraph.Build(
        [
            S(0, 0, 10, 0),
            S(10, 0, 10, 10),
            S(10, 10, 0, 10),
            S(0, 10, 0.001, 0), // lands within snap of (0, 0)
            S(10, 10, 15, 15), // a dangling tail
        ], Snap);

        Assert.Equal(5, graph.RawNodeCount);
        Assert.Equal(4, graph.NodeCount);
        Assert.All(graph.Adjacency.Values, n => Assert.Equal(2, n.Count));
    }

    [Fact]
    public void Arc_source_wins_over_straight_on_the_same_edge()
    {
        var graph = PlanarGraph.Build([S(0, 0, 1, 0), S(1, 0, 0, 0, source: 2), S(1, 0, 0, 1), S(0, 1, 0, 0)], Snap);

        Assert.Equal(2, graph.SourceOf(0, 1));
        Assert.Equal(2, graph.SourceOf(1, 0));
    }

    [Fact]
    public void A_square_traces_an_inner_and_an_outer_face_of_equal_area()
    {
        var graph = PlanarGraph.Build([S(0, 0, 4, 0), S(4, 0, 4, 4), S(4, 4, 0, 4), S(0, 4, 0, 0)], Snap);

        var faces = FaceTracer.Trace(graph);

        Assert.Equal(2, faces.Count);
        Assert.All(faces, f => Assert.Equal(16.0, Math.Abs(Polygon.SignedArea(graph.Points, f)), 9));
        Assert.Contains(faces, f => Polygon.SignedArea(graph.Points, f) > 0);
        Assert.Contains(faces, f => Polygon.SignedArea(graph.Points, f) < 0);
    }

    [Fact]
    public void Point_in_polygon_uses_even_odd()
    {
        Point2[] points = [new(0, 0), new(4, 0), new(4, 4), new(0, 4)];
        int[] cycle = [0, 1, 2, 3];

        Assert.True(Polygon.Contains(points, cycle, 2, 2));
        Assert.False(Polygon.Contains(points, cycle, 5, 2));
        Assert.Equal(new Point2(2, 2), Polygon.VertexCentre(points, cycle));
    }

    [Fact]
    public void Same_circle_shares_one_source()
    {
        var table = new CurveSourceTable();

        var a = table.AddArc(1.0, 2.0, 3.0);
        var b = table.AddArc(1.0000001, 2.0, 3.0);
        var c = table.AddArc(5.0, 2.0, 3.0);

        Assert.Equal(a, b);
        Assert.NotEqual(a, c);
        Assert.True(table.IsArc(a));
        Assert.False(table.IsArc(CurveSourceTable.Line));
        Assert.Equal(2, table.ArcCount);
        Assert.Equal(3.0, table.ArcAt(a)!.Radius);
    }

    [Fact]
    public void Runs_split_where_the_source_changes_and_wrap_around()
    {
        // Edges 0-1 and 1-2 are arc 5; the rest straight. The wrap-around must not split the straight run.
        int[] cycle = [0, 1, 2, 3, 4];
        var runs = BoundaryPlanner.GroupRuns(cycle, (a, b) => (a, b) is (0, 1) or (1, 2) ? 5 : 0);

        Assert.Equal(2, runs.Count);
        Assert.Contains(runs, r => r.Source == 5 && r.Nodes.SequenceEqual([0, 1, 2]));
        Assert.Contains(runs, r => r.Source == 0 && r.Nodes.SequenceEqual([2, 3, 4, 0]));
    }

    [Fact]
    public void Collinear_points_are_dropped_from_line_runs()
    {
        Point2[] ring = [new(0, 0), new(1, 0), new(2, 0), new(2, 1), new(2, 2)];

        var simplified = BoundaryPlanner.SimplifyLineRun(ring);

        Assert.Equal([new Point2(0, 0), new Point2(2, 0), new Point2(2, 2)], simplified);
    }

    [Fact]
    public void Arc_run_offers_start_middle_end_but_not_a_closed_circle()
    {
        Point2[] open = [new(1, 0), new(0.7071, 0.7071), new(0, 1)];
        Point2[] closed = [new(1, 0), new(0, 1), new(-1, 0), new(0, -1), new(1, 0)];

        var arc = new BoundaryRun(true, open, open).ArcThrough(Snap);
        var circle = new BoundaryRun(true, closed, closed).ArcThrough(Snap);
        var line = new BoundaryRun(false, open, open).ArcThrough(Snap);

        Assert.NotNull(arc);
        Assert.Equal(new Point2(0.7071, 0.7071), arc.Value.Middle);
        Assert.Null(circle);
        Assert.Null(line);
    }
}
