using AnonGee.Core.Dimensions;

namespace AnonGee.Core.Tests.Dimensions;

public sealed class SelfDimensionRulesTests
{
    [Theory]
    [InlineData(DimensionSubject.Wall, DimensionAxes.WidthOnly, DimensionPlacement.OnBody)]
    [InlineData(DimensionSubject.Framing, DimensionAxes.WidthOnly, DimensionPlacement.OnBody)]
    [InlineData(DimensionSubject.Slab, DimensionAxes.Both, DimensionPlacement.Inset)]
    [InlineData(DimensionSubject.Other, DimensionAxes.Both, DimensionPlacement.Outside)]
    public void Classify_matches_the_category_rules(DimensionSubject subject, DimensionAxes axes, DimensionPlacement placement)
    {
        Assert.Equal((axes, placement), SelfDimensionRules.Classify(subject));
    }

    [Theory]
    [InlineData(DimensionPlacement.Outside, 2.0, 1.0, 3.0)]
    [InlineData(DimensionPlacement.Inset, 2.0, 1.0, 1.0)]
    [InlineData(DimensionPlacement.Inset, 0.5, 1.0, 0.0)]
    [InlineData(DimensionPlacement.OnBody, 2.0, 1.0, 0.0)]
    public void Side_offset(DimensionPlacement placement, double halfSide, double offset, double expected)
    {
        Assert.Equal(expected, SelfDimensionRules.SideOffset(placement, halfSide, offset));
    }

    [Fact]
    public void Datum_line_is_inset_from_the_far_end_or_midway_when_short()
    {
        Assert.Equal(9.0, SelfDimensionRules.DatumLinePosition([0, 10, 2, 8], 1.0));
        Assert.Equal(0.25, SelfDimensionRules.DatumLinePosition([0, 0.5], 1.0));
        Assert.Throws<ArgumentException>(() => SelfDimensionRules.DatumLinePosition([], 1.0));
    }

    [Fact]
    public void Parallel_and_in_plane_thresholds()
    {
        Assert.True(SelfDimensionRules.IsParallel(-0.99));
        Assert.False(SelfDimensionRules.IsParallel(0.98));
        Assert.True(SelfDimensionRules.IsInViewPlane(0.1));
        Assert.False(SelfDimensionRules.IsInViewPlane(-0.2));
    }
}
