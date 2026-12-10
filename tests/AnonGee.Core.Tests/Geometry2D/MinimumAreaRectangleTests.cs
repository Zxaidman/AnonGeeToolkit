using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Tests.Geometry2D;

public sealed class MinimumAreaRectangleTests
{
    private static Point2 P(double x, double y) => new(x, y);

    private static List<Point2> Rotated(IEnumerable<Point2> points, double degrees)
    {
        var a = degrees * Math.PI / 180;
        return points.Select(p => P((p.X * Math.Cos(a)) - (p.Y * Math.Sin(a)), (p.X * Math.Sin(a)) + (p.Y * Math.Cos(a)))).ToList();
    }

    [Fact]
    public void Hull_drops_interior_duplicate_and_collinear_points()
    {
        var hull = ConvexHull.Of([P(0, 0), P(2, 0), P(4, 0), P(4, 3), P(0, 3), P(2, 1), P(0, 0), P(4, 3)]);

        Assert.Equal([P(0, 0), P(4, 0), P(4, 3), P(0, 3)], hull);
    }

    [Fact]
    public void Hull_of_fewer_than_three_points_returns_them()
    {
        Assert.Single(ConvexHull.Of([P(1, 1), P(1, 1)]));
        Assert.Equal(2, ConvexHull.Of([P(0, 0), P(5, 5)]).Count);
        Assert.Empty(ConvexHull.Of([]));
    }

    [Fact]
    public void Axis_aligned_rectangle_is_kept_at_angle_zero()
    {
        var rect = MinimumAreaRectangle.Of([P(0, 0), P(10, 0), P(10, 4), P(0, 4)]);

        Assert.Equal(0, rect.Angle);
        Assert.Equal(40, rect.Area, 9);
    }

    [Theory]
    [InlineData(30)]
    [InlineData(45)]
    [InlineData(72.5)]
    public void Rotated_rectangle_is_found_exactly(double degrees)
    {
        var points = Rotated([P(0, 0), P(10, 0), P(10, 4), P(0, 4), P(5, 2)], degrees);

        var rect = MinimumAreaRectangle.Of(points);

        Assert.Equal(40, rect.Area, 6);
        Assert.Equal(10, Math.Max(rect.Width, rect.Depth), 6);
        Assert.InRange(rect.Angle, 0, Math.PI / 2);
    }

    [Fact]
    public void Near_axis_noise_keeps_model_axes()
    {
        // 0.001° of tessellation wobble: the tightest box is barely smaller, so stay square to the model.
        var rect = MinimumAreaRectangle.Of(Rotated([P(0, 0), P(10, 0), P(10, 4), P(0, 4)], 0.001));

        Assert.Equal(0, rect.Angle);
    }

    [Fact]
    public void A_diagonal_line_gives_a_flat_rectangle_along_it()
    {
        var rect = MinimumAreaRectangle.Of([P(0, 0), P(3, 3)]);

        Assert.Equal(Math.PI / 4, rect.Angle, 9);
        Assert.Equal(0, Math.Min(rect.Width, rect.Depth), 9);
    }

    [Fact]
    public void Angles_fold_into_a_quarter_turn()
    {
        Assert.Equal(0, MinimumAreaRectangle.NormaliseAngle(Math.PI / 2), 12);
        Assert.Equal(Math.PI / 6, MinimumAreaRectangle.NormaliseAngle(-Math.PI / 3), 12);
        Assert.Equal(Math.PI / 6, MinimumAreaRectangle.NormaliseAngle(Math.PI + (Math.PI / 6)), 12);
    }

    [Fact]
    public void No_points_is_an_error()
    {
        Assert.Throws<ArgumentException>(() => MinimumAreaRectangle.Of([]));
    }
}
