using AnonGee.Core.Geometry2D;
using AnonGee.Core.Sheets;

namespace AnonGee.Core.Tests.Sheets;

public class ViewportAlignmentTests
{
    private static ViewportInfo Vp(long id, string type, int scale, Rect2 box, Point2? origin = null) =>
        new(id, id * 10, $"View {id}", type, scale, box, origin);

    private static readonly ViewportInfo Reference = Vp(1, "FloorPlan", 100, new Rect2(10, 10, 50, 40), new Point2(20, 20));

    [Fact]
    public void Match_prefers_same_type_then_same_scale_then_largest()
    {
        var section = Vp(2, "Section", 100, new Rect2(0, 0, 100, 100));
        var otherScale = Vp(3, "FloorPlan", 50, new Rect2(0, 0, 90, 90));
        var small = Vp(4, "FloorPlan", 100, new Rect2(0, 0, 10, 10));
        var large = Vp(5, "FloorPlan", 100, new Rect2(0, 0, 20, 20));

        Assert.Same(large, ViewportAlignment.Match(Reference, [section, otherScale, small, large]));
        Assert.Same(otherScale, ViewportAlignment.Match(Reference, [section, otherScale]));
        Assert.Null(ViewportAlignment.Match(Reference, [section, Reference]));
    }

    [Theory]
    [InlineData(ViewportAnchor.Centre, 30, 25)]
    [InlineData(ViewportAnchor.TopLeft, 10, 40)]
    [InlineData(ViewportAnchor.BottomLeft, 10, 10)]
    [InlineData(ViewportAnchor.ModelOrigin, 20, 20)]
    public void Anchors(ViewportAnchor anchor, double x, double y) =>
        Assert.Equal(new Point2(x, y), ViewportAlignment.AnchorOf(Reference, anchor));

    [Fact]
    public void Plan_moves_targets_onto_the_reference_and_skips_aligned_ones()
    {
        var off = Vp(2, "FloorPlan", 100, new Rect2(0, 0, 40, 30), new Point2(12, 25));
        var aligned = Vp(3, "FloorPlan", 100, new Rect2(0, 0, 40, 30), new Point2(20, 20));
        var noOrigin = Vp(4, "FloorPlan", 100, new Rect2(0, 0, 40, 30));

        var moves = ViewportAlignment.Plan(Reference, [off, aligned, noOrigin], ViewportAnchor.ModelOrigin, out var skipped);

        var move = Assert.Single(moves);
        Assert.Same(off, move.Target);
        Assert.Equal(new Point2(8, -5), move.Offset);
        Assert.Equal([noOrigin], skipped);
    }

    [Fact]
    public void Reference_without_a_model_origin_explains_itself()
    {
        var reference = Reference with { ModelOrigin = null };
        var ex = Assert.Throws<InvalidOperationException>(() => ViewportAlignment.Plan(reference, [], ViewportAnchor.ModelOrigin, out _));
        Assert.Contains("box corner or centre", ex.Message, StringComparison.Ordinal);
    }
}
