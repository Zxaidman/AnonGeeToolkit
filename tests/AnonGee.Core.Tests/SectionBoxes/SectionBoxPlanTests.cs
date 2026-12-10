using AnonGee.Core.Geometry2D;
using AnonGee.Core.Geometry3D;
using AnonGee.Core.SectionBoxes;
using AnonGee.Core.Text;

namespace AnonGee.Core.Tests.SectionBoxes;

public sealed class SectionBoxPlanTests
{
    private static BoxSource Room(long id, string label, double x) =>
        new(id, label, [new Point2(x, 0), new Point2(x + 4, 0), new Point2(x + 4, 3), new Point2(x, 3)], 0, 9);

    private static SectionBoxOptions Options(BoxOutput output, BoxGrouping grouping, string name = "") =>
        new(output, grouping, BoxAlignment.ModelAxes, 1, 0.5, name);

    [Fact]
    public void Together_makes_one_named_box_around_everything()
    {
        var plan = SectionBoxPlan.Build([Room(1, "101 Kitchen", 0), Room(2, "102 Bath", 10)], Options(BoxOutput.Section, BoxGrouping.Together), BoxSourceKind.Rooms, []);

        var only = Assert.Single(plan);
        Assert.Equal("Section - 2 rooms", only.Name);
        Assert.Equal([1L, 2L], only.SourceIds);
        Assert.Equal(16, only.Box.Width, 9);
        Assert.Equal(10, only.Box.Height, 9);
    }

    [Fact]
    public void Each_names_views_uniquely_even_for_duplicate_labels()
    {
        var plan = SectionBoxPlan.Build(
            [Room(1, "Store", 0), Room(2, "Store", 10), Room(3, "Lobby: east", 20)],
            Options(BoxOutput.Callout, BoxGrouping.Each),
            BoxSourceKind.Rooms,
            ["Callout - Store"]);

        Assert.Equal(["Callout - Store 2", "Callout - Store 3", "Callout - Lobby east"], plan.Select(p => p.Name));
    }

    [Fact]
    public void Custom_base_name_is_cleaned_and_used()
    {
        var plan = SectionBoxPlan.Build([Room(1, "A", 0)], Options(BoxOutput.SectionBox3D, BoxGrouping.Together, "  Fit{3D}  "), BoxSourceKind.Selection, []);

        Assert.Equal("Fit 3D - A", Assert.Single(plan).Name);
    }

    [Fact]
    public void Nothing_with_geometry_plans_nothing()
    {
        Assert.Empty(SectionBoxPlan.Build([new BoxSource(1, "x", [], 0, 0)], Options(BoxOutput.Section, BoxGrouping.Together), BoxSourceKind.Selection, []));
    }

    [Fact]
    public void Each_is_capped()
    {
        var many = Enumerable.Range(0, SectionBoxPlan.MaxViews + 5).Select(i => Room(i, $"R{i}", i * 10)).ToList();

        Assert.Equal(SectionBoxPlan.MaxViews, SectionBoxPlan.Build(many, Options(BoxOutput.Section, BoxGrouping.Each), BoxSourceKind.Rooms, []).Count);
    }

    [Fact]
    public void Element_names_are_sanitised_and_made_unique()
    {
        Assert.Equal("a b c", ElementNames.Sanitise(" a{b}  c; "));
        Assert.Equal("View 3", ElementNames.Unique("View", ["view", "VIEW 2 "]));
        Assert.True(ElementNames.Same(" X ", "x"));
    }
}
