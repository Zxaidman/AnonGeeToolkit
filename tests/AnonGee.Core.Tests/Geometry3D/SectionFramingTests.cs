using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;

namespace AnonGee.Core.Tests.Geometry3D;

public sealed class SectionFramingTests
{
    // 20 ft east-west, 6 ft north-south, 0..10 ft high, centred at (10, 3, 5).
    private static readonly OrientedBox Long = new(new RotatedRectangle(0, 0, 20, 0, 6), 0, 10);

    private static void Near(Point3 expected, Point3 actual)
    {
        Assert.Equal(expected.X, actual.X, 9);
        Assert.Equal(expected.Y, actual.Y, 9);
        Assert.Equal(expected.Z, actual.Z, 9);
    }

    [Fact]
    public void Auto_looks_north_across_the_long_side()
    {
        var frame = SectionFraming.For(Long, SectionFacing.Auto, SectionCut.Front);

        Near(new Point3(0, 1, 0), frame.ViewDirection);
        Near(new Point3(1, 0, 0), frame.BasisX);
        Near(Point3.UnitZ, frame.BasisY);
        Near(new Point3(10, 3, 5), frame.Origin);
        Near(new Point3(-10, -5, -3), frame.Min);
        Near(new Point3(10, 5, 3), frame.Max); // Cut plane on the near (south) face.
    }

    [Fact]
    public void Frame_is_right_handed()
    {
        foreach (var facing in Enum.GetValues<SectionFacing>())
        {
            var f = SectionFraming.For(Long, facing, SectionCut.Front);
            Near(f.BasisZ, f.BasisX.Cross(f.BasisY));
        }
    }

    [Fact]
    public void Middle_cut_puts_the_cut_plane_at_the_centre()
    {
        var frame = SectionFraming.For(Long, SectionFacing.West, SectionCut.Middle);

        Near(new Point3(-1, 0, 0), frame.ViewDirection);
        Assert.Equal(0, frame.Max.Z, 9);
        Assert.Equal(-10, frame.Min.Z, 9); // Depth is the 20 ft length when looking along it.
        Assert.Equal(3, frame.Max.X, 9);   // Width is the 6 ft side.
    }

    [Fact]
    public void Compass_facing_snaps_to_the_nearest_side_of_a_turned_box()
    {
        var turned = Long with { Plan = Long.Plan with { Angle = Math.PI / 6 } }; // 30°.

        var look = SectionFraming.LookDirection(turned, SectionFacing.North);

        // V axis of a 30° box is (-sin30, cos30): closest of the four sides to north.
        Near(new Point3(-0.5, Math.Sqrt(3) / 2, 0), look);
    }

    [Fact]
    public void Auto_on_a_north_south_box_looks_east()
    {
        var tall = new OrientedBox(new RotatedRectangle(0, 0, 4, 0, 30), 0, 3);

        Near(new Point3(1, 0, 0), SectionFraming.LookDirection(tall, SectionFacing.Auto));
    }
}
