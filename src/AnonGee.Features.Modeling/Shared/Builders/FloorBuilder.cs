using AnonGee.Core.Diagnostics;
using AnonGee.Core.Geometry2D;
using AnonGee.Core.Structural;
using AnonGee.Core.Units;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Shared.Builders;

/// <summary>Floors already in a model, as a placement planner matches them.</summary>
/// <remarks>
/// Footings (structural foundation floors) and slabs (floors) are matched on the centre of their
/// bounding box in plan, because a floor has no location point. Ported from the
/// <c>_existing</c>/<c>_centre</c> helpers of <c>commands/footings.py</c> and <c>slabs.py</c>.
/// </remarks>
public static class FloorBuilder
{
    /// <summary>Every floor of <paramref name="category"/> with a bounding box, keyed on its plan centre.</summary>
    public static IReadOnlyList<ExistingPlacement> Placed(Document document, BuiltInCategory category)
    {
        ArgumentNullException.ThrowIfNull(document);
        var found = new List<ExistingPlacement>();
        foreach (var floor in new FilteredElementCollector(document).OfCategory(category).OfClass(typeof(Floor)).WhereElementIsNotElementType())
        {
            if (Centre(floor) is not { } point)
            {
                continue;
            }

            found.Add(new ExistingPlacement(floor.Id.Value, point, Parameters.LevelName(document, floor, BuiltInParameter.LEVEL_PARAM), Parameters.TypeName(document, floor)));
        }

        return found;
    }

    /// <summary>The centre of an element's bounding box in plan, millimetres, or null.</summary>
    public static Point2? Centre(Element element)
    {
        ArgumentNullException.ThrowIfNull(element);
        var box = element.get_BoundingBox(null);
        return box is null ? null : new Point2(Length.FeetToMm((box.Min.X + box.Max.X) / 2.0), Length.FeetToMm((box.Min.Y + box.Max.Y) / 2.0));
    }

    /// <summary>
    /// The floor type called <paramref name="name"/>, found, or duplicated from
    /// <paramref name="baseType"/> and given <paramref name="thicknessMm"/> through its first core
    /// layer. When Revit refuses the duplicate the base type is used as it is and the note says so
    /// (the .inp tools' rule). Requires a transaction when it has to create.
    /// </summary>
    public static (FloorType Type, string? Note) Sized(Document document, FloorType baseType, string name, double thicknessMm, IDictionary<string, FloorType> cache)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(baseType);
        ArgumentNullException.ThrowIfNull(cache);
        if (cache.TryGetValue(name, out var cached))
        {
            return (cached, null);
        }

        if (new FilteredElementCollector(document).OfClass(typeof(FloorType)).Cast<FloorType>().FirstOrDefault(t => t.Name == name) is { } existing)
        {
            cache[name] = existing;
            return (existing, null);
        }

        FloorType made;
        try
        {
            made = (FloorType)baseType.Duplicate(name);
        }
        catch (RevitException ex)
        {
            FileLog.Info($"Floor type '{name}' not created: {ex.Message}");
            cache[name] = baseType;
            return (baseType, $"Revit would not create a floor type called '{name}' ({ex.Message}); '{baseType.Name}' was used as it is");
        }

        cache[name] = made;
        return FootingBuilder.SetThickness(made, thicknessMm)
            ? (made, null)
            : (made, $"created floor type '{name}' but could not set its thickness; it is as thick as '{baseType.Name}'");
    }
}
