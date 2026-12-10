using AnonGee.Core.Bulk.Numbering;
using AnonGee.Core.Results;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.Renumber;

/// <summary>Model access of Bulk Renumber; the view model never touches the Revit API.</summary>
public interface IRenumberRepository
{
    /// <summary>
    /// Every element of <paramref name="kind"/> with its number now and its position (for the
    /// position orders), sorted by number.
    /// </summary>
    Task<BulkLoad<NumberedItem>> LoadAsync(string kind);

    /// <summary>
    /// Writes the new numbers in one transaction (one Undo). With <paramref name="twoPhase"/>,
    /// every element first takes a temporary number, so swaps (A101 ↔ A102) succeed.
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyList<NumberStep> steps, bool twoPhase);
}
