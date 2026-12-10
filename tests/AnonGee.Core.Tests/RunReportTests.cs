using AnonGee.Core.Results;

namespace AnonGee.Core.Tests;

public sealed class RunReportTests
{
    [Fact]
    public void Failures_make_a_success_partial_and_are_capped_in_text()
    {
        var report = new RunReport("Unjoin") { Headline = "Unjoined 2 of 5 pairs." };
        report.Fact("Pairs", 5).Detail("Walls ↔ Floors");
        for (var i = 0; i < 3; i++)
        {
            report.Failure($"pair {i}");
        }

        Assert.Equal(RunOutcome.Partial, report.Outcome);
        var text = report.ToText(maxFailures: 2);
        Assert.Contains("Unjoined 2 of 5 pairs.", text, StringComparison.Ordinal);
        Assert.Contains("Pairs", text, StringComparison.Ordinal);
        Assert.Contains("Failures (3):", text, StringComparison.Ordinal);
        Assert.Contains("… and 1 more.", text, StringComparison.Ordinal);
        Assert.DoesNotContain("pair 2", text, StringComparison.Ordinal);
    }

    [Fact]
    public void Failed_outcome_is_not_downgraded() =>
        Assert.Equal(RunOutcome.Failed, new RunReport("X") { Outcome = RunOutcome.Failed }.Failure("boom").Outcome);
}
