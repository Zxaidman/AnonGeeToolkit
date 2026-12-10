using AnonGee.Core.Slabs;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.Slabs;

/// <summary>
/// Where Revit keeps each <see cref="SlabKind"/>: Floors and Foundation Slabs are both
/// <see cref="Floor"/> elements with <see cref="FloorType"/> types, told apart only by category.
/// Used by Draw Floor (which kind to create) and Convert Floor (which kind to turn into which).
/// </summary>
public static class SlabCategories
{
    /// <summary>The category of <paramref name="kind"/>.</summary>
    public static BuiltInCategory CategoryOf(SlabKind kind) =>
        kind == SlabKind.Floor ? BuiltInCategory.OST_Floors : BuiltInCategory.OST_StructuralFoundation;

    /// <summary>
    /// The kind of a sketch-based slab, or null for anything else (isolated footings and wall
    /// foundations are family or host based and are not slabs).
    /// </summary>
    public static SlabKind? KindOf(Element element) =>
        element is Floor floor
            ? floor.Category?.BuiltInCategory switch
            {
                BuiltInCategory.OST_Floors => SlabKind.Floor,
                BuiltInCategory.OST_StructuralFoundation => SlabKind.Foundation,
                _ => null,
            }
            : null;

    /// <summary>Every floor type of <paramref name="kind"/>'s category.</summary>
    public static IReadOnlyList<FloorType> TypesOf(Document document, SlabKind kind)
    {
        ArgumentNullException.ThrowIfNull(document);
        var category = CategoryOf(kind);
        return new FilteredElementCollector(document)
            .OfClass(typeof(FloorType))
            .Cast<FloorType>()
            .Where(t => t.Category?.BuiltInCategory == category)
            .ToList();
    }

    /// <summary>
    /// A type's name as the Type Selector shows it: the type-name parameters first (reliable for
    /// system families), then <c>Element.Name</c>.
    /// </summary>
    public static string TypeName(Element? element)
    {
        if (element is null)
        {
            return "?";
        }

        foreach (var parameter in new[] { BuiltInParameter.SYMBOL_NAME_PARAM, BuiltInParameter.ALL_MODEL_TYPE_NAME })
        {
            var value = element.get_Parameter(parameter);
            if (value is { HasValue: true } && value.AsString() is { Length: > 0 } text)
            {
                return text;
            }
        }

        return string.IsNullOrEmpty(element.Name) ? "Unnamed type" : element.Name;
    }
}
