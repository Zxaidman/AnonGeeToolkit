using AnonGee.Core.Bulk;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.Shared;

/// <summary>What an element is assigned now (its workset, its template, its filters).</summary>
/// <param name="Text">As the preview's "Now" column shows it.</param>
/// <param name="TargetIds">The ids assigned now; a rule whose target is among them changes nothing.</param>
public sealed record AssignCurrent(string Text, IReadOnlySet<long> TargetIds);

/// <summary>What a rule-assign tool read from the model.</summary>
/// <param name="Document">The model, passed back on apply.</param>
/// <param name="Items">The elements to assign to, in list order.</param>
/// <param name="Targets">What can be assigned (worksets, templates, filters).</param>
/// <param name="Current">Each element's assignment now.</param>
public sealed record AssignLoad(
    DocumentKey Document,
    IReadOnlyList<NamedItem> Items,
    IReadOnlyList<NamedItem> Targets,
    IReadOnlyDictionary<long, AssignCurrent> Current);

/// <summary>One assignment to make.</summary>
/// <param name="Id">The element.</param>
/// <param name="TargetId">The workset, template or filter.</param>
/// <param name="TargetName">Its name, for the skip list.</param>
public sealed record AssignStep(long Id, long TargetId, string TargetName);

/// <summary>The reads every rule-assign tool (Workset Assign, View Template Apply) needs.</summary>
public interface IRuleAssignReader
{
    /// <summary>The elements of <paramref name="kind"/>, the targets, and what each element has now.</summary>
    /// <exception cref="System.InvalidOperationException">The tool cannot run on this model (not workshared...).</exception>
    Task<AssignLoad> LoadAsync(string kind);

    /// <summary>
    /// The rule facts of each element. Only <paramref name="parameters"/> are read besides name,
    /// category and level, so a rule on one parameter over a big model stays quick.
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyList<ElementFacts>> FactsAsync(DocumentKey document, IReadOnlyCollection<long> ids, IReadOnlyCollection<string> parameters);
}
