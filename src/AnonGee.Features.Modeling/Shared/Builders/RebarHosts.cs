using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>
/// Finds the elements a schedule reinforces, and says when one cannot be. Reads only.
/// </summary>
/// <remarks>
/// Ported from <c>structural/rebar_hosts.py</c>. A footing modelled as a floor only takes
/// bars once it is flagged structural; that failure is found here, before a run, and
/// reported as a status rather than raised four hundred elements into one.
/// </remarks>
public static class RebarHosts
{
    /// <summary>The category footings are found in.</summary>
    public const BuiltInCategory FootingCategory = BuiltInCategory.OST_StructuralFoundation;

    /// <summary>The category columns are found in.</summary>
    public const BuiltInCategory ColumnCategory = BuiltInCategory.OST_StructuralColumns;

    /// <summary>The parameter a schedule usually keys off.</summary>
    public const string DefaultKeyParameter = "Mark";

    /// <summary>Every instance of <paramref name="category"/>.</summary>
    public static IReadOnlyList<Element> ElementsIn(Document document, BuiltInCategory category) =>
        new FilteredElementCollector(document).OfCategory(category).WhereElementIsNotElementType().ToElements().ToList();

    /// <summary>True when Revit will accept reinforcement into this element.</summary>
    public static bool IsValidHost(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        return RebarHostData.GetRebarHostData(element) is { } data && data.IsValidHost();
    }

    /// <summary>A sentence the user can act on, or null when the element is a valid host.</summary>
    public static string? WhyNotAHost(Element element)
    {
        if (IsValidHost(element))
        {
            return null;
        }

        var structural = element.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
        if (structural is { HasValue: true } && structural.AsInteger() == 0)
        {
            return "the floor is not flagged structural, so Revit will not put reinforcement in it — tick Structural on the element and re-run";
        }

        return "Revit does not accept reinforcement in this element";
    }

    /// <summary>A named parameter as text, whatever it is stored as, or "".</summary>
    public static string ParameterText(Element element, string parameterName)
    {
        ArgumentNullException.ThrowIfNull(element);
        var parameter = element.LookupParameter(parameterName);
        if (parameter is null || !parameter.HasValue)
        {
            return string.Empty;
        }

        return parameter.StorageType switch
        {
            StorageType.String => parameter.AsString() ?? string.Empty,
            StorageType.Integer => parameter.AsInteger().ToString(System.Globalization.CultureInfo.InvariantCulture),
            StorageType.Double => parameter.AsValueString() ?? parameter.AsDouble().ToString(System.Globalization.CultureInfo.InvariantCulture),
            StorageType.ElementId => element.Document.GetElement(parameter.AsElementId())?.Name ?? string.Empty,
            _ => string.Empty,
        };
    }

    /// <summary>
    /// The element's level by name, or "". Tried in the order a footing, then a column, then
    /// anything else stores it.
    /// </summary>
    public static string LevelName(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        foreach (var builtIn in new[] { BuiltInParameter.LEVEL_PARAM, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, BuiltInParameter.SCHEDULE_LEVEL_PARAM })
        {
            var parameter = element.get_Parameter(builtIn);
            if (parameter is { HasValue: true, StorageType: StorageType.ElementId }
                && element.Document.GetElement(parameter.AsElementId()) is Level level)
            {
                return level.Name;
            }
        }

        return string.Empty;
    }

    /// <summary>
    /// Elements of one category keyed by a parameter's text. A list per key on purpose:
    /// Mark is not unique in Revit, and keying two elements into one slot would silently
    /// reinforce one and skip the other. <see cref="Resolve"/> uses the level to split them.
    /// </summary>
    public static IReadOnlyDictionary<string, List<Element>> IndexByKey(Document document, BuiltInCategory category, string parameterName = DefaultKeyParameter)
    {
        var index = new Dictionary<string, List<Element>>(StringComparer.Ordinal);
        foreach (var element in ElementsIn(document, category))
        {
            var key = ParameterText(element, parameterName).Trim();
            if (key.Length == 0)
            {
                continue;
            }

            if (!index.TryGetValue(key, out var list))
            {
                index[key] = list = [];
            }

            list.Add(element);
        }

        return index;
    }

    /// <summary>
    /// The element for one schedule row, or null with a note saying what was ambiguous.
    /// </summary>
    public static (Element? Element, string? Note) Resolve(IReadOnlyDictionary<string, List<Element>> index, string? key, string? level = "")
    {
        ArgumentNullException.ThrowIfNull(index);
        if (!index.TryGetValue((key ?? string.Empty).Trim(), out var candidates) || candidates.Count == 0)
        {
            return (null, "no element with that key");
        }

        if (candidates.Count == 1)
        {
            return (candidates[0], null);
        }

        if (!string.IsNullOrEmpty(level))
        {
            var onLevel = candidates.Where(e => LevelName(e) == level).ToList();
            if (onLevel.Count == 1)
            {
                return (onLevel[0], null);
            }

            if (onLevel.Count > 1)
            {
                return (null, $"{onLevel.Count} elements share this key on {level}");
            }
        }

        return (null, $"{candidates.Count} elements share this key; give a Level to tell them apart");
    }

    /// <summary>How many elements of a category there are, and how many can host rebar.</summary>
    public static (int Total, int Hostable) HostSummary(Document document, BuiltInCategory category)
    {
        var elements = ElementsIn(document, category);
        return (elements.Count, elements.Count(IsValidHost));
    }

    /// <summary>
    /// The element's lowest point above the project origin in mm, or null. Bar heights are
    /// worked out from the bottom face because that is what cover is measured from.
    /// </summary>
    public static double? BottomElevationMm(Element element) =>
        element?.get_BoundingBox(null) is { } box ? Length.FeetToMm(box.Min.Z) : null;

    /// <summary>
    /// The element's plan centre in mm, or null. The bounding-box centre is right for a
    /// rectangular pad and a sketched one alike, and it is what workbook outlines are measured from.
    /// </summary>
    public static (double X, double Y)? PlanOriginMm(Element element) =>
        element?.get_BoundingBox(null) is { } box
            ? (Length.FeetToMm((box.Min.X + box.Max.X) / 2.0), Length.FeetToMm((box.Min.Y + box.Max.Y) / 2.0))
            : null;
}
