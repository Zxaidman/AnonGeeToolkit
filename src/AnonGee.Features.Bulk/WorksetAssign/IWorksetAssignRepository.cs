using AnonGee.Core.Results;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.WorksetAssign;

/// <summary>Model access of Bulk Workset Assign; the view model never touches the Revit API.</summary>
public interface IWorksetAssignRepository : IRuleAssignReader
{
    /// <summary>Moves each element of <paramref name="steps"/> to its workset, in one transaction (one Undo).</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<AssignStep> steps);
}
