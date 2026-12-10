using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.Shared;

/// <summary>What a Bulk repository read, and the model it came from (passed back on apply).</summary>
/// <typeparam name="T">The item type.</typeparam>
/// <param name="Document">The model.</param>
/// <param name="Items">The items, in list order.</param>
public sealed record BulkLoad<T>(DocumentKey Document, IReadOnlyList<T> Items);
