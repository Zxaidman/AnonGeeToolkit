using System.Globalization;
using AnonGee.Core.Filters.Parameters;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Elements;

/// <summary>Reads parameters the way the Bulk and data tools compare and show them. Revit thread only.</summary>
public static class ParameterReader
{
    /// <summary>How many elements the common-parameter intersection looks at (the Python tools' sample).</summary>
    public const int CommonSample = 50;

    /// <summary>The named parameter on the element, else on its type, else null.</summary>
    public static Parameter? Lookup(Element element, string name)
    {
        ArgumentNullException.ThrowIfNull(element);
        if (string.IsNullOrEmpty(name))
        {
            return null;
        }

        var found = element.LookupParameter(name);
        if (found is not null)
        {
            return found;
        }

        return ElementNames.TypeOf(element)?.LookupParameter(name);
    }

    /// <summary>Where a parameter keeps its value.</summary>
    public static ParameterStorage StorageOf(Parameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        return parameter.StorageType switch
        {
            StorageType.String => ParameterStorage.Text,
            StorageType.Integer => ParameterStorage.Whole,
            StorageType.Double => ParameterStorage.Real,
            StorageType.ElementId => ParameterStorage.Reference,
            _ => ParameterStorage.None,
        };
    }

    /// <summary>
    /// The parameter names (instance and type) that the first <see cref="CommonSample"/>
    /// elements all have, sorted.
    /// </summary>
    public static IReadOnlyList<string> Common(IEnumerable<Element> elements, bool writableOnly = false, bool textOnly = false)
    {
        ArgumentNullException.ThrowIfNull(elements);
        HashSet<string>? common = null;
        foreach (var element in elements.Take(CommonSample))
        {
            var names = new HashSet<string>(StringComparer.Ordinal);
            Collect(element, names, writableOnly, textOnly);
            if (ElementNames.TypeOf(element) is { } type)
            {
                Collect(type, names, writableOnly, textOnly);
            }

            if (common is null)
            {
                common = names;
            }
            else
            {
                common.IntersectWith(names);
            }

            if (common.Count == 0)
            {
                break;
            }
        }

        return common is null ? [] : common.Order(StringComparer.Ordinal).ToList();
    }

    private static void Collect(Element element, HashSet<string> names, bool writableOnly, bool textOnly)
    {
        foreach (Parameter parameter in element.Parameters)
        {
            if ((writableOnly && parameter.IsReadOnly) || (textOnly && parameter.StorageType != StorageType.String))
            {
                continue;
            }

            if (parameter.Definition?.Name is { Length: > 0 } name)
            {
                names.Add(name);
            }
        }
    }
}
