using AnonGee.Core.Filters.Combine;
using AnonGee.Features.Filters.Shared;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Filters.ParameterCombine;

/// <summary>One element as Parameter Combine sees it: every parameter by name, type ones as "[Type] X".</summary>
/// <param name="Id">Element id.</param>
/// <param name="Family">Family name.</param>
/// <param name="Type">Type name.</param>
/// <param name="Values">Parameter values by name.</param>
public sealed record CombineElement(long Id, string Family, string Type, IReadOnlyDictionary<string, CombineValue> Values);

/// <summary>The loaded elements and the parameters they all share.</summary>
/// <param name="Document">The model they came from.</param>
/// <param name="Elements">The elements.</param>
/// <param name="Targets">Writable parameter names every element has, sorted.</param>
/// <param name="Sources">Parameter names every element has, sorted.</param>
public sealed record CombineSnapshot(DocumentKey Document, IReadOnlyList<CombineElement> Elements, IReadOnlyList<string> Targets, IReadOnlyList<string> Sources);

/// <summary>What Apply did.</summary>
/// <param name="Written">Elements written.</param>
/// <param name="Failures">One line per element that was not.</param>
public sealed record CombineOutcome(int Written, IReadOnlyList<string> Failures);

/// <summary>Everything Parameter Combine asks of the model.</summary>
public interface ICombineRepository
{
    /// <summary>Model category names in <paramref name="scope"/> (whole model or active view).</summary>
    Task<IReadOnlyList<string>> CategoriesAsync(ElementScope scope);

    /// <summary>The elements of <paramref name="categories"/> in <paramref name="scope"/>.</summary>
    Task<CombineSnapshot> LoadAsync(ElementScope scope, IReadOnlyCollection<string> categories);

    /// <summary>Lets the user pick elements in the active view (Esc gives an empty snapshot).</summary>
    Task<CombineSnapshot> PickAsync();

    /// <summary>Reads the same elements again, after a write.</summary>
    Task<CombineSnapshot> RereadAsync(DocumentKey document, IReadOnlyList<long> ids);

    /// <summary>Writes each preview into <paramref name="target"/>, in one transaction.</summary>
    Task<CombineOutcome> ApplyAsync(DocumentKey document, string target, IReadOnlyList<(long Id, string Value)> values);
}
