using AnonGee.Core.Annotation;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;

namespace AnonGee.Core.Tests.Annotation;

public class TagPlacementTests
{
    private static readonly ViewRectangle Door = new(0, 0, 10, 4);

    [Theory]
    [InlineData(TagPosition.Center, 5, 2)]
    [InlineData(TagPosition.Above, 5, 6)]
    [InlineData(TagPosition.Below, 5, -2)]
    [InlineData(TagPosition.Left, -2, 2)]
    [InlineData(TagPosition.Right, 12, 2)]
    public void Head_point_sits_the_offset_outside_the_chosen_side(TagPosition position, double u, double v) =>
        Assert.Equal(new Point2(u, v), TagPlacement.HeadPoint(Door, position, 2));

    [Fact]
    public void Negative_offset_is_rejected() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TagPlacement.HeadPoint(Door, TagPosition.Above, -1));

    [Theory]
    [InlineData(5, 100, 500)]
    [InlineData(4, 50, 200)]
    [InlineData(0, 200, 0)]
    public void Paper_distance_scales_with_the_view(double paperMm, int scale, double modelMm) =>
        Assert.Equal(modelMm, TagPlacement.PaperToModelMm(paperMm, scale));

    [Fact]
    public void Paper_distance_rejects_a_zero_scale() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => TagPlacement.PaperToModelMm(5, 0));
}
