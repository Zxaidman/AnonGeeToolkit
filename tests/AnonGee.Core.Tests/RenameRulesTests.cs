using AnonGee.Core.Text;

namespace AnonGee.Core.Tests;

public class RenameRulesTests
{
    [Fact]
    public void Empty_rules_change_nothing()
    {
        var rules = new RenameRules();

        Assert.True(rules.IsEmpty);
        Assert.Equal("Level 1", rules.Apply("Level 1", 0));
    }

    [Fact]
    public void Applies_find_case_prefix_suffix_then_number_in_that_order()
    {
        var rules = new RenameRules
        {
            Find = "lvl",
            Replace = "level",
            Case = NameCase.Upper,
            Prefix = "S-",
            Suffix = "-x",
            Renumber = true,
            Start = 9,
            Digits = 2,
            Separator = "_",
        };

        Assert.Equal("S-LEVEL GROUND-x_09", rules.Apply("lvl ground", 0));
        Assert.Equal("S-LEVEL ROOF-x_10", rules.Apply("Lvl roof", 1));
    }

    [Theory]
    [InlineData(NameCase.Lower, "ground floor plan")]
    [InlineData(NameCase.Title, "Ground Floor Plan")]
    [InlineData(NameCase.Keep, "GROUND floor Plan")]
    public void Changes_case(NameCase nameCase, string expected) =>
        Assert.Equal(expected, new RenameRules { Case = nameCase }.Apply("GROUND floor Plan", 0));

    [Fact]
    public void Puts_the_number_before_the_name_and_honours_the_step()
    {
        var rules = new RenameRules { Renumber = true, Start = 100, Step = 10, Digits = 3, NumberAt = NumberPosition.Before, Separator = " - " };

        Assert.Equal("120 - Sheet", rules.Apply("Sheet", 2));
    }

    [Fact]
    public void Trims_the_result_as_Revit_requires()
    {
        Assert.Equal("Plan", new RenameRules { Find = "Draft", Replace = "" }.Apply("Plan Draft", 0));
    }

    [Fact]
    public void Plan_with_rules_renames_only_the_selected_items_and_numbers_them_in_order()
    {
        NamedItem[] all = [new(1, "A"), new(2, "B"), new(3, "C")];

        var plan = RenamePlan.Create(all, [all[2], all[0]], new RenameRules { Renumber = true, Digits = 1 });

        Assert.Equal([new RenameStep(3, "C", "C 1"), new RenameStep(1, "A", "A 2")], plan.Steps);
    }

    [Fact]
    public void Type_names_only_collide_within_their_family()
    {
        NamedItem[] all = [new(1, "300x600", "Concrete Beam"), new(2, "300x600 old", "Steel Beam"), new(3, "300x600 old", "Concrete Beam")];

        var plan = RenamePlan.Create(all, all, new RenameRules { Find = " old", Replace = "" }, NameScope.UniqueWithinDetail);

        Assert.Equal([new RenameStep(2, "300x600 old", "300x600")], plan.Steps);
        Assert.Equal([new RenameStep(3, "300x600 old", "300x600")], plan.Collisions);
    }

    [Fact]
    public void Free_names_may_repeat()
    {
        NamedItem[] rooms = [new(1, "Office"), new(2, "Office 2")];

        var plan = RenamePlan.Create(rooms, rooms, new RenameRules { Find = " 2", Replace = "" }, NameScope.Free);

        Assert.Single(plan.Steps);
        Assert.Empty(plan.Collisions);
    }
}
