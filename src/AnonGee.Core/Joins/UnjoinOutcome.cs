using AnonGee.Core.Results;
using AnonGee.Core.Text;

namespace AnonGee.Core.Joins;

/// <summary>What an Unjoin by Category run did.</summary>
/// <param name="Done">Pairs unjoined.</param>
/// <param name="Total">Pairs attempted.</param>
/// <param name="Categories">Names of the chosen categories.</param>
/// <param name="Scan">Time spent finding joins.</param>
/// <param name="Unjoin">Time spent unjoining.</param>
/// <param name="Failures">Pairs Revit refused to unjoin.</param>
/// <param name="Warnings">Revit warnings swallowed during the transaction.</param>
public sealed record UnjoinOutcome(
    int Done,
    int Total,
    IReadOnlyList<string> Categories,
    TimeSpan Scan,
    TimeSpan Unjoin,
    IReadOnlyList<PairFailure> Failures,
    int Warnings = 0)
{
    /// <summary>The result dialog content.</summary>
    public RunReport ToReport(string title)
    {
        var report = new RunReport(title)
        {
            Headline = $"Unjoined {Done} of {Plural.Of(Total, "join")}.",
            Outcome = Done == 0 && Total > 0 ? RunOutcome.Failed : RunOutcome.Success,
        };
        report.Fact("Categories", string.Join(", ", Categories))
            .Fact("Scan", Scan)
            .Fact("Unjoin", Unjoin);
        if (Warnings > 0)
        {
            report.Fact("Revit warnings dismissed", Warnings);
        }

        foreach (var failure in Failures)
        {
            report.Failure(failure.ToString());
        }

        return report;
    }
}
