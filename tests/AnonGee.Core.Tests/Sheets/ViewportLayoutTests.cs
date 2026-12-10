using AnonGee.Core.Geometry2D;
using AnonGee.Core.Sheets;

namespace AnonGee.Core.Tests.Sheets;

public class ViewportLayoutTests
{
    private static readonly Rect2 Area = new(0, 0, 100, 60);

    [Fact]
    public void One_box_is_centred()
    {
        var result = ViewportLayout.Arrange(Area, [(40, 20)], gap: 5);

        Assert.True(result.Fits);
        Assert.Equal(new Point2(50, 30), result.Centres[0]);
    }

    [Fact]
    public void Boxes_fill_a_row_then_wrap_and_each_row_is_centred()
    {
        // Row 1: 40 + 5 + 40 = 85 wide, 20 tall. Row 2: 30 wide, 10 tall. Block 20 + 5 + 10 = 35 tall.
        var result = ViewportLayout.Arrange(Area, [(40, 20), (40, 16), (30, 10)], gap: 5);

        Assert.True(result.Fits);
        var top = 30 + 17.5;
        Assert.Equal(new Point2(7.5 + 20, top - 10), result.Centres[0]);
        Assert.Equal(new Point2(7.5 + 45 + 20, top - 10), result.Centres[1]);
        Assert.Equal(new Point2(50, top - 25 - 5), result.Centres[2]);
    }

    [Fact]
    public void Overflow_is_reported_and_laid_out_from_the_top()
    {
        var result = ViewportLayout.Arrange(Area, [(90, 40), (90, 40)], gap: 5);

        Assert.False(result.Fits);
        Assert.Equal(40, result.Centres[0].Y);
        Assert.Equal(-5, result.Centres[1].Y);
    }

    [Fact]
    public void A_box_wider_than_the_area_gets_its_own_row()
    {
        var result = ViewportLayout.Arrange(Area, [(120, 10), (10, 10)], gap: 2);

        Assert.False(result.Fits);
        Assert.Equal(50, result.Centres[0].X);
        Assert.Equal(50, result.Centres[1].X);
    }

    [Fact]
    public void No_boxes_is_an_empty_fit() => Assert.True(ViewportLayout.Arrange(Area, [], 5).Fits);

    [Fact]
    public void Inset_never_turns_a_rectangle_inside_out()
    {
        Assert.Equal(new Rect2(5, 5, 95, 55), Area.Inset(5));
        Assert.Equal(new Rect2(50, 30, 50, 30), Area.Inset(1000));
    }
}
