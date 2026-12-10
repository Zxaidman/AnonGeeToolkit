using AnonGee.Core.Filters;

namespace AnonGee.Core.Tests.Filters;

internal static class Make
{
    public static FilterCondition Condition(string parameter = "Area", string op = "greater", object? value = null, string unit = "m2", bool filterable = true) =>
        new(parameter, op, value ?? 100.0, unit, filterable);

    public static FilterRule Rule(
        string name = "Gypsum walls over 100 m2",
        string[]? categories = null,
        string? family = "Basic Wall",
        string? typeName = "100mm Gypsum Wall",
        string match = MatchMode.All,
        FilterCondition[]? conditions = null,
        string source = "") =>
        new(name, categories ?? ["Walls"], family, typeName, match, conditions ?? [Condition()], source: source);

    public static Dictionary<string, object?> Values(params (string Key, object? Value)[] pairs) =>
        pairs.ToDictionary(p => p.Key, p => p.Value);

    public static string Json(FilterRule rule) => FilterRuleJson.ToJson(rule).ToJsonString();
}

// Ported from tests/test_filterrules.py (ConditionTests, RuleTests, RuleCascadeTests,
// ConditionParameterTests, SelectTests, RuleValidationTests).
public class FilterRuleTests
{
    [Fact]
    public void A_condition_matches_a_value_in_the_units_it_was_written_in()
    {
        // 100 m2 is 1076.39 sq ft internally. 1200 sq ft is over it.
        Assert.True(Make.Condition().Matches(1200.0));
        Assert.False(Make.Condition().Matches(900.0));
    }

    [Fact]
    public void A_text_condition_needs_no_unit() =>
        Assert.True(Make.Condition("Comments", "contains", "hold", "").Matches("On hold"));

    [Fact]
    public void A_valueless_operator_ignores_the_value() =>
        Assert.True(new FilterCondition("Area", "is_empty", null, "").Matches(null));

    [Fact]
    public void An_unknown_unit_makes_the_condition_never_match_instead_of_throwing()
    {
        var condition = Make.Condition(unit: "furlongs");
        Assert.False(condition.Matches(1200.0));
        Assert.NotEmpty(condition.Problems());
    }

    [Fact]
    public void A_condition_round_trips_through_json_with_its_filterable_flag()
    {
        var rule = Make.Rule(conditions: [Make.Condition(filterable: false)]);
        var back = FilterRuleJson.RuleFromJson(FilterRuleJson.ToJson(rule));
        Assert.Equal(Make.Json(rule), Make.Json(back));
        Assert.False(back.Conditions[0].Filterable);
    }

    [Fact]
    public void Unknown_and_missing_keys_in_the_file_are_tolerated()
    {
        var data = FilterRuleJson.ToJson(Make.Rule());
        data["conditions"]![0]!["invented_by_a_later_build"] = 42;
        Assert.Equal("Area", FilterRuleJson.RuleFromJson(data).Conditions[0].Parameter);

        var empty = FilterRuleJson.RuleFromJson(System.Text.Json.Nodes.JsonNode.Parse("""{"conditions":[{}]}"""));
        Assert.Equal("equals", empty.Conditions[0].Operator);
    }

    [Fact]
    public void A_rule_round_trips_and_family_type_and_conditions_are_optional()
    {
        var full = Make.Rule();
        Assert.Equal(Make.Json(full), Make.Json(FilterRuleJson.RuleFromJson(FilterRuleJson.ToJson(full))));
        Assert.Null(FilterRuleJson.RuleFromJson(FilterRuleJson.ToJson(Make.Rule(family: null, typeName: null))).Family);
        Assert.Empty(FilterRuleJson.RuleFromJson(FilterRuleJson.ToJson(Make.Rule(conditions: []))).Conditions);
    }

    [Fact]
    public void A_between_pair_round_trips_as_a_list()
    {
        var rule = Make.Rule(conditions: [Make.Condition(op: "between", value: new object?[] { "100", "200" })]);
        var back = FilterRuleJson.RuleFromJson(FilterRuleJson.ToJson(rule));
        Assert.Empty(back.Problems());
        Assert.True(back.Conditions[0].Matches(1500.0));
    }

    [Fact]
    public void Ids_are_minted_unique_and_survive_a_rename()
    {
        var ids = Enumerable.Range(0, 50).Select(_ => Make.Rule().Id).ToHashSet();
        Assert.Equal(50, ids.Count);
        var rule = Make.Rule();
        var before = rule.Id;
        rule.Name = "Something else";
        Assert.Equal(before, rule.Id);
    }

    [Fact]
    public void Match_defaults_to_all_and_an_unrecognised_one_falls_back_to_all()
    {
        Assert.Equal(MatchMode.All, Make.Rule().Match);
        Assert.Equal(MatchMode.All, FilterRuleJson.RuleFromJson(System.Text.Json.Nodes.JsonNode.Parse("""{"match":"sideways"}""")).Match);
    }

    [Fact]
    public void All_means_every_condition_and_any_means_at_least_one()
    {
        var all = Make.Rule(match: MatchMode.All, conditions: [Make.Condition(op: "greater", value: 100.0), Make.Condition(op: "less", value: 200.0)]);
        Assert.True(all.MatchesValues(Make.Values(("Area", 1500.0))));
        Assert.False(all.MatchesValues(Make.Values(("Area", 3000.0))));
        var any = Make.Rule(match: MatchMode.Any, conditions: [Make.Condition(op: "greater", value: 1000.0), Make.Condition(op: "less", value: 200.0)]);
        Assert.True(any.MatchesValues(Make.Values(("Area", 1500.0))));
    }

    [Fact]
    public void No_conditions_match_everything_and_a_missing_parameter_is_no_match()
    {
        Assert.True(Make.Rule(conditions: []).MatchesValues(Make.Values()));
        Assert.False(Make.Rule().MatchesValues(Make.Values()));
    }

    [Fact]
    public void Source_is_not_written_to_the_file()
    {
        var rule = Make.Rule(source: RuleSource.Project);
        Assert.False(FilterRuleJson.ToJson(rule).ContainsKey("source"));
    }

    [Fact]
    public void The_cascade_must_agree_and_is_matched_revits_way()
    {
        var rule = Make.Rule();
        var big = Make.Values(("Area", 1500.0));
        Assert.True(rule.MatchesElement("Basic Wall", "100mm Gypsum Wall", big));
        Assert.False(rule.MatchesElement("Curtain Wall", "100mm Gypsum Wall", big));
        Assert.False(rule.MatchesElement("Basic Wall", "200mm Blockwork", big));
        Assert.False(rule.MatchesElement("Basic Wall", "100mm Gypsum Wall", Make.Values(("Area", 500.0))));
        Assert.True(rule.MatchesElement("BASIC  WALL", "  100mm gypsum wall ", big));
        Assert.False(rule.MatchesElement(null, null, big));
    }

    [Fact]
    public void No_family_on_the_rule_means_any_family_and_all_the_walls_is_a_rule()
    {
        Assert.True(Make.Rule(family: null, typeName: null).MatchesElement("Curtain Wall", "Anything", Make.Values(("Area", 1500.0))));
        Assert.True(Make.Rule(family: null, typeName: null, conditions: []).MatchesElement("Basic Wall", "Anything", Make.Values()));
    }

    [Fact]
    public void Only_the_parameters_the_conditions_name_are_read_once_each_in_order()
    {
        Assert.Equal(["Area", "Comments"], Make.Rule(conditions: [Make.Condition("Area"), Make.Condition("Comments", "contains", "x", "")]).ConditionParameters());
        Assert.Equal(["Area"], Make.Rule(conditions: [Make.Condition(op: "greater"), Make.Condition(op: "less")]).ConditionParameters());
        Assert.Equal(["Z", "A"], Make.Rule(conditions: [Make.Condition("Z"), Make.Condition("A")]).ConditionParameters());
        Assert.Empty(Make.Rule(conditions: []).ConditionParameters());
    }

    private static List<ElementRow> Rows() =>
    [
        new(101, "Basic Wall", "100mm Gypsum Wall", Make.Values(("Area", 1500.0))),
        new(102, "Basic Wall", "100mm Gypsum Wall", Make.Values(("Area", 500.0))),
        new(103, "Basic Wall", "200mm Blockwork", Make.Values(("Area", 1500.0))),
        new(104, "Curtain Wall", "Storefront", Make.Values(("Area", 1500.0))),
        new(105, "Basic Wall", "100mm Gypsum Wall", Make.Values()),
    ];

    [Fact]
    public void Select_returns_only_the_matching_ids_in_the_order_given()
    {
        Assert.Equal([101L], ElementRow.Select(Rows(), Make.Rule()));
        Assert.Equal([101L, 102, 103, 104, 105], ElementRow.Select(Rows(), Make.Rule(family: null, typeName: null, conditions: [])));
        Assert.Empty(ElementRow.Select(Rows(), Make.Rule(typeName: "A type this model has never heard of")));
    }

    [Fact]
    public void A_good_rule_has_no_problems() => Assert.Empty(Make.Rule().Problems());

    [Fact]
    public void Rule_problems_are_found()
    {
        Assert.NotEmpty(Make.Rule(name: "   ").Problems());
        Assert.NotEmpty(Make.Rule(categories: []).Problems());
        Assert.NotEmpty(Make.Rule(conditions: [Make.Condition(parameter: "")]).Problems());
        Assert.NotEmpty(Make.Rule(conditions: [Make.Condition(op: "sideways")]).Problems());
        Assert.NotEmpty(Make.Rule(conditions: [Make.Condition(op: "between", value: 100.0)]).Problems());
        Assert.Empty(Make.Rule(conditions: [Make.Condition(op: "between", value: new object?[] { 100.0, 200.0 })]).Problems());
        Assert.NotEmpty(Make.Rule(conditions: [Make.Condition(op: "greater", value: "wall", unit: "")]).Problems());
        Assert.All(Make.Rule(name: "  ", categories: []).Problems(), p => Assert.False(string.IsNullOrWhiteSpace(p)));
    }

    [Fact]
    public void The_summary_reads_the_cascade()
    {
        Assert.Equal("Walls > Basic Wall > 100mm Gypsum Wall > Area is greater than 100.0 m2", Make.Rule().Summary());
        Assert.Equal("no category", Make.Rule(categories: [], family: null, typeName: null, conditions: []).Summary());
    }
}
