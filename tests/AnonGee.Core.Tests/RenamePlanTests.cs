using AnonGee.Core.Text;

namespace AnonGee.Core.Tests;

public class RenamePlanTests
{
    private static readonly NamedItem[] Styles =
    [
        new(1, "AG-Hidden"),
        new(2, "AG-Center"),
        new(3, "Thin Lines"),
        new(4, "XX-Hidden"),
    ];

    [Fact]
    public void Plans_only_names_that_change()
    {
        var plan = RenamePlan.Create(Styles, "AG-", "ANG-", matchCase: true);

        Assert.Equal(
            [new RenameStep(1, "AG-Hidden", "ANG-Hidden"), new RenameStep(2, "AG-Center", "ANG-Center")],
            plan.Steps);
        Assert.Empty(plan.Collisions);
    }

    [Fact]
    public void Flags_a_new_name_that_already_exists()
    {
        var plan = RenamePlan.Create(Styles, "XX-", "AG-", matchCase: true);

        Assert.Empty(plan.Steps);
        Assert.Equal([new RenameStep(4, "XX-Hidden", "AG-Hidden")], plan.Collisions);
    }

    [Fact]
    public void Flags_two_renames_that_land_on_the_same_name()
    {
        var plan = RenamePlan.Create([new(1, "A-1"), new(2, "B-1")], "A-", "", matchCase: true);
        var plan2 = RenamePlan.Create([new(1, "A-1"), new(2, "B-1")], "-", "", matchCase: true);

        Assert.Single(plan.Steps);
        Assert.Equal(2, plan2.Steps.Count);

        var clash = RenamePlan.Create([new(1, "Ax"), new(2, "Bx")], "A", "B", matchCase: true);
        Assert.Empty(clash.Steps);
        Assert.Single(clash.Collisions);
    }

    [Fact]
    public void Allows_a_case_only_change_of_its_own_name()
    {
        var plan = RenamePlan.Create([new(1, "beam")], "b", "B", matchCase: true);

        Assert.Equal([new RenameStep(1, "beam", "Beam")], plan.Steps);
    }

    [Fact]
    public void Rejects_a_rename_to_an_empty_name()
    {
        var plan = RenamePlan.Create([new(1, "Temp")], "Temp", "", matchCase: true);

        Assert.Empty(plan.Steps);
        Assert.Single(plan.Collisions);
    }

    [Fact]
    public void Trims_spaces_left_by_the_replacement()
    {
        var plan = RenamePlan.Create([new(1, "Beam (old)")], "(old)", "", matchCase: true);

        Assert.Equal("Beam", Assert.Single(plan.Steps).NewName);
    }

    [Fact]
    public void Is_empty_when_nothing_matches()
    {
        Assert.True(RenamePlan.Create(Styles, "zzz", "y", matchCase: false).IsEmpty);
    }
}
