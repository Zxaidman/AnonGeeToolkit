using AnonGee.Core.Bulk;
using AnonGee.Revit.Elements;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Bulk;

/// <summary>Reads Revit elements into <see cref="ElementFacts"/> for rule matching. Revit thread only.</summary>
public static class ElementFactsReader
{
    /// <summary>
    /// The facts of <paramref name="element"/>. Only the parameters named in
    /// <paramref name="parameters"/> are read (instance first, then type), so matching a few
    /// rules over a large model stays fast.
    /// </summary>
    public static ElementFacts Read(Element element, IReadOnlyCollection<string> parameters)
    {
        ArgumentNullException.ThrowIfNull(element);
        ArgumentNullException.ThrowIfNull(parameters);
        var values = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var name in parameters)
        {
            if (ParameterReader.Lookup(element, name) is { } parameter)
            {
                values[name] = parameter.DisplayValue();
            }
        }

        var category = element is View view ? BuiltInKindProviders.Spaced(view.ViewType.ToString()) : element.Category?.Name ?? string.Empty;
        return new ElementFacts(element.Id.Value, element.Name, category, LevelName(element), values);
    }

    /// <summary>The fields rules can name besides parameters.</summary>
    public static IReadOnlySet<string> BuiltInFields { get; } =
        new HashSet<string>([ElementFacts.NameField, ElementFacts.CategoryField, ElementFacts.LevelField], StringComparer.Ordinal);

    /// <summary>The element's level: its own level, a view's generating level, else empty.</summary>
    public static string LevelName(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var levelId = element switch
        {
            View { GenLevel: { } level } => level.Id,
            _ => element.LevelId,
        };
        if (levelId == ElementId.InvalidElementId)
        {
            // Many hosted families report their level through a parameter only.
            levelId = element.get_Parameter(BuiltInParameter.FAMILY_LEVEL_PARAM)?.AsElementId()
                ?? element.get_Parameter(BuiltInParameter.SCHEDULE_LEVEL_PARAM)?.AsElementId()
                ?? ElementId.InvalidElementId;
        }

        return levelId != ElementId.InvalidElementId && element.Document.GetElement(levelId) is Level found ? found.Name : string.Empty;
    }
}
