using AnonGee.Core.Filters.Parameters;
using AnonGee.Features.Filters.Shared;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Filters.FilterParameter;

/// <summary>Everything One/Multi Filter Parameter asks of the model. Plain data in and out.</summary>
public interface IFilterParameterRepository
{
    /// <summary>The category names present in <paramref name="scope"/>.</summary>
    Task<IReadOnlyList<string>> CategoriesAsync(ElementScope scope);

    /// <summary>The elements of <paramref name="categories"/> in <paramref name="scope"/>, and their common parameters.</summary>
    Task<ElementSnapshot> LoadAsync(ElementScope scope, IReadOnlyCollection<string> categories);

    /// <summary>Reads <paramref name="parameter"/> on every element of <paramref name="ids"/>.</summary>
    Task<ParameterColumn> ReadColumnAsync(DocumentKey document, IReadOnlyList<long> ids, string parameter);

    /// <summary>The parameter names common to <paramref name="ids"/>; writable ones only when asked.</summary>
    Task<IReadOnlyList<string>> CommonParametersAsync(DocumentKey document, IReadOnlyList<long> ids, bool writableOnly);

    /// <summary>Applies every edit row to every element, in one transaction named <paramref name="transactionName"/>.</summary>
    Task<EditOutcome> EditAsync(DocumentKey document, IReadOnlyList<long> ids, IReadOnlyList<ParameterEditRow> edits, string transactionName);

    /// <summary>Makes <paramref name="ids"/> Revit's selection. Returns how many.</summary>
    Task<int> SelectAsync(DocumentKey document, IReadOnlyList<long> ids);
}
