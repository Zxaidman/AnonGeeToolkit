using AnonGee.Core.Results;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>Model access of Bulk View Template Apply; the view model never touches the Revit API.</summary>
/// <remarks>
/// The elements are the model's views; the targets are its view templates. Adding or removing
/// view filters is Bulk View Filters.
/// </remarks>
public interface IViewTemplateApplyRepository : IRuleAssignReader
{
    /// <summary>Applies each template in one transaction (one Undo).</summary>
    /// <param name="document">The model.</param>
    /// <param name="steps">View → template.</param>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<AssignStep> steps);
}
