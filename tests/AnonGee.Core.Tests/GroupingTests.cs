using AnonGee.Core.Collections;

namespace AnonGee.Core.Tests;

public sealed class GroupingTests
{
    [Fact]
    public void Clusters_values_within_tolerance()
    {
        double[] ys = [10.0, 0.0, 0.4, 10.3, 20.0, 0.2];
        var clusters = Grouping.ClusterBy(ys, y => y, tolerance: 0.5);
        Assert.Equal(3, clusters.Count);
        Assert.Equal([0.0, 0.2, 0.4], clusters[0]);
        Assert.Equal([10.0, 10.3], clusters[1]);
        Assert.Equal([20.0], clusters[2]);
    }

    [Fact]
    public void Rejects_negative_tolerance() =>
        Assert.Throws<ArgumentOutOfRangeException>(() => Grouping.ClusterBy([1.0], y => y, -1));
}
