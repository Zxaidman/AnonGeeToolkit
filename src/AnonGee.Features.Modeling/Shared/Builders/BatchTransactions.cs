using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Absorbs the warnings a batch of elements raises, leaving errors alone.
/// </summary>
/// <remarks>
/// Placing several hundred bars raises a dialog per host otherwise, and a modeless tool that
/// stops on each one is unusable. Only warnings are deleted: an error is left for Revit to roll
/// the chunk back on, because suppressing it would write something invalid and call it a
/// success. This differs on purpose from the shared <c>WarningSwallower</c>, which also
/// resolves errors. Ported from <c>RebarWarningSwallower</c> in the RC Automation script.
/// </remarks>
public sealed class WarningOnlySwallower : IFailuresPreprocessor
{
    private readonly List<string> _deleted = [];

    /// <summary>The warnings deleted so far, in order.</summary>
    public IReadOnlyList<string> Deleted => _deleted;

    /// <inheritdoc />
    public FailureProcessingResult PreprocessFailures(FailuresAccessor failuresAccessor)
    {
        ArgumentNullException.ThrowIfNull(failuresAccessor);
        var deleted = false;
        foreach (var failure in failuresAccessor.GetFailureMessages())
        {
            if (failure.GetSeverity() == FailureSeverity.Warning)
            {
                _deleted.Add(failure.GetDescriptionText());
                failuresAccessor.DeleteWarning(failure);
                deleted = true;
            }
        }

        return deleted ? FailureProcessingResult.ProceedWithCommit : FailureProcessingResult.Continue;
    }
}

/// <summary>
/// The transaction shape every batch tool uses: chunk transactions that each fail on their
/// own, run inside <c>document.ChangeAsOne(...)</c> (AnonGee.Revit) so the user undoes the
/// whole run with one Ctrl+Z.
/// </summary>
/// <remarks>
/// A run of four hundred footings in one transaction loses everything to the last one's error;
/// one transaction each hands the user four hundred undo steps. Chunks inside an assimilated
/// group give both: a bad chunk rolls back alone, and the run is still one undo step.
/// </remarks>
public static class BatchTransactions
{
    /// <summary>How many items one chunk transaction holds by default.</summary>
    public const int DefaultChunkSize = 25;

    /// <summary>
    /// One chunk transaction with warnings swallowed. Returns null when it committed, else why it
    /// did not (it is rolled back). Never throws for a Revit failure inside the chunk.
    /// </summary>
    public static string? Chunk(Document document, string name, Action work)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(work);
        using var transaction = new Transaction(document, name);
        var options = transaction.GetFailureHandlingOptions();
        options.SetFailuresPreprocessor(new WarningOnlySwallower());
        transaction.SetFailureHandlingOptions(options);
        transaction.Start();
        try
        {
            work();
            var status = transaction.Commit();
            return status == TransactionStatus.Committed ? null : $"Revit did not commit \"{name}\" ({status})";
        }
        catch (Exception ex) when (ex is RevitException or InvalidOperationException or ArgumentException)
        {
            FileLog.Error($"Chunk \"{name}\" rolled back", ex);
            if (transaction.HasStarted() && !transaction.HasEnded())
            {
                transaction.RollBack();
            }

            return ex.Message;
        }
    }

    /// <summary>Splits <paramref name="items"/> into chunks of <paramref name="size"/>, with 1-based first and last positions.</summary>
    public static IEnumerable<(int First, int Last, IReadOnlyList<T> Items)> Chunks<T>(IReadOnlyList<T> items, int size = DefaultChunkSize)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentOutOfRangeException.ThrowIfLessThan(size, 1);
        for (var start = 0; start < items.Count; start += size)
        {
            var chunk = items.Skip(start).Take(size).ToList();
            yield return (start + 1, start + chunk.Count, chunk);
        }
    }
}
