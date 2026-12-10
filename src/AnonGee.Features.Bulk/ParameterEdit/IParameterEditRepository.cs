using AnonGee.Core.Bulk.Parameters;
using AnonGee.Core.Results;
using AnonGee.Core.Text;
using AnonGee.Features.Bulk.Shared;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Bulk.ParameterEdit;

/// <summary>Model access of Bulk Parameter Edit; the view model never touches the Revit API.</summary>
public interface IParameterEditRepository
{
    /// <summary>Every element of <paramref name="kind"/> in the active model, sorted by name.</summary>
    Task<BulkLoad<NamedItem>> LoadAsync(string kind);

    /// <summary>Parameter names (instance and type) the elements share, sorted.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyList<string>> ParameterNamesAsync(DocumentKey document, IReadOnlyCollection<long> ids);

    /// <summary>
    /// The value of <paramref name="parameter"/> on each element, and of <paramref name="source"/>
    /// when given (for Copy from).
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyList<ParameterTarget>> ReadAsync(DocumentKey document, IReadOnlyCollection<long> ids, string parameter, string? source);

    /// <summary>Applies <paramref name="steps"/> to <paramref name="parameter"/> in one transaction (one Undo).</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<OperationSummary> ApplyAsync(DocumentKey document, string parameter, IReadOnlyCollection<ParameterStep> steps);
}
