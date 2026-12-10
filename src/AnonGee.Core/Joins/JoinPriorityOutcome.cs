using AnonGee.Core.Results;

namespace AnonGee.Core.Joins;

/// <summary>What a Join Priority run did.</summary>
public sealed class JoinPriorityOutcome
{
    /// <summary>Joins whose order was switched.</summary>
    public int Switched { get; set; }

    /// <summary>Joins already in the right order.</summary>
    public int AlreadyCorrect { get; set; }

    /// <summary>Joins between two elements of the same category (left untouched).</summary>
    public int SameCategory { get; set; }

    /// <summary>Joins where an element has no category (left untouched).</summary>
    public int Unranked { get; set; }

    /// <summary>Whether auto-join ran.</summary>
    public bool AutoJoin { get; set; }

    /// <summary>New joins made between overlapping elements.</summary>
    public int Joined { get; set; }

    /// <summary>Overlapping pairs found.</summary>
    public int JoinCandidates { get; set; }

    /// <summary>Whether edge-to-edge joins were refreshed.</summary>
    public bool Refresh { get; set; }

    /// <summary>Edge-met joins unjoined and rejoined.</summary>
    public int Refreshed { get; set; }

    /// <summary>Edge-met joins found.</summary>
    public int RefreshCandidates { get; set; }

    /// <summary>Time to read the joins.</summary>
    public TimeSpan Scan { get; set; }

    /// <summary>Time to find overlapping elements (auto-join only).</summary>
    public TimeSpan Detect { get; set; }

    /// <summary>Time to find edge-met joins (refresh only).</summary>
    public TimeSpan Check { get; set; }

    /// <summary>Time to apply every change.</summary>
    public TimeSpan Apply { get; set; }

    /// <summary>Revit warnings dismissed while applying.</summary>
    public int Warnings { get; set; }

    /// <summary>Pairs a refresh, a join or a switch failed on, in that order.</summary>
    public List<PairFailure> Failures { get; } = [];

    /// <summary>The result dialog content, with the same lines the pyRevit tool printed.</summary>
    public RunReport ToReport(string title)
    {
        var report = new RunReport(title)
        {
            Headline = $"Join order: switched {Switched}, already correct {AlreadyCorrect}.",
            Outcome = Switched + AlreadyCorrect + Joined + Refreshed == 0 && Failures.Count == 0 ? RunOutcome.NothingToDo : RunOutcome.Success,
        };
        if (SameCategory > 0)
        {
            report.Fact("Same-category joins skipped", SameCategory);
        }

        if (Unranked > 0)
        {
            report.Fact("Pairs without category skipped", Unranked);
        }

        if (AutoJoin)
        {
            report.Fact("Auto-joined", $"{Joined} of {JoinCandidates} overlapping pair(s)");
        }

        if (Refresh)
        {
            report.Fact("Refreshed (unjoin + rejoin)", $"{Refreshed} of {RefreshCandidates} edge-met join(s)");
        }

        if (Warnings > 0)
        {
            report.Fact("Revit warnings dismissed", Warnings);
        }

        report.Fact("Scan", Scan);
        if (AutoJoin)
        {
            report.Fact("Detect", Detect);
        }

        if (Refresh)
        {
            report.Fact("Check", Check);
        }

        report.Fact("Apply", Apply);
        foreach (var failure in Failures)
        {
            report.Failure(failure.ToString());
        }

        return report;
    }
}
