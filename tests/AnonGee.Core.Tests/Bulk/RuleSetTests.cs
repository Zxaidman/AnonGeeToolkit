using AnonGee.Core.Bulk;

namespace AnonGee.Core.Tests.Bulk;

public class RuleSetTests
{
    private static ElementFacts Wall(long id, string level, string mark = "") =>
        new(id, $"Wall {id}", "Walls", level, new Dictionary<string, string> { ["Mark"] = mark, ["Height"] = "3000 mm" });

    [Theory]
    [InlineData(ConditionOperator.Equals, "walls", true)]
    [InlineData(ConditionOperator.NotEquals, "Walls", false)]
    [InlineData(ConditionOperator.Contains, "all", true)]
    [InlineData(ConditionOperator.StartsWith, "Wa", true)]
    [InlineData(ConditionOperator.EndsWith, "x", false)]
    public void Text_operators_ignore_case(ConditionOperator op, string value, bool expected) =>
        Assert.Equal(expected, new ElementCondition(ElementFacts.CategoryField, op, value).Matches(Wall(1, "L1")));

    [Fact]
    public void Numbers_compare_by_their_leading_value()
    {
        Assert.True(new ElementCondition("Height", ConditionOperator.GreaterThan, "2500").Matches(Wall(1, "L1")));
        Assert.False(new ElementCondition("Height", ConditionOperator.LessThan, "2500").Matches(Wall(1, "L1")));
        Assert.False(new ElementCondition("Height", ConditionOperator.LessThan, "tall").Matches(Wall(1, "L1")));
    }

    [Fact]
    public void Missing_parameter_only_matches_empty_and_not_equals()
    {
        var facts = Wall(1, "L1");

        Assert.True(new ElementCondition("Comments", ConditionOperator.IsEmpty).Matches(facts));
        Assert.True(new ElementCondition("Comments", ConditionOperator.NotEquals, "x").Matches(facts));
        Assert.False(new ElementCondition("Comments", ConditionOperator.Contains, "").Matches(facts));
        Assert.False(new ElementCondition("Comments", ConditionOperator.HasValue).Matches(facts));
    }

    [Fact]
    public void First_matching_rule_wins_and_unmatched_elements_are_left_out()
    {
        var rules = new List<BulkRule<string>>
        {
            new([new ElementCondition(ElementFacts.LevelField, ConditionOperator.Equals, "L1")], "ws-1", "Level 1"),
            new([new ElementCondition(ElementFacts.CategoryField, ConditionOperator.Equals, "Walls")], "ws-walls", "Walls"),
        };
        var facts = new[] { Wall(1, "L1"), Wall(2, "L2"), new ElementFacts(3, "Door", "Doors", "L3", new Dictionary<string, string>()) };

        var matches = RuleSet.Match(facts, rules);

        Assert.Equal(2, matches.Count);
        Assert.Equal(("ws-1", 0), (matches[0].Rule.Target, matches[0].RuleIndex));
        Assert.Equal(("ws-walls", 1), (matches[1].Rule.Target, matches[1].RuleIndex));
    }

    [Fact]
    public void A_rule_without_conditions_matches_everything()
    {
        var rule = new BulkRule<int>([], 7, "Seven");

        Assert.True(rule.Matches(Wall(1, "L1")));
        Assert.Equal("Every element → Seven", rule.Describe());
    }

    [Fact]
    public void Preview_marks_elements_already_on_target_as_unchanged()
    {
        var rules = new List<BulkRule<string>> { new([], "x", "Structure") };
        var matches = RuleSet.Match([Wall(1, "L1"), Wall(2, "L1")], rules);

        var rows = RuleSet.Preview(matches, f => f.Id == 1 ? "structure" : "Shared Levels and Grids");

        Assert.Equal(ChangeState.Unchanged, rows[0].State);
        Assert.Equal(ChangeState.Change, rows[1].State);
        Assert.Equal("Rule 1", rows[1].Note);
    }

    [Fact]
    public void Preview_can_decide_unchanged_itself_and_lists_unmatched_elements_as_skipped()
    {
        var rules = new List<BulkRule<int>> { new([new ElementCondition(ElementFacts.LevelField, ConditionOperator.Equals, "L1")], 5, "Fire") };
        var elements = new[] { Wall(1, "L1"), Wall(2, "L2"), Wall(3, "L1") };
        var matches = RuleSet.Match(elements, rules);

        var rows = RuleSet.Preview(matches, _ => "Fire, Smoke", m => m.Facts.Id == 1);
        var skipped = RuleSet.Unmatched(elements, matches, _ => "now");

        Assert.Equal([ChangeState.Unchanged, ChangeState.Change], rows.Select(r => r.State));
        Assert.Equal((2L, ChangeState.Skip, "No rule matches"), (skipped.Single().Id, skipped.Single().State, skipped.Single().Note));
    }
}
