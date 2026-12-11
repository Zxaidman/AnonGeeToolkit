using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Filters.Parameters;

namespace AnonGee.Core.Tests.Bulk;

public class ParameterEditPlanTests
{
    private static ElementFacts Facts(long id, string category = "Doors", string level = "L1", params (string Name, string Value)[] values) =>
        new(id, $"E{id}", category, level, values.ToDictionary(v => v.Name, v => v.Value, StringComparer.OrdinalIgnoreCase));

    private static ParameterTarget Text(long id, string value, bool readOnly = false, ElementFacts? facts = null) =>
        new(id, $"E{id}", ParameterStorage.Text, value, value, readOnly, facts);

    private static ParameterTarget Length(long id, string display, ElementFacts? facts = null) =>
        new(id, $"E{id}", ParameterStorage.Real, display, display, false, facts);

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
    public void A_text_formula_fills_in_values_and_skips_elements_without_them()
    {
        var plan = ParameterEditPlan.Create(
            [Text(1, "", facts: Facts(1, values: ("Mark", "D01"))), Text(2, "", facts: Facts(2))],
            new ParameterEditRule { Operation = ParameterOperation.Formula, Value = "{Mark}-{Level}" });

        Assert.Equal("D01-L1", plan.Rows[0].After);
        Assert.Equal(ChangeState.Skip, plan.Rows[1].State);
        Assert.Contains("Mark", plan.Rows[1].Note, StringComparison.Ordinal);
        Assert.Equal(["Mark", "Level"], new ParameterEditRule { Operation = ParameterOperation.Formula, Value = "{Mark}-{Level}" }.Reads);
    }

    [Fact]
    public void A_number_formula_does_the_maths_and_keeps_the_target_unit()
    {
        var plan = ParameterEditPlan.Create(
            [Length(1, "100 mm", Facts(1, values: [("Width", "600 mm"), ("Offset", "-5")]))],
            new ParameterEditRule { Operation = ParameterOperation.Formula, Value = "{Width} * 2 - {Offset}", Decimals = 0 });

        Assert.Equal("1205 mm", plan.Rows.Single().After);
        Assert.Equal(ParameterWriteKind.ValueString, plan.Steps.Single().Write.Kind);
    }

    [Fact]
    public void A_number_formula_refuses_text_and_bad_maths()
    {
        var text = ParameterEditPlan.Create([Length(1, "1 mm", Facts(1, values: ("Mark", "A")))],
            new ParameterEditRule { Operation = ParameterOperation.Formula, Value = "{Mark} + 1" });
        var bad = ParameterEditPlan.Create([Length(1, "1 mm", Facts(1))],
            new ParameterEditRule { Operation = ParameterOperation.Formula, Value = "2 +" });

        Assert.Contains("not a number", text.Rows.Single().Note, StringComparison.Ordinal);
        Assert.Equal(ChangeState.Skip, bad.Rows.Single().State);
        Assert.Empty(bad.Steps);
    }

    [Fact]
    public void A_sequence_counts_only_the_elements_it_writes()
    {
        var plan = ParameterEditPlan.Create(
            [Text(1, ""), Text(2, "", readOnly: true), Text(3, ""), Text(4, "")],
            new ParameterEditRule { Operation = ParameterOperation.Sequence, Value = "D-08", Step = 2 });

        Assert.Equal(["D-08", "", "D-10", "D-12"], plan.Rows.Select(r => r.After));
        Assert.Equal(3, plan.Steps.Count);
    }

    [Fact]
    public void Case_changes_text_and_refuses_numbers()
    {
        var plan = ParameterEditPlan.Create([Text(1, "door a"), Length(2, "3 mm")],
            new ParameterEditRule { Operation = ParameterOperation.Case, Case = TextCase.Title });

        Assert.Equal("Door A", plan.Rows[0].After);
        Assert.Equal(ChangeState.Skip, plan.Rows[1].State);
    }

    [Fact]
    public void Conditions_keep_only_matching_elements_with_all_or_any()
    {
        ParameterTarget[] targets =
        [
            Text(1, "a", facts: Facts(1, "Doors", "L1")),
            Text(2, "b", facts: Facts(2, "Doors", "L2")),
            Text(3, "c", facts: Facts(3, "Walls", "L1")),
        ];
        ElementCondition[] conditions =
        [
            new(ElementFacts.CategoryField, ConditionOperator.Equals, "doors"),
            new(ElementFacts.LevelField, ConditionOperator.Equals, "L1"),
        ];
        var rule = new ParameterEditRule { Value = "x" };

        Assert.Equal([1L], ParameterEditPlan.Create(targets, rule, conditions, matchAll: true).Matches);
        Assert.Equal([1L, 2L, 3L], ParameterEditPlan.Create(targets, rule, conditions, matchAll: false).Matches);
        Assert.Equal(3, ParameterEditPlan.Create(targets, rule).Rows.Count);
    }

    [Fact]
    public void Incomplete_rules_are_refused()
    {
        Assert.Throws<ArgumentException>(() => ParameterEditPlan.Create([], new ParameterEditRule { Operation = ParameterOperation.FindReplace }));
        Assert.Throws<ArgumentException>(() => ParameterEditPlan.Create([], new ParameterEditRule { Operation = ParameterOperation.Calculate }));
        Assert.Throws<ArgumentException>(() => ParameterEditPlan.Create([], new ParameterEditRule { Operation = ParameterOperation.Formula, Value = " " }));
        Assert.Throws<ArgumentException>(() => ParameterEditPlan.Create([], new ParameterEditRule { Operation = ParameterOperation.Sequence, Value = "1", Step = 0 }));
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
