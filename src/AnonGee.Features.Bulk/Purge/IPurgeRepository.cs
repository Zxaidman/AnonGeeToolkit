using AnonGee.Core.Bulk.Purge;
using AnonGee.Core.Results;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.Purge;

/// <summary>Model access of Bulk Purge; the view model never touches the Revit API.</summary>
public interface IPurgeRepository
{
    /// <summary>
    /// The unused elements of <paramref name="kind"/>. Views: views placed on no sheet. With
    /// <paramref name="deep"/>, also what becomes unused once those are gone (a type whose only
    /// user is an unused type), found by purging in a transaction that is rolled back.
    /// </summary>
    Task<BulkLoad<PurgeCandidate>> LoadAsync(string kind, bool deep);

    /// <summary>
    /// Deletes <paramref name="candidates"/> pass by pass in one transaction (one Undo). Each item
    /// is checked again before it goes: one still in use is skipped, never deleted.
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyCollection<PurgeCandidate> candidates);
}
