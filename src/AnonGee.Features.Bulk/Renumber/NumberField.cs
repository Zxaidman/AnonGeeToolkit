using AnonGee.Revit.Elements;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Architecture;

namespace AnonGee.Features.Bulk.Renumber;

/// <summary>
/// Where each renumberable kind keeps its number: sheets their Sheet Number, rooms their
/// Number, doors and windows their Mark, levels and grids their name.
/// </summary>
internal static class NumberField
{
    /// <summary>The number of <paramref name="element"/> now.</summary>
    public static string Read(Element element) => element switch
    {
        ViewSheet sheet => sheet.SheetNumber,
        Room room => room.Number ?? string.Empty,
        Level or Grid => element.Name,
        _ => element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK)?.AsString() ?? string.Empty,
    };

    /// <summary>Writes <paramref name="value"/> as the number of <paramref name="element"/>. Needs an open transaction.</summary>
    /// <returns>False when Revit keeps the field read-only.</returns>
    public static bool Write(Element element, string value)
    {
        switch (element)
        {
            case ViewSheet sheet:
                sheet.SheetNumber = value;
                return true;
            case Room room:
                room.Number = value;
                return true;
            case Level or Grid:
                element.Name = value;
                return true;
            default:
                var mark = element.get_Parameter(BuiltInParameter.ALL_MODEL_MARK);
                return mark is { IsReadOnly: false } && mark.Set(value);
        }
    }

    /// <summary>The name shown in the list: the sheet or room name, "Family: Type" for doors and windows.</summary>
    public static string DisplayName(Element element) => element switch
    {
        ViewSheet sheet => sheet.Name,
        Room room => room.get_Parameter(BuiltInParameter.ROOM_NAME)?.AsString() ?? string.Empty,
        Level or Grid => element.Name,
        _ => $"{ElementNames.Family(element, ElementNames.TypeOf(element))}: {ElementNames.Type(ElementNames.TypeOf(element))}",
    };

    /// <summary>Plan position in feet (midpoint for curves) and elevation, for the position orders.</summary>
    public static (double X, double Y, double Z) Position(Element element)
    {
        if (element is Level level)
        {
            return (0, 0, level.Elevation);
        }

        var point = element.Location switch
        {
            LocationPoint p => p.Point,
            LocationCurve c => c.Curve.Evaluate(0.5, true),
            _ => element is Grid grid ? grid.Curve.Evaluate(0.5, true) : null,
        };
        return point is null ? (0, 0, 0) : (point.X, point.Y, point.Z);
    }

    /// <summary>The elevation the By level order sorts on: the element's level, else its own height.</summary>
    public static double LevelElevation(Element element) =>
        element.LevelId != ElementId.InvalidElementId && element.Document.GetElement(element.LevelId) is Level l ? l.Elevation : Position(element).Z;
}
