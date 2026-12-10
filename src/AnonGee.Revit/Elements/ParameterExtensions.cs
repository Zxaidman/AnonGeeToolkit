using System.Globalization;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Elements;

/// <summary>Reading and writing parameter values without repeating the storage-type switch in every tool.</summary>
public static class ParameterExtensions
{
    /// <summary>
    /// The parameter's value as people see it: the formatted value string when Revit has one
    /// (lengths in project units), else the raw value. Empty for an unset parameter.
    /// </summary>
    public static string DisplayValue(this Parameter? parameter)
    {
        if (parameter is null || !parameter.HasValue)
        {
            return string.Empty;
        }

        var formatted = parameter.AsValueString();
        if (!string.IsNullOrEmpty(formatted))
        {
            return formatted;
        }

        return parameter.StorageType switch
        {
            StorageType.String => parameter.AsString() ?? string.Empty,
            StorageType.Integer => parameter.AsInteger().ToString(CultureInfo.CurrentCulture),
            StorageType.Double => parameter.AsDouble().ToString("G", CultureInfo.CurrentCulture),
            StorageType.ElementId => ElementIdText(parameter),
            _ => string.Empty,
        };
    }

    /// <summary>
    /// Sets a parameter from text: strings as-is, numbers via Revit's own unit parsing
    /// (<c>SetValueString</c>, so "1200 mm" works in a metric project), ids by number.
    /// </summary>
    /// <returns>False when the parameter is read-only or the text does not fit its type.</returns>
    public static bool TrySetFromText(this Parameter? parameter, string text)
    {
        if (parameter is null || parameter.IsReadOnly)
        {
            return false;
        }

        try
        {
            switch (parameter.StorageType)
            {
                case StorageType.String:
                    return parameter.Set(text ?? string.Empty);
                case StorageType.Integer when int.TryParse(text, NumberStyles.Integer, CultureInfo.CurrentCulture, out var i):
                    return parameter.Set(i);
                case StorageType.Integer:
                case StorageType.Double:
                    return parameter.SetValueString(text);
                case StorageType.ElementId when long.TryParse(text, NumberStyles.Integer, CultureInfo.InvariantCulture, out var id):
                    return parameter.Set(new ElementId(id));
                default:
                    return false;
            }
        }
        catch (Autodesk.Revit.Exceptions.ArgumentException)
        {
            return false;
        }
    }

    /// <summary>The instance parameter named <paramref name="name"/>, falling back to the type's.</summary>
    public static Parameter? LookupOnInstanceOrType(this Element element, string name)
    {
        ArgumentNullException.ThrowIfNull(element);
        var parameter = element.LookupParameter(name);
        if (parameter is not null)
        {
            return parameter;
        }

        var typeId = element.GetTypeId();
        return typeId == ElementId.InvalidElementId ? null : element.Document.GetElement(typeId)?.LookupParameter(name);
    }

    private static string ElementIdText(Parameter parameter)
    {
        var id = parameter.AsElementId();
        if (id == ElementId.InvalidElementId)
        {
            return string.Empty;
        }

        var element = parameter.Element?.Document.GetElement(id);
        return element?.Name ?? id.Value.ToString(CultureInfo.InvariantCulture);
    }
}
