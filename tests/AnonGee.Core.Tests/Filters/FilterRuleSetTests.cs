using AnonGee.Core.Filters;

namespace AnonGee.Core.Tests.Filters;

// Ported from tests/test_filterrules.py (RuleSetTests, ReorderTests, RemoveManyTests,
// GroupedTests, MergeTests).
public class FilterRuleSetTests
{
    private static (FilterRuleSet Set, FilterRule First, FilterRule Second) TwoRules()
    {
        var set = new FilterRuleSet();
        var first = set.Add(Make.Rule("First"));
        var second = set.Add(Make.Rule("Second"));
        return (set, first, second);
    }

    private static string Names(IEnumerable<FilterRule> rules) => string.Join(",", rules.Select(r => r.Name));

    [Fact]
    public void Add_appends_and_numbers_the_order()
    {
        var (set, _, _) = TwoRules();
        Assert.Equal("First,Second", Names(set));
        Assert.Equal([0, 1], set.Select(r => r.Order));
    }

    [Fact]
    public void Find_and_remove_by_id()
    {
        var (set, first, second) = TwoRules();
        Assert.Same(second, set.Find(second.Id));
        Assert.Null(set.Find("nope"));
        Assert.True(set.Remove(first.Id));
        Assert.Equal("Second", Names(set));
        Assert.Equal([0], set.Select(r => r.Order));
        Assert.False(set.Remove("nope"));
    }

    [Fact]
    public void Duplicate_makes_a_new_id_and_a_name_that_never_collides()
    {
        var (set, first, _) = TwoRules();
        var one = set.Duplicate(first.Id)!;
        var two = set.Duplicate(first.Id)!;
        Assert.NotEqual(first.Id, one.Id);
        Assert.NotEqual(first.Name, one.Name);
        Assert.NotEqual(one.Name, two.Name);
        Assert.Equal(4, set.Count);
    }

    [Fact]
    public void Move_reorders_renumbers_and_clamps()
    {
        var (set, first, second) = TwoRules();
        set.Move(second.Id, 0);
        Assert.Equal("Second,First", Names(set));
        Assert.Equal([0, 1], set.Select(r => r.Order));
        set.Move(second.Id, 99);
        Assert.Equal("First,Second", Names(set));
        _ = first;
    }

    [Fact]
    public void A_name_may_repeat_because_two_stores_may_both_hold_one()
    {
        var (set, _, _) = TwoRules();
        set.Add(Make.Rule("First"));
        Assert.Equal(3, set.Count);
    }

    [Fact]
    public void It_round_trips_through_json_and_skips_what_it_cannot_read()
    {
        var (set, first, second) = TwoRules();
        var text = FilterRuleJson.FileText(set, "test");
        var restored = FilterRuleJson.SetFromJson(FilterRuleJson.ParseObject(text)!["rules"]);
        Assert.Equal("First,Second", Names(restored));
        Assert.Equal([first.Id, second.Id], restored.Select(r => r.Id));

        var messy = System.Text.Json.Nodes.JsonNode.Parse("""[{"name":"ok","categories":["Walls"]},"this is not a rule",null]""");
        Assert.Single(FilterRuleJson.SetFromJson(messy));
    }

    [Fact]
    public void Loading_restores_the_saved_order_not_the_list_order()
    {
        var (set, _, _) = TwoRules();
        var list = new System.Text.Json.Nodes.JsonArray(set.Select(r => (System.Text.Json.Nodes.JsonNode?)FilterRuleJson.ToJson(r)).ToArray());
        list[0]!["order"] = 1;
        list[1]!["order"] = 0;
        Assert.Equal("Second,First", Names(FilterRuleJson.SetFromJson(list)));
    }

    private static (FilterRuleSet Set, Func<string, string[]> Pick, Func<string> Order) Five()
    {
        var set = new FilterRuleSet();
        var ids = "ABCDE".Select(c => set.Add(Make.Rule(c.ToString())).Id).ToList();
        return (set, names => names.Select(c => ids["ABCDE".IndexOf(c, StringComparison.Ordinal)]).ToArray(),
            () => string.Concat(set.Select(r => r.Name)));
    }

    [Theory]
    [InlineData("CD", MoveDestination.Up, "ACDBE")]
    [InlineData("BC", MoveDestination.Down, "ADBCE")]
    [InlineData("BD", MoveDestination.Up, "BADCE")]
    [InlineData("DB", MoveDestination.Top, "BDACE")]
    [InlineData("DB", MoveDestination.Bottom, "ACEBD")]
    [InlineData("AC", MoveDestination.Up, "ACBDE")]
    public void A_block_moves_keeping_its_own_order(string picked, MoveDestination where, string expected)
    {
        var (set, pick, order) = Five();
        Assert.True(set.Reorder(pick(picked), where));
        Assert.Equal(expected, order());
        Assert.Equal([0, 1, 2, 3, 4], set.Select(r => r.Order));
    }

    [Theory]
    [InlineData("AB", MoveDestination.Up)]
    [InlineData("DE", MoveDestination.Down)]
    [InlineData("ABCDE", MoveDestination.Up)]
    [InlineData("ABCDE", MoveDestination.Down)]
    [InlineData("ABCDE", MoveDestination.Top)]
    [InlineData("ABCDE", MoveDestination.Bottom)]
    [InlineData("", MoveDestination.Top)]
    public void A_block_that_cannot_move_does_not(string picked, MoveDestination where)
    {
        var (set, pick, order) = Five();
        Assert.False(set.Reorder(pick(picked), where));
        Assert.Equal("ABCDE", order());
    }

    [Fact]
    public void Ids_not_in_the_set_are_ignored_and_an_unknown_destination_changes_nothing()
    {
        var (set, pick, order) = Five();
        Assert.True(set.Reorder([.. pick("C"), "ghost"], MoveDestination.Up));
        Assert.Equal("ACBDE", order());
        Assert.False(set.Reorder(pick("B"), (MoveDestination)99));
    }

    [Fact]
    public void A_move_survives_a_round_trip_through_json()
    {
        var (set, pick, _) = Five();
        set.Reorder(pick("E"), MoveDestination.Top);
        var again = FilterRuleJson.SetFromJson(FilterRuleJson.ParseObject(FilterRuleJson.FileText(set, "t"))!["rules"]);
        Assert.Equal(Names(set), Names(again));
    }

    [Fact]
    public void Remove_many_reports_how_many_went_and_renumbers()
    {
        var set = new FilterRuleSet();
        var ids = "ABC".Select(c => set.Add(Make.Rule(c.ToString())).Id).ToList();
        Assert.Equal(0, set.RemoveMany([]));
        Assert.Equal([0, 1, 2], set.Select(r => r.Order));
        Assert.Equal(1, set.RemoveMany([ids[0], "ghost"]));
        Assert.Equal([0, 1], set.Select(r => r.Order));
        Assert.Equal(1, set.RemoveMany([ids[2]]));
        Assert.Equal("B", Names(set));
    }

    private static FilterRule Plain(string name, string source) =>
        new(name, ["Walls"], conditions: [new FilterCondition("P", "equals", "1")], source: source);

    [Fact]
    public void Identical_rules_in_two_stores_collapse_to_one_row()
    {
        var grouped = new FilterRuleSet([Plain("A", RuleSource.Machine), Plain("A", RuleSource.Shared)]).Grouped();
        Assert.Single(grouped);
        Assert.Equal([RuleSource.Machine, RuleSource.Shared], grouped[0].Copies.Select(r => r.Source));
    }

    [Fact]
    public void The_moment_they_differ_they_are_two_rules_again()
    {
        var theirs = Plain("A", RuleSource.Shared);
        theirs.Conditions = [new FilterCondition("P", "equals", "2")];
        Assert.Equal(2, new FilterRuleSet([Plain("A", RuleSource.Machine), theirs]).Grouped().Count);
        Assert.Equal(2, new FilterRuleSet([Plain("A", RuleSource.Machine), Plain("B", RuleSource.Shared)]).Grouped().Count);
        Assert.Single(new FilterRuleSet([Plain("Columns", RuleSource.Machine), Plain("  COLUMNS ", RuleSource.Shared)]).Grouped());
    }

    [Fact]
    public void Id_order_and_source_are_not_part_of_sameness_but_condition_order_is()
    {
        var one = Plain("A", RuleSource.Machine);
        var two = Plain("A", RuleSource.Shared);
        two.Id = "a-completely-different-id";
        two.Order = 99;
        Assert.Equal(one.Fingerprint(), two.Fingerprint());

        one.Conditions = [new FilterCondition("P", "equals", "1"), new FilterCondition("Q", "equals", "2")];
        two.Conditions = [.. one.Conditions.Reverse()];
        Assert.NotEqual(one.Fingerprint(), two.Fingerprint());
    }

    [Fact]
    public void Grouping_keeps_the_order_of_the_set() =>
        Assert.Equal(["A", "B"], new FilterRuleSet([Plain("A", RuleSource.Machine), Plain("B", RuleSource.Machine), Plain("A", RuleSource.Shared)])
            .Grouped().Select(g => g.Rule.Name));

    private static (FilterRuleSet Mine, FilterRuleSet Theirs) Pair() =>
        (new FilterRuleSet([Make.Rule("Columns"), Make.Rule("Beams")]), new FilterRuleSet([Make.Rule("Columns"), Make.Rule("Slabs")]));

    [Fact]
    public void Merging_replaces_nothing_and_counts_the_renames()
    {
        var (mine, theirs) = Pair();
        Assert.Equal((2, 1), mine.Merge(theirs));
        Assert.Equal("Columns,Beams,Columns (2),Slabs", Names(mine));
        Assert.Equal([0, 1, 2, 3], mine.Select(r => r.Order));
        mine.Merge(theirs);
        Assert.Equal("Columns,Beams,Columns (2),Slabs,Columns (3),Slabs (2)", Names(mine));
    }

    [Fact]
    public void Every_arriving_rule_gets_a_new_id_and_the_store_it_is_put_in()
    {
        var shared = Make.Rule("Shared");
        var mine = new FilterRuleSet([shared]);
        mine.Merge([FilterRuleJson.RuleFromJson(FilterRuleJson.ToJson(shared))], RuleSource.Project);
        Assert.Equal(2, mine.Select(r => r.Id).Distinct().Count());
        Assert.Equal(RuleSource.Project, mine[1].Source);
    }

    [Fact]
    public void A_clash_is_judged_revits_way_and_numbered_in_brackets()
    {
        var mine = new FilterRuleSet([Make.Rule("Columns")]);
        mine.Merge([Make.Rule("  COLUMNS ")]);
        Assert.NotEqual(FilterNames.Key(mine[0].Name), FilterNames.Key(mine[1].Name));

        var phase = new FilterRuleSet([Make.Rule("Phase")]);
        phase.Merge([Make.Rule("Phase")]);
        Assert.Equal("Phase,Phase (2)", Names(phase));
    }

    [Fact]
    public void Merging_nothing_changes_nothing()
    {
        var (mine, _) = Pair();
        Assert.Equal((0, 0), mine.Merge(new FilterRuleSet()));
        Assert.Equal("Columns,Beams", Names(mine));
    }
}
