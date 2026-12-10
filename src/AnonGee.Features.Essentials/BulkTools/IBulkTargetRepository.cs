using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>The current list of one target kind, and the model it came from.</summary>
/// <param name="Document">The model the list belongs to.</param>
/// <param name="Items">Every element of the kind, sorted by name.</param>
public sealed record BulkSnapshot(DocumentKey Document, IReadOnlyList<NamedItem> Items);

/// <summary>What deleting one item would take with it.</summary>
/// <param name="Dependents">Elements Revit deletes with it (instances of a type, views on a level...).</param>
/// <param name="UsedBy">Where it is referenced without being deleted with it (views using a filter or template).</param>
/// <param name="Summary">Both, by category, for the window: "12 Walls, 3 Views".</param>
public sealed record ItemImpact(int Dependents, int UsedBy, string Summary)
{
    /// <summary>Nothing depends on it and nothing uses it.</summary>
    public static ItemImpact None { get; } = new(0, 0, "Not used");

    /// <summary>True when deleting it changes nothing else.</summary>
    public bool IsUnused => Dependents == 0 && UsedBy == 0;
}

/// <summary>
/// Reads and changes the named elements the Bulk tools work on. View models use this
/// interface, so they never touch the Revit API directly and can be tested with a fake.
/// </summary>
public interface IBulkTargetRepository
{
    /// <summary>Lists every element of <paramref name="target"/> in the active model.</summary>
    Task<BulkSnapshot> LoadAsync(BulkTarget target);

    /// <summary>Works out what deleting each of <paramref name="ids"/> would affect. Changes nothing.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyDictionary<long, ItemImpact>> InspectAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<long> ids);

    /// <summary>Deletes <paramref name="ids"/> in one transaction (one Undo), skipping any Revit refuses.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> DeleteAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<long> ids);

    /// <summary>Applies <paramref name="steps"/> in one transaction (one Undo), skipping any Revit refuses.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> RenameAsync(BulkTarget target, DocumentKey document, IReadOnlyCollection<RenameStep> steps);
}
