using System.Globalization;
using AnonGee.Core.Filters.Parameters;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Filters.Shared;

/// <summary>Reads parameters the way the Filter Parameter tools compare and show them. Revit thread only.</summary>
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
    /// The value as the filter tools show and compare it: an element reference reads
    /// "[id] name" ("None" when empty), everything else its formatted value, falling back to
    /// the raw value. Numbers also carry their raw value for the numeric operators.
    /// </summary>
    public static ParameterSample Sample(Parameter parameter)
    {
        ArgumentNullException.ThrowIfNull(parameter);
        var storage = StorageOf(parameter);
        if (storage == ParameterStorage.Reference)
        {
            var id = parameter.AsElementId();
            if (id == ElementId.InvalidElementId)
            {
                return new ParameterSample("None", storage, null);
            }

            var referenced = parameter.Element?.Document.GetElement(id);
            var name = referenced?.Name ?? parameter.AsValueString() ?? "Unknown";
            return new ParameterSample($"[{id.Value.ToString(CultureInfo.InvariantCulture)}] {name}", storage, null);
        }

        var text = parameter.AsValueString();
        text ??= storage switch
        {
            ParameterStorage.Text => parameter.AsString(),
            ParameterStorage.Whole => parameter.AsInteger().ToString(CultureInfo.InvariantCulture),
            ParameterStorage.Real => parameter.AsDouble().ToString("R", CultureInfo.InvariantCulture),
            _ => null,
        };
        double? number = storage switch
        {
            ParameterStorage.Whole => parameter.AsInteger(),
            ParameterStorage.Real => parameter.AsDouble(),
            _ => null,
        };
        return new ParameterSample(text ?? string.Empty, storage, number);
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
