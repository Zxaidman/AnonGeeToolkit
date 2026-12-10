using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.Tests.Bulk;

public class ParameterEditPlanTests
{
    private static ParameterTarget Text(long id, string value, bool readOnly = false, string? source = null) =>
        new(id, $"E{id}", ParameterStorage.Text, value, value, readOnly, source);

    private static ParameterTarget Length(long id, string display) =>
        new(id, $"E{id}", ParameterStorage.Real, display, display, false);

    [Fact]
    public void Prefix_changes_text_and_skips_read_only_and_missing()
    {
        var targets = new[]
        {
            Text(1, "Wall"),
            Text(2, "Locked", readOnly: true),
            new ParameterTarget(3, "E3", ParameterStorage.None, "", "", false),
        };

        var plan = ParameterEditPlan.Create(targets, new ParameterEditRule { Operation = ParameterOperation.Prefix, Value = "EX-" });

        Assert.Equal("EX-Wall", plan.Rows[0].After);
        Assert.Equal([ChangeState.Change, ChangeState.Skip, ChangeState.Skip], plan.Rows.Select(r => r.State));
        Assert.Equal(ParameterWriteKind.Text, plan.Steps.Single().Write.Kind);
    }

    [Fact]
    public void Setting_the_value_it_already_has_is_unchanged()
    {
        var plan = ParameterEditPlan.Create([Text(1, "A")], new ParameterEditRule { Value = "A" });

        Assert.Empty(plan.Steps);
        Assert.Equal(ChangeState.Unchanged, plan.Rows.Single().State);
    }

    [Fact]
    public void Prefix_on_a_number_is_refused_with_a_reason()
    {
        var plan = ParameterEditPlan.Create([Length(1, "3000 mm")], new ParameterEditRule { Operation = ParameterOperation.Prefix, Value = "x" });

        Assert.Equal(ChangeState.Skip, plan.Rows.Single().State);
        Assert.Contains("text parameter", plan.Rows.Single().Note, StringComparison.Ordinal);
    }

    [Fact]
    public void Calculate_keeps_the_unit_and_writes_through_revit_parsing()
    {
        var plan = ParameterEditPlan.Create([Length(1, "3000 mm")],
            new ParameterEditRule { Operation = ParameterOperation.Calculate, Factor = 1.1, Decimals = 0 });

        var step = plan.Steps.Single();
        Assert.Equal("3300 mm", plan.Rows.Single().After);
        Assert.Equal(ParameterWriteKind.ValueString, step.Write.Kind);
        Assert.Null(step.Write.Real); // never fall back to a raw internal-units number
    }

    [Fact]
    public void Calculate_on_a_plain_integer_falls_back_to_the_whole_number()
    {
        var target = new ParameterTarget(1, "E1", ParameterStorage.Whole, "4", "4", false);

        var plan = ParameterEditPlan.Create([target], new ParameterEditRule { Operation = ParameterOperation.Calculate, Offset = 2 });

        Assert.Equal("6", plan.Rows.Single().After);
        Assert.Equal(6, plan.Steps.Single().Write.Whole);
    }

    [Fact]
    public void Copy_from_uses_the_source_value_and_skips_elements_without_it()
    {
        var plan = ParameterEditPlan.Create([Text(1, "", source: "L1"), Text(2, "")],
            new ParameterEditRule { Operation = ParameterOperation.CopyFrom, SourceParameter = "Level" });

        Assert.Equal("L1", plan.Rows[0].After);
        Assert.Equal(ChangeState.Skip, plan.Rows[1].State);
    }

    [Fact]
    public void Incomplete_rules_are_refused()
    {
        Assert.Throws<ArgumentException>(() => ParameterEditPlan.Create([], new ParameterEditRule { Operation = ParameterOperation.FindReplace }));
        Assert.Throws<ArgumentException>(() => ParameterEditPlan.Create([], new ParameterEditRule { Operation = ParameterOperation.Calculate }));
    }

    [Theory]
    [InlineData("3000 mm", 3000, " mm")]
    [InlineData("-12.5", -12.5, "")]
    [InlineData("1 200 mm", 1200, " mm")]
    public void Splits_number_and_unit(string display, double number, string unit)
    {
        Assert.True(ParameterEditPlan.TrySplitNumber(display, out var n, out var u));
        Assert.Equal(number, n);
        Assert.Equal(unit, u);
    }

    [Fact]
    public void Text_is_not_a_number() => Assert.False(ParameterEditPlan.TrySplitNumber("Yes", out _, out _));
}
