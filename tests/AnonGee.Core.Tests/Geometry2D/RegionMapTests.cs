using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Tests.Geometry2D;

public sealed class RegionMapTests
{
    private const double Snap = 0.00256;

    /// <summary>The four edges of an axis-aligned rectangle, as a beam footprint reads in plan.</summary>
    private static IEnumerable<Segment2> Rectangle(double x0, double y0, double x1, double y1, int source = CurveSourceTable.Line)
    {
        yield return new Segment2(new Point2(x0, y0), new Point2(x1, y0), source);
        yield return new Segment2(new Point2(x1, y0), new Point2(x1, y1), source);
        yield return new Segment2(new Point2(x1, y1), new Point2(x0, y1), source);
        yield return new Segment2(new Point2(x0, y1), new Point2(x0, y0), source);
    }

    /// <summary>A 10 x 10 ft bay framed by four 0.5 ft beams that overlap at the corners.</summary>
    private static List<Segment2> FramedBay() =>
    [
        .. Rectangle(0, 0, 10, 0.5),
        .. Rectangle(0, 9.5, 10, 10),
        .. Rectangle(0, 0, 0.5, 10),
        .. Rectangle(9.5, 0, 10, 10),
    ];

    [Fact]
    public void Click_inside_a_framed_bay_finds_the_inner_faces_of_the_beams()
    {
        var map = RegionMap.Build(FramedBay(), new CurveSourceTable(), Snap, Snap);

        var hit = map.Find(5, 5);

        Assert.NotNull(hit);
        Assert.Equal(81.0, hit.Area, 6); // 9 x 9: the slab edge lands on each beam's inner face.
    }

    [Fact]
    public void Bay_boundary_simplifies_to_four_straight_edges()
    {
        var map = RegionMap.Build(FramedBay(), new CurveSourceTable(), Snap, Snap);
        var hit = map.Find(5, 5)!;

        var runs = map.Boundary(hit);

        var run = Assert.Single(runs);
        Assert.False(run.IsArc);
        Assert.Equal(5, run.Simplified.Count); // closed ring: 4 corners + the start again
        Assert.Contains(new Point2(0.5, 0.5), run.Simplified);
        Assert.Contains(new Point2(9.5, 9.5), run.Simplified);
    }

    [Fact]
    public void Click_on_a_beam_finds_the_beam_not_the_bay()
    {
        var map = RegionMap.Build(FramedBay(), new CurveSourceTable(), Snap, Snap);

        var hit = map.Find(5, 0.25);

        Assert.NotNull(hit);
        Assert.True(hit.Area < 10.0, $"area {hit.Area}");
    }

    [Fact]
    public void Click_outside_every_region_finds_nothing()
    {
        var map = RegionMap.Build(FramedBay(), new CurveSourceTable(), Snap, Snap);

        Assert.Null(map.Find(50, 50));
        Assert.NotNull(map.Index.NearestFaceDistance(50, 50));
    }

    [Fact]
    public void Two_bays_sharing_a_beam_are_separate_regions()
    {
        var segments = FramedBay();
        segments.AddRange(Rectangle(10, 0, 20, 0.5));
        segments.AddRange(Rectangle(10, 9.5, 20, 10));
        segments.AddRange(Rectangle(19.5, 0, 20, 10));
        var map = RegionMap.Build(segments, new CurveSourceTable(), Snap, Snap);

        var left = map.Find(5, 5)!;
        var right = map.Find(15, 5)!;

        Assert.Equal(81.0, left.Area, 6);
        Assert.Equal(85.5, right.Area, 6); // 9.5 x 9: from the shared beam's face at x = 10 to 19.5
        Assert.NotEqual(left.Cycle.OrderBy(n => n), right.Cycle.OrderBy(n => n));
    }

    [Fact]
    public void An_open_frame_has_no_bay()
    {
        // Three beams only: the bay is open on one side, so the click lands in no region.
        List<Segment2> segments = [.. Rectangle(0, 0, 10, 0.5), .. Rectangle(0, 0, 0.5, 10), .. Rectangle(9.5, 0, 10, 10)];
        var map = RegionMap.Build(segments, new CurveSourceTable(), Snap, Snap);

        var hit = map.Find(5, 5);

        Assert.True(hit is null || hit.Area > 81.0);
    }

    [Fact]
    public void Dump_around_a_click_lists_nearby_faces_smallest_first()
    {
        var map = RegionMap.Build(FramedBay(), new CurveSourceTable(), Snap, Snap);
        var hit = map.Find(5, 5)!;

        var dump = RegionDump.Around(map, 5, 5, "test", hit.Cycle);

        Assert.Equal("test", dump.Note);
        Assert.NotEmpty(dump.Nodes);
        Assert.NotEmpty(dump.Edges);
        Assert.Contains(dump.FacesNearClick, f => f.ContainsClick && Math.Abs(f.AreaSqft - 81.0) < 1e-6);
        Assert.Equal(dump.FacesNearClick.OrderBy(f => f.AreaSqft).Select(f => f.AreaSqft), dump.FacesNearClick.Select(f => f.AreaSqft));
        Assert.Equal(hit.Cycle, dump.ChosenFaceNodes);
    }
}
