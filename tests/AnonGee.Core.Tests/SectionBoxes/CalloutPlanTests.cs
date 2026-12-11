using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;
using AnonGee.Core.SectionBoxes;

namespace AnonGee.Core.Tests.SectionBoxes;

public sealed class CalloutPlanTests
{
    private static PlannedBox Box(string name, double minZ, double maxZ) =>
        new(name, new OrientedBox(MinimumAreaRectangle.AxisAligned([new Point2(0, 0), new Point2(4, 3)]), minZ, maxZ), [1]);

    private static readonly CalloutHost Level1 = new(1, "Level 1", "Floor Plan", 4);
    private static readonly CalloutHost Level2 = new(2, "Level 2", "Floor Plan", 14);
    private static readonly CalloutHost Section = new(3, "Section A", "Section", null);

    [Fact]
    public void A_plan_takes_only_boxes_its_cut_height_passes_through()
    {
        var ground = Box("Callout - 101 Kitchen", 0, 10);

        Assert.True(CalloutPlan.Shows(Level1, ground.Box));
        Assert.False(CalloutPlan.Shows(Level2, ground.Box));
        Assert.True(CalloutPlan.Shows(Section, ground.Box));
    }

    [Fact]
    public void Each_box_goes_into_every_view_that_shows_it_with_unique_names()
    {
        var plan = CalloutPlan.Spread(
            [Box("Callout - 101 Kitchen", 0, 10), Box("Callout - 201 Office", 10, 20)],
            [Level1, Level2, Section],
            ["Callout - 101 Kitchen 2"]);

        Assert.Equal(
            [("Callout - 101 Kitchen", "Level 1"), ("Callout - 101 Kitchen 3", "Section A"), ("Callout - 201 Office", "Level 2"), ("Callout - 201 Office 2", "Section A")],
            plan.Select(c => (c.Name, c.Host.Name)));
    }

    [Fact]
    public void Stops_at_the_view_limit()
    {
        var boxes = Enumerable.Range(1, 30).Select(i => Box($"Callout {i}", 0, 10)).ToList();
        var plan = CalloutPlan.Spread(boxes, [Level1, Section], []);
        Assert.Equal(SectionBoxPlan.MaxViews, plan.Count);
    }
}
