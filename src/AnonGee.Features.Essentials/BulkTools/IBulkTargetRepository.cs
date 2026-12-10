using AnonGee.Core.Bulk;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>The current list of one element kind, and the model it came from.</summary>
/// <param name="Document">The model the list belongs to.</param>
/// <param name="Items">Every element of the kind, sorted by name.</param>
public sealed record BulkSnapshot(DocumentKey Document, IReadOnlyList<NamedItem> Items);

/// <summary>
/// Reads and changes the named elements Bulk Rename and Bulk Delete work on. View models use
/// this interface, so they never touch the Revit API directly and can be tested with a fake.
/// </summary>
/// <remarks>Kinds are <see cref="BulkKindInfo.Key"/> values from the shared Bulk framework.</remarks>
public interface IBulkTargetRepository
{
    /// <summary>Lists every element of <paramref name="kind"/> in the active model.</summary>
    Task<BulkSnapshot> LoadAsync(string kind);

    /// <summary>Works out what deleting each of <paramref name="ids"/> would affect. Changes nothing.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyDictionary<long, ItemImpact>> InspectAsync(string kind, DocumentKey document, IReadOnlyCollection<long> ids);

    /// <summary>Deletes <paramref name="ids"/> in one transaction (one Undo), skipping any Revit refuses.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> DeleteAsync(string kind, DocumentKey document, IReadOnlyCollection<long> ids);

    /// <summary>Applies <paramref name="steps"/> in one transaction (one Undo), skipping any Revit refuses.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> RenameAsync(string kind, DocumentKey document, IReadOnlyCollection<RenameStep> steps);
}
