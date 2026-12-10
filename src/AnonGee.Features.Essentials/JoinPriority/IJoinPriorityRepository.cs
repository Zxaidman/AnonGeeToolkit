using AnonGee.Core.Joins;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Essentials.JoinPriority;

/// <summary>The elements Join Priority works on, and what they are joined to.</summary>
/// <param name="Document">The model they belong to.</param>
/// <param name="ElementIds">The selected elements.</param>
/// <param name="Categories">Category names of the selection and of everything it is joined to.</param>
/// <param name="Joins">Distinct joined pairs found.</param>
/// <param name="ScanTime">Time the scan took.</param>
public sealed record JoinSelection(
    DocumentKey Document,
    IReadOnlyList<long> ElementIds,
    IReadOnlyList<string> Categories,
    int Joins,
    TimeSpan ScanTime);

/// <summary>Model elements that overlap the selection but are not joined to it.</summary>
/// <param name="Candidates">The pairs to join (selected element, overlapping element).</param>
/// <param name="Categories">Category names of the overlapping elements.</param>
/// <param name="DetectTime">Time the search took.</param>
public sealed record OverlapScan(IReadOnlyList<ElementPair> Candidates, IReadOnlyList<string> Categories, TimeSpan DetectTime);

/// <summary>What the user asked Join Priority to do.</summary>
/// <param name="Order">Category names, top cuts everything below it.</param>
/// <param name="JoinCandidates">Overlapping pairs to join first (empty when auto-join is off).</param>
/// <param name="RefreshEdges">Unjoin and rejoin joins whose elements only meet at an edge.</param>
public sealed record JoinPriorityRequest(IReadOnlyList<string> Order, IReadOnlyList<ElementPair> JoinCandidates, bool RefreshEdges)
{
    /// <summary>Whether auto-join is on.</summary>
    public bool AutoJoin { get; init; }
}

/// <summary>
/// Reads and changes geometry joins for Join Priority. The view model uses only this
/// interface, so it never touches the Revit API and can be tested with a fake.
/// </summary>
public interface IJoinPriorityRepository
{
    /// <summary>
    /// Scans <paramref name="elementIds"/>; when null, the current selection, or asks the user to
    /// pick when nothing is selected.
    /// </summary>
    /// <returns>Null when the user picked nothing.</returns>
    Task<JoinSelection?> LoadAsync(IReadOnlyList<long>? elementIds);

    /// <summary>Finds model elements that overlap the selection but are not joined to it.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OverlapScan> DetectOverlapsAsync(DocumentKey document, IReadOnlyList<long> elementIds);

    /// <summary>Joins, refreshes and reorders, as one Undo entry.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    /// <exception cref="System.OperationCanceledException">The user cancelled; nothing changed.</exception>
    Task<JoinPriorityOutcome> ApplyAsync(DocumentKey document, IReadOnlyList<long> elementIds, JoinPriorityRequest request);
}
