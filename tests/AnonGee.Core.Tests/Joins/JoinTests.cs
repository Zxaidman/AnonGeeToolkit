using AnonGee.Core.Joins;
using AnonGee.Core.Results;

namespace AnonGee.Core.Tests.Joins;

public sealed class ElementPairTests
{
    [Fact]
    public void Order_of_ids_does_not_matter()
    {
        Assert.Equal(new ElementPair(5, 2), new ElementPair(2, 5));
        Assert.Equal(2, new ElementPair(5, 2).Low);
        Assert.True(new ElementPair(5, 2).Contains(5));
        Assert.Equal("2 <-> 5", new ElementPair(5, 2).ToString());
    }

    [Fact]
    public void Failure_line_matches_the_report_format()
    {
        Assert.Equal("10 <-> 20   (not joined)", new PairFailure(10, 20, "not joined").ToString());
    }
}

public sealed class UnjoinPlanTests
{
    [Fact]
    public void Groups_pairs_by_joined_category_sorted_by_name_ignoring_case()
    {
        var plan = new UnjoinPlan();
        plan.Add(1, 10, 200, "walls");
        plan.Add(1, 11, 100, "Floors");
        plan.Add(2, 11, 100, "Floors");

        var categories = plan.Categories;

        Assert.Equal(["Floors (2 joins)", "walls (1 join)"], categories.Select(c => c.Label));
    }

    [Fact]
    public void A_pair_seen_from_both_sides_is_unjoined_once()
    {
        // Elements 1 (wall) and 2 (floor) are both selected and joined to each other.
        var plan = new UnjoinPlan();
        plan.Add(1, 2, 100, "Floors");
        plan.Add(2, 1, 200, "Walls");

        Assert.Single(plan.PairsFor([100, 200]));
        Assert.Equal(2, plan.Categories.Count);
    }

    [Fact]
    public void Elements_without_category_get_a_readable_name()
    {
        var plan = new UnjoinPlan();
        plan.Add(1, 2, UnjoinPlan.NoCategoryKey, string.Empty);

        Assert.Equal("(No category) (1 join)", plan.Categories[0].Label);
        Assert.False(plan.IsEmpty);
        Assert.Empty(plan.PairsFor([999]));
    }

    [Fact]
    public void Outcome_report_lists_categories_times_and_failures()
    {
        var outcome = new UnjoinOutcome(1, 2, ["Floors", "Walls"], TimeSpan.FromSeconds(0.2), TimeSpan.FromSeconds(1.5),
            [new PairFailure(1, 2, "boom")]);

        var report = outcome.ToReport("Unjoin by Category");

        Assert.Equal("Unjoined 1 of 2 joins.", report.Headline);
        Assert.Equal(RunOutcome.Partial, report.Outcome);
        Assert.Contains(("Categories", "Floors, Walls"), report.Facts);
        Assert.Equal(["1 <-> 2   (boom)"], report.Failures);
    }

    [Fact]
    public void Outcome_with_nothing_done_is_a_failure()
    {
        var outcome = new UnjoinOutcome(0, 3, ["Floors"], TimeSpan.Zero, TimeSpan.Zero, [new PairFailure(1, 2, "x")]);

        Assert.Equal(RunOutcome.Failed, outcome.ToReport("Unjoin").Outcome);
    }
}

public sealed class JoinPriorityOrderTests
{
    [Fact]
    public void Saved_order_is_kept_for_present_categories_and_new_ones_go_last_sorted()
    {
        var order = JoinPriorityOrder.Initial(["Walls", "Roofs", "Floors"], ["Floors", "Columns", "Walls", "Beams"]);

        Assert.Equal(["Walls", "Floors", "Beams", "Columns"], order);
    }

    [Fact]
    public void No_saved_order_sorts_everything()
    {
        Assert.Equal(["Floors", "Walls"], JoinPriorityOrder.Initial(null, ["Walls", "Floors"]));
    }

    [Fact]
    public void Additions_are_only_the_missing_overlap_categories_sorted()
    {
        Assert.Equal(["Columns", "Roofs"], JoinPriorityOrder.Additions(["Walls", "Floors"], ["Roofs", "Walls", "Columns", "Roofs"]));
    }

    [Fact]
    public void Higher_category_cuts()
    {
        var ranks = JoinPriorityOrder.Ranks(["Columns", "Walls", "Floors"]);

        Assert.Equal(CutSide.FirstCuts, JoinPriorityOrder.Cutter(ranks, "Columns", "Floors"));
        Assert.Equal(CutSide.SecondCuts, JoinPriorityOrder.Cutter(ranks, "Floors", "Walls"));
        Assert.Null(JoinPriorityOrder.Cutter(ranks, "Floors", "Roofs"));
    }

    [Fact]
    public void Outcome_report_shows_only_what_ran()
    {
        var outcome = new JoinPriorityOutcome { Switched = 3, AlreadyCorrect = 2, SameCategory = 1, Refresh = true, Refreshed = 1, RefreshCandidates = 2 };
        outcome.Failures.Add(new PairFailure(1, 2, "REJOIN FAILED, join lost: x"));

        var report = outcome.ToReport("Join Priority");

        Assert.Equal("Join order: switched 3, already correct 2.", report.Headline);
        Assert.Contains(report.Facts, f => f.Label == "Same-category joins skipped");
        Assert.Contains(report.Facts, f => f.Label == "Refreshed (unjoin + rejoin)" && f.Value == "1 of 2 edge-met join(s)");
        Assert.DoesNotContain(report.Facts, f => f.Label == "Auto-joined" || f.Label == "Detect");
        Assert.Equal(RunOutcome.Partial, report.Outcome);
    }

    [Fact]
    public void Outcome_with_no_joins_is_nothing_to_do()
    {
        Assert.Equal(RunOutcome.NothingToDo, new JoinPriorityOutcome().ToReport("Join Priority").Outcome);
    }
}
