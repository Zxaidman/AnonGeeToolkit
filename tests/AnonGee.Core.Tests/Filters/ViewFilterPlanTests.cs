using AnonGee.Core.Filters;

namespace AnonGee.Core.Tests.Filters;

// Ported from tests/test_filterrules.py (ConvertibleTests, RuleValueTests, MatchGapTests).
public class ViewFilterPlanTests
{
    [Fact]
    public void Family_and_type_become_the_first_conditions()
    {
        var expanded = ViewFilterPlan.Expand(Make.Rule());
        Assert.Null(expanded.Family);
        Assert.Null(expanded.TypeName);
        Assert.Equal([ViewFilterPlan.FamilyParameter, ViewFilterPlan.TypeParameter, "Area"], expanded.Conditions.Select(c => c.Parameter));
        var plain = Make.Rule(family: null, typeName: null);
        Assert.Same(plain, ViewFilterPlan.Expand(plain));
    }

    [Fact]
    public void An_ordinary_rule_converts() =>
        Assert.Empty(ViewFilterPlan.Refusals(Make.Rule(), [ViewFilterPlan.FamilyParameter, ViewFilterPlan.TypeParameter, "Area"]));

    [Fact]
    public void Every_reason_is_collected()
    {
        var rule = Make.Rule(categories: [], conditions: [Make.Condition(op: "between", value: new object?[] { 1.0, 2.0 }), Make.Condition("Mark", "equals", "A", "")]);
        var reasons = ViewFilterPlan.Refusals(rule, [ViewFilterPlan.FamilyParameter, ViewFilterPlan.TypeParameter]);
        Assert.Equal(3, reasons.Count);
        Assert.Contains(reasons, r => r.Contains("has none", StringComparison.Ordinal));
        Assert.Contains(reasons, r => r.Contains("'is between'", StringComparison.Ordinal));
        Assert.Contains(reasons, r => r.Contains("'Mark'", StringComparison.Ordinal));
    }

    [Fact]
    public void Missing_family_name_is_explained_as_narrowing()
    {
        var reasons = ViewFilterPlan.Refusals(Make.Rule(), ["Area"]);
        Assert.All(reasons, r => Assert.Contains("narrowing", r, StringComparison.Ordinal));
        Assert.Equal(2, reasons.Count);
    }

    [Fact]
    public void Values_become_what_revit_stores()
    {
        Assert.Equal(RuleValueKind.Number, ViewFilterPlan.ValueFor(Make.Condition()).Kind);
        Assert.Equal(100.0 * 10.7639104, ViewFilterPlan.ValueFor(Make.Condition()).Number, 3);
        Assert.Equal(new RuleValue(RuleValueKind.Text, "On hold", 0), ViewFilterPlan.ValueFor(Make.Condition("Comments", "contains", "On hold", "")));
        Assert.Equal(RuleValueKind.None, ViewFilterPlan.ValueFor(new FilterCondition("Comments", "is_empty", null, "")).Kind);
        Assert.Equal(12.0, ViewFilterPlan.ValueFor(Make.Condition("Count", "equals", "12", "")).Number);
    }

    [Fact]
    public void A_value_that_cannot_be_read_in_its_unit_throws() =>
        Assert.Throws<FormatException>(() => ViewFilterPlan.ValueFor(Make.Condition(value: "lots")));

    [Fact]
    public void The_filter_name_carries_the_prefix_and_a_typed_name_implies_one()
    {
        var rule = Make.Rule("Big walls");
        Assert.Equal("AnonGee - Big walls", ViewFilterPlan.FilterName(rule));
        Assert.Equal("Big walls", ViewFilterPlan.FilterName(rule, string.Empty));
        Assert.Equal("ACME_", ViewFilterPlan.PrefixOf("ACME_Big walls", rule));
        Assert.Null(ViewFilterPlan.PrefixOf("Something else", rule));
        Assert.Equal("AnonGee - unnamed rule", ViewFilterPlan.FilterName(Make.Rule("  ")));
    }

    [Fact]
    public void The_plan_lists_name_categories_and_conditions()
    {
        var lines = ViewFilterPlan.Plan(Make.Rule("Big walls"));
        Assert.Equal("Name: AnonGee - Big walls", lines[0]);
        Assert.Equal("Categories: Walls", lines[1]);
        Assert.Equal("Rules (ALL of):", lines[2]);
        Assert.Equal("    Area is greater than 100.0 m2", lines[^1]);
        Assert.Contains("match everything", ViewFilterPlan.Plan(Make.Rule(family: null, typeName: null, conditions: []))[^1], StringComparison.Ordinal);
    }

    [Fact]
    public void The_gap_is_explained_only_when_the_model_holds_more()
    {
        Assert.Equal(string.Empty, MatchGap.Describe(5, 5));
        Assert.Equal(string.Empty, MatchGap.Describe(5, null));
        Assert.StartsWith("3 more element(s)", MatchGap.Describe(5, 8), StringComparison.Ordinal);
        Assert.Equal("5 matched", MatchGap.CountLabel(5, 5, "matched"));
        Assert.Equal("5 matched, 8 in the model", MatchGap.CountLabel(5, 8, "matched"));
    }
}
