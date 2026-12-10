using AnonGee.Core.Dimensions;
using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Tests.Dimensions;

public class DatumDimensionRulesTests
{
    [Fact]
    public void Parallel_datums_group_together_either_way_round()
    {
        Point2[] directions = [new(0, 1), new(1, 0), new(0, -2), new(1, 0.05), new(1, 1)];
        var groups = DatumDimensionRules.GroupParallel(directions);
        Assert.Equal(3, groups.Count);
        Assert.Equal([0, 2], groups[0]);
        Assert.Equal([1, 3], groups[1]);
        Assert.Equal([4], groups[2]);
    }

    [Fact]
    public void Zero_length_directions_are_left_out() =>
        Assert.Equal([[1]], DatumDimensionRules.GroupParallel([Point2.Zero, new Point2(1, 0)]));

    [Fact]
    public void One_end_matches_AutoDIM()
    {
        double[] ends = [0, 100, 2, 98];
        Assert.Equal([SelfDimensionRules.DatumLinePosition(ends, 10)], DatumDimensionRules.StringPositions(ends, 10, bothEnds: false));
    }

    [Fact]
    public void Both_ends_mirror_the_inset()
    {
        var positions = DatumDimensionRules.StringPositions([0, 100], 10, bothEnds: true);
        Assert.Equal([90, 10], positions);
    }

    [Fact]
    public void Short_datums_get_one_string_even_for_both_ends()
    {
        var positions = DatumDimensionRules.StringPositions([0, 8], 10, bothEnds: true);
        Assert.Equal([4], positions);
    }

    [Fact]
    public void No_ends_is_an_error() =>
        Assert.Throws<ArgumentException>(() => DatumDimensionRules.StringPositions([], 10, bothEnds: false));

    [Theory]
    [InlineData(90, 50, 7, 97)]
    [InlineData(10, 50, 7, 3)]
    public void Overall_string_sits_outside_the_chain_toward_its_end(double chain, double mid, double gap, double expected) =>
        Assert.Equal(expected, DatumDimensionRules.OverallPosition(chain, mid, gap));

    [Theory]
    [InlineData(2, false)]
    [InlineData(3, true)]
    public void Overall_string_only_adds_something_from_three_datums(int count, bool wanted) =>
        Assert.Equal(wanted, DatumDimensionRules.WantsOverall(count));
}
