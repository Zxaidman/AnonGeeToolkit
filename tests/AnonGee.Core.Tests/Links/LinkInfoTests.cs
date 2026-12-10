using AnonGee.Core.Links;
using static AnonGee.Core.Tests.Links.LinkTestData;

namespace AnonGee.Core.Tests.Links;

public class LinkInfoTests
{
    [Theory]
    [InlineData(0, 0, Coverage.NotApplicable)]
    [InlineData(0, 3, Coverage.None)]
    [InlineData(2, 3, Coverage.Some)]
    [InlineData(3, 3, Coverage.All)]
    public void Coverage_of_a_count(int count, int total, Coverage expected)
    {
        Assert.Equal(expected, Coverages.Of(count, total));
    }

    [Fact]
    public void Coverage_rejects_impossible_counts()
    {
        Assert.Throws<ArgumentOutOfRangeException>(() => Coverages.Of(-1, 2));
        Assert.Throws<ArgumentOutOfRangeException>(() => Coverages.Of(3, 2));
    }

    [Fact]
    public void Display_text_follows_the_counts()
    {
        var link = Link(instances: 3, pinned: 1, inView: 2, hidden: 2);

        Assert.Equal(3, link.InstanceCount);
        Assert.Equal("1 of 3", link.PinnedText);
        Assert.Equal("Hidden", link.InViewText);
        Assert.Equal("Revit", link.KindLabel);
        Assert.Equal("Loaded", link.StatusLabel);
        Assert.Equal("—", Link(instances: 0, inView: 0).PinnedText);
        Assert.Equal("1 of 2 hidden", Link(instances: 2, inView: 2, hidden: 1).InViewText);
        Assert.Equal("Shown", Link().InViewText);
    }

    [Theory]
    [InlineData(LinkStatus.Loaded, false)]
    [InlineData(LinkStatus.Imported, false)]
    [InlineData(LinkStatus.NotFound, true)]
    [InlineData(LinkStatus.Unloaded, true)]
    [InlineData(LinkStatus.UnloadedForMe, true)]
    [InlineData(LinkStatus.ClosedWorkset, true)]
    [InlineData(LinkStatus.NeedsUpgrade, true)]
    [InlineData(LinkStatus.Invalid, true)]
    public void Problems_are_links_that_are_not_usable(LinkStatus status, bool expected)
    {
        Assert.Equal(expected, Link(status: status).HasProblem);
    }
}
