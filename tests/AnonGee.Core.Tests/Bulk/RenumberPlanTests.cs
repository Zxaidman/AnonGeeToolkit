using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Numbering;
using AnonGee.Core.Text;

namespace AnonGee.Core.Tests.Bulk;

public class RenumberPlanTests
{
    private static NumberingTemplate Template(string prefix = "A", int start = 101, int step = 1, int digits = 3) =>
        new() { Prefix = prefix, Start = start, Step = step, Digits = digits };

    [Theory]
    [InlineData(0, "A-001")]
    [InlineData(4, "A-005")]
    public void Format_pads_the_number(int index, string expected) =>
        Assert.Equal(expected, new NumberingTemplate { Prefix = "A-", Digits = 3 }.Format(index));

    [Fact]
    public void Counting_down_past_zero_keeps_the_sign_in_front()
    {
        var t = new NumberingTemplate { Start = 1, Step = -1, Digits = 2 };

        Assert.Equal(["01", "00", "-01"], Enumerable.Range(0, 3).Select(t.Format));
    }

    [Fact]
    public void Step_zero_is_refused()
    {
        var t = new NumberingTemplate { Step = 0 };

        Assert.NotNull(t.Error);
        Assert.Throws<ArgumentException>(() => RenumberPlan.Create([], [], t, NameScope.Unique));
    }

    [Fact]
    public void Swapping_two_sheet_numbers_needs_two_phases_and_is_not_a_conflict()
    {
        var a = new NumberedItem(1, "Plan", "A102");
        var b = new NumberedItem(2, "Section", "A101");

        var plan = RenumberPlan.Create([a, b], [a, b], Template(), NameScope.Unique);

        Assert.True(plan.NeedsTwoPhase);
        Assert.Equal(["A101", "A102"], plan.Steps.Select(s => s.NewValue));
        Assert.All(plan.Rows, r => Assert.Equal(ChangeState.Change, r.State));
    }

    [Fact]
    public void A_number_held_by_an_item_outside_the_run_is_a_conflict_when_unique()
    {
        var keep = new NumberedItem(9, "Cover", "A101");
        var move = new NumberedItem(1, "Plan", "X1");

        var plan = RenumberPlan.Create([keep, move], [move], Template(), NameScope.Unique);

        Assert.Empty(plan.Steps);
        Assert.Equal(ChangeState.Conflict, plan.Rows.Single().State);
    }

    [Fact]
    public void Free_scope_allows_the_clash_and_notes_it()
    {
        var keep = new NumberedItem(9, "Office", "101");
        var move = new NumberedItem(1, "Store", "7");

        var plan = RenumberPlan.Create([keep, move], [move], Template(prefix: ""), NameScope.Free);

        Assert.Single(plan.Steps);
        Assert.False(plan.NeedsTwoPhase);
        Assert.Equal("Same number as another item", plan.Rows.Single().Note);
    }

    [Fact]
    public void Items_already_numbered_are_unchanged()
    {
        var a = new NumberedItem(1, "Plan", "A101");

        var plan = RenumberPlan.Create([a], [a], Template(), NameScope.Unique);

        Assert.Empty(plan.Steps);
        Assert.Equal(ChangeState.Unchanged, plan.Rows.Single().State);
    }

    [Fact]
    public void Left_to_right_treats_nearly_equal_x_as_one_column()
    {
        var items = new[]
        {
            new NumberedItem(1, "c", "", X: 10.1, Y: 5),
            new NumberedItem(2, "a", "", X: 0, Y: 9),
            new NumberedItem(3, "b", "", X: 10.0, Y: 1),
        };

        var sorted = RenumberPlan.Sort(items, NumberingOrder.LeftToRight);

        Assert.Equal([2L, 3L, 1L], sorted.Select(i => i.Id));
    }

    [Fact]
    public void By_level_sorts_by_elevation_first()
    {
        var items = new[] { new NumberedItem(1, "", "", X: 0, Elevation: 3), new NumberedItem(2, "", "", X: 9, Elevation: 0) };

        Assert.Equal([2L, 1L], RenumberPlan.Sort(items, NumberingOrder.ByLevel).Select(i => i.Id));
    }

    [Fact]
    public void By_current_is_natural()
    {
        var items = new[] { new NumberedItem(1, "", "A10"), new NumberedItem(2, "", "A2") };

        Assert.Equal([2L, 1L], RenumberPlan.Sort(items, NumberingOrder.ByCurrent).Select(i => i.Id));
    }
}
