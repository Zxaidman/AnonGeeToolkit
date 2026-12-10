using AnonGee.Core.Filters.Parameters;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Elements;

namespace AnonGee.Features.Filters.FilterParameter;

/// <summary>Which of the two Filter Parameter tools a window is.</summary>
public enum FilterParameterMode
{
    /// <summary>One condition, one edit, a preview of both in the grid.</summary>
    One,

    /// <summary>Any number of conditions (all / any) and edits.</summary>
    Multi,
}

/// <summary>One loaded element as the grid lists it.</summary>
/// <param name="Id">Element id.</param>
/// <param name="Family">Family name (see <see cref="ElementNames"/>).</param>
/// <param name="Type">Type name.</param>
public sealed record ElementListing(long Id, string Family, string Type);

/// <summary>The elements of the ticked categories, and the parameters they all have.</summary>
/// <param name="Document">The model they were read from.</param>
/// <param name="Elements">The elements, in collector order.</param>
/// <param name="Parameters">Instance and type parameter names common to the first 50, sorted.</param>
public sealed record ElementSnapshot(DocumentKey Document, IReadOnlyList<ElementListing> Elements, IReadOnlyList<string> Parameters);

/// <summary>One parameter read across a set of elements.</summary>
/// <param name="Name">Parameter name.</param>
/// <param name="Numeric">Whether it is stored as a number (decides the operator list).</param>
/// <param name="Values">Every distinct shown value, sorted: the value drop-down.</param>
/// <param name="ValueToNumber">Shown value to raw number, so a picked "3000 mm" compares as the number.</param>
/// <param name="Samples">Each element's value; null when the element has no such parameter.</param>
public sealed record ParameterColumn(
    string Name,
    bool Numeric,
    IReadOnlyList<string> Values,
    IReadOnlyDictionary<string, double> ValueToNumber,
    IReadOnlyDictionary<long, ParameterSample?> Samples);

/// <summary>What an edit run did.</summary>
/// <param name="Modified">Elements changed.</param>
/// <param name="Errors">One line per element or parameter that was not.</param>
public sealed record EditOutcome(int Modified, IReadOnlyList<string> Errors);
