using AnonGee.Core.Results;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Views;

namespace AnonGee.Features.Bulk.ViewTemplateApply;

/// <summary>Model access of Bulk View Template Apply; the view model never touches the Revit API.</summary>
/// <remarks>
/// The elements are always the model's views; the kind (View Templates or View Filters) says
/// what the rules assign.
/// </remarks>
public interface IViewTemplateApplyRepository : IRuleAssignReader
{
    /// <summary>
    /// Applies each template, or adds each filter, in one transaction (one Undo).
    /// </summary>
    /// <param name="document">The model.</param>
    /// <param name="kind">View Templates or View Filters.</param>
    /// <param name="steps">View → template or filter.</param>
    /// <param name="templateFix">
    /// Filters only: what to do when a view's own template controls its filters (a filter added
    /// to such a view would not show). <see cref="ViewTemplateFix.None"/> skips those views.
    /// </param>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, string kind, IReadOnlyCollection<AssignStep> steps, ViewTemplateFix templateFix);
}
