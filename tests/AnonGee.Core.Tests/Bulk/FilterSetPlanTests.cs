using AnonGee.Core.Bulk;
using AnonGee.Core.Bulk.Filters;

namespace AnonGee.Core.Tests.Bulk;

public sealed class FilterSetPlanTests
{
    [Fact]
    public void Add_appends_only_the_missing_filters()
    {
        var step = FilterSetPlan.For(new FilterHolder(1, [10, 20]), [20, 30, 40], FilterSetAction.Add, false);

        Assert.Equal(ChangeState.Change, step.State);
        Assert.Equal([30L, 40L], step.Add);
        Assert.Equal([10L, 20L, 30L, 40L], step.After);
    }

    [Fact]
    public void Remove_takes_off_only_the_filters_it_has()
    {
        var step = FilterSetPlan.For(new FilterHolder(1, [10, 20, 30]), [20, 99], FilterSetAction.Remove, false);

        Assert.Equal([20L], step.Remove);
        Assert.Equal([10L, 30L], step.After);
    }

    [Fact]
    public void Nothing_to_do_is_unchanged()
    {
        Assert.Equal(ChangeState.Unchanged, FilterSetPlan.For(new FilterHolder(1, [10]), [10], FilterSetAction.Add, false).State);
        Assert.Equal(ChangeState.Unchanged, FilterSetPlan.For(new FilterHolder(1, [10]), [20], FilterSetAction.Remove, false).State);
    }

    [Fact]
    public void A_view_whose_template_controls_filters_is_skipped_unless_a_fix_is_chosen()
    {
        var holder = new FilterHolder(1, [], "A-Plan");

        var skipped = FilterSetPlan.For(holder, [10], FilterSetAction.Add, false);
        Assert.Equal(ChangeState.Skip, skipped.State);
        Assert.Contains("A-Plan", skipped.Note, StringComparison.Ordinal);

        Assert.Equal(ChangeState.Change, FilterSetPlan.For(holder, [10], FilterSetAction.Add, true).State);
    }
}
