using AnonGee.Core.Bulk.Filters;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Views;

namespace AnonGee.Features.Bulk.ViewFilters;

/// <summary>What Bulk View Filters read from the model.</summary>
/// <param name="Document">The model, passed back on apply.</param>
/// <param name="Items">The views (or view templates) that can hold filters; detail is the view type.</param>
/// <param name="Filters">Every view filter in the model, by name.</param>
/// <param name="Holders">Each item's filters now, and the template that controls them, by id.</param>
public sealed record ViewFiltersLoad(
    DocumentKey Document,
    IReadOnlyList<NamedItem> Items,
    IReadOnlyList<NamedItem> Filters,
    IReadOnlyDictionary<long, FilterHolder> Holders);

/// <summary>Model access of Bulk View Filters; the view model never touches the Revit API.</summary>
public interface IViewFiltersRepository
{
    /// <summary>The views or view templates (<paramref name="kind"/>), the model's filters, and each item's filters now.</summary>
    Task<ViewFiltersLoad> LoadAsync(string kind);

    /// <summary>Adds and removes the filters of each step, in one transaction (one Undo).</summary>
    /// <param name="document">The model.</param>
    /// <param name="steps">What to do to each view or template.</param>
    /// <param name="templateFix">What to do first with a view whose template controls filters.</param>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, IReadOnlyCollection<FilterSetStep> steps, ViewTemplateFix templateFix);
}
