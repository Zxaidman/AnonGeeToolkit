using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;

namespace AnonGee.Core.Tests.Geometry3D;

public sealed class BoxGeometryTests
{
    private static BoxSource Source(long id, double minZ, double maxZ, params (double X, double Y)[] points) =>
        new(id, $"E{id}", points.Select(p => new Point2(p.X, p.Y)).ToList(), minZ, maxZ);

    private static void Near(Point3 expected, Point3 actual, int digits = 9)
    {
        Assert.Equal(expected.X, actual.X, digits);
        Assert.Equal(expected.Y, actual.Y, digits);
        Assert.Equal(expected.Z, actual.Z, digits);
    }

    [Fact]
    public void Fit_unions_sources_and_adds_offsets()
    {
        var box = BoxFitter.Fit(
            [Source(1, 0, 10, (0, 0), (10, 0)), Source(2, -2, 3, (10, 5))],
            BoxAlignment.ModelAxes,
            side: 1,
            vertical: 0.5)!.Value;

        Assert.Equal(12, box.Width, 9);
        Assert.Equal(7, box.Depth, 9);
        Assert.Equal(-2.5, box.MinZ, 9);
        Assert.Equal(10.5, box.MaxZ, 9);
        Near(new Point3(5, 2.5, 4), box.Center);
    }

    [Fact]
    public void Fit_skips_sources_without_geometry_and_returns_null_for_none()
    {
        var empty = new BoxSource(9, "Unplaced room", [], 0, 10);

        Assert.Null(BoxFitter.Fit([empty], BoxAlignment.ModelAxes));
        Assert.NotNull(BoxFitter.Fit([empty, Source(1, 0, 1, (0, 0), (1, 1))], BoxAlignment.ModelAxes));
    }

    [Fact]
    public void Flat_or_linear_geometry_still_gives_a_box_Revit_accepts()
    {
        var box = BoxFitter.Fit([Source(1, 3, 3, (0, 0), (10, 0))], BoxAlignment.Tightest)!.Value;

        Assert.True(box.Depth >= BoxFitter.MinimumSide - 1e-12);
        Assert.True(box.Height >= BoxFitter.MinimumSide - 1e-12);
        Assert.Equal(3, (box.MinZ + box.MaxZ) / 2, 9);
    }

    [Fact]
    public void Tightest_fit_turns_with_a_diagonal_wall()
    {
        var wall = Source(1, 0, 3, (0, 0), (10, 10), (10.5, 9.5), (0.5, -0.5));

        var axis = BoxFitter.Fit([wall], BoxAlignment.ModelAxes)!.Value;
        var tight = BoxFitter.Fit([wall], BoxAlignment.Tightest)!.Value;

        Assert.Equal(Math.PI / 4, tight.Angle, 6);
        Assert.True(tight.Plan.Area < axis.Plan.Area / 5);
    }

    [Fact]
    public void Corners_of_a_turned_box_sit_on_its_axes()
    {
        var plan = new RotatedRectangle(Math.PI / 2, 0, 4, 0, 2); // U points north, V points west.
        var box = new OrientedBox(plan, 0, 1);

        var corners = box.Corners();

        Assert.Equal(8, corners.Count);
        Near(new Point3(0, 0, 0), corners[0]);
        Near(new Point3(0, 4, 0), corners[1]);
        Near(new Point3(-2, 4, 1), corners[6]);
    }

    [Fact]
    public void Negative_offset_shrinks_but_never_inverts()
    {
        var box = new OrientedBox(new RotatedRectangle(0, 0, 10, 0, 2), 0, 4).Expand(-3, -1);

        Assert.Equal(4, box.Width, 9);
        Assert.Equal(0, box.Depth, 9);
        Assert.Equal(2, box.Height, 9);
    }

    [Fact]
    public void Each_fits_one_box_per_source()
    {
        var each = BoxFitter.FitEach([Source(1, 0, 1, (0, 0), (1, 1)), new BoxSource(2, "x", [], 0, 0), Source(3, 0, 1, (5, 5), (6, 7))], BoxAlignment.ModelAxes);

        Assert.Equal([1L, 3L], each.Select(e => e.Source.Id));
        Assert.Equal(2, each[1].Box.Depth, 9);
    }

    [Fact]
    public void View_plane_projects_and_maps_back()
    {
        // A section looking north: right is east, up is Z, toward the viewer is south.
        var plane = new ViewPlane(new Point3(10, 0, 0), new Point3(1, 0, 0), new Point3(0, 0, 1));

        var rect = plane.Project([new Point3(12, 5, 1), new Point3(8, -3, 4)]);

        Assert.Equal(new ViewRectangle(-2, 1, 2, 4), rect);
        Near(new Point3(0, -1, 0), plane.Toward);
        Near(new Point3(12, -2, 4), plane.ToModel(2, 4, depth: 2));
        Assert.Equal((2.0, 4.0), plane.ToPlane(new Point3(12, 99, 4)));
    }

    [Fact]
    public void View_rectangle_expands_about_its_centre()
    {
        var rect = new ViewRectangle(0, 0, 4, 2).Expand(1);

        Assert.Equal(new ViewRectangle(-1, -1, 5, 3), rect);
        Assert.Equal(0, new ViewRectangle(0, 0, 4, 2).Expand(-5).Width);
    }

    [Fact]
    public void Plan_view_plane_uses_model_axes()
    {
        Assert.Equal(new ViewRectangle(1, 2, 3, 4), ViewPlane.Plan(5).Project([new Point3(1, 2, 0), new Point3(3, 4, 9)]));
    }

    [Fact]
    public void View_rectangle_offset_moves_both_corners() =>
        Assert.Equal(new ViewRectangle(2, -1, 6, 1), new ViewRectangle(0, 0, 4, 2).Offset(2, -1));

    [Fact]
    public void Depth_is_the_distance_toward_the_viewer_and_round_trips_through_ToModel()
    {
        var plane = ViewPlane.Plan(5);
        var point = new Point3(3, 4, 12);

        Assert.Equal(7, plane.Depth(point));
        var (u, v) = plane.ToPlane(point);
        Assert.Equal(point, plane.ToModel(u, v, plane.Depth(point)));
    }
}
