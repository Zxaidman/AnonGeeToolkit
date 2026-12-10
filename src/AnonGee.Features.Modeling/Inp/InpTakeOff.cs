using AnonGee.Core.Diagnostics;
using AnonGee.Core.Inp;
using AnonGee.Core.Units;
using AnonGee.Features.Modeling.Shared.Builders;
using Autodesk.Revit.DB;
using RevitException = Autodesk.Revit.Exceptions.ApplicationException;

namespace AnonGee.Features.Modeling.Inp;

/// <summary>Reads the model's structural columns, beams and floors for FramewinToBIM's bill of quantities. Read-only.</summary>
/// <remarks>
/// Ported from the BOQ post-process of FramewinToBIM's <c>script.py</c>. Concrete volume is the
/// net solid volume after joins, so nothing is counted twice; a floor's comes from its computed
/// volume. Sections come from the type's <c>b</c>/<c>h</c>, else from a "300x600" in its name.
/// </remarks>
public static class InpTakeOff
{
    private const double CubicFeetToCubicMetres = 0.028316846592;
    private const double SquareFeetToSquareMetres = 0.09290304;
    private const double FeetToMetres = 0.3048;

    /// <summary>Every column, beam and floor, sorted by level then mark.</summary>
    public static IReadOnlyList<TakeOffItem> Read(Document document)
    {
        ArgumentNullException.ThrowIfNull(document);
        var options = new Options { ComputeReferences = false, DetailLevel = ViewDetailLevel.Medium };
        var items = new List<TakeOffItem>();
        foreach (var column in new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_StructuralColumns).WhereElementIsNotElementType())
        {
            var (b, h) = Section(document, column);
            var (level, elevation) = LevelOf(document, column);
            items.Add(new TakeOffItem(TakeOffKind.Column, Mark(column), level, elevation, Parameters.TypeName(document, column), MaterialName(document, column),
                b, h, ColumnLength(document, column), 0.0, 0.0, SolidVolume(column, options)));
        }

        foreach (var beam in new FilteredElementCollector(document).OfCategory(BuiltInCategory.OST_StructuralFraming).WhereElementIsNotElementType())
        {
            var (b, h) = Section(document, beam);
            var (level, elevation) = LevelOf(document, beam);
            items.Add(new TakeOffItem(TakeOffKind.Beam, Mark(beam), level, elevation, Parameters.TypeName(document, beam), MaterialName(document, beam),
                b, h, BeamLength(beam), 0.0, 0.0, SolidVolume(beam, options)));
        }

        foreach (var floor in new FilteredElementCollector(document).OfClass(typeof(Floor)).WhereElementIsNotElementType())
        {
            var (level, elevation) = LevelOf(document, floor);
            var area = Double(floor, BuiltInParameter.HOST_AREA_COMPUTED) is { } a ? a * SquareFeetToSquareMetres : 0.0;
            var volume = Double(floor, BuiltInParameter.HOST_VOLUME_COMPUTED) is { } v ? v * CubicFeetToCubicMetres : SolidVolume(floor, options);
            var thickness = document.GetElement(floor.GetTypeId()) is FloorType type && type.GetCompoundStructure() is { } structure ? Length.FeetToMm(structure.GetWidth()) : 0.0;
            items.Add(new TakeOffItem(TakeOffKind.Slab, Mark(floor), level, elevation, Parameters.TypeName(document, floor), MaterialName(document, floor),
                0.0, 0.0, 0.0, thickness, area, volume));
        }

        return InpQuantities.Sorted(items);
    }

    private static double? Double(Element element, BuiltInParameter builtIn) =>
        element.get_Parameter(builtIn) is { HasValue: true, StorageType: StorageType.Double } parameter ? parameter.AsDouble() : null;

    private static string Mark(Element element)
    {
        foreach (var builtIn in new[] { BuiltInParameter.ALL_MODEL_INSTANCE_COMMENTS, BuiltInParameter.ALL_MODEL_MARK })
        {
            if (element.get_Parameter(builtIn)?.AsString() is { Length: > 0 } text)
            {
                return text;
            }
        }

        return $"Id {element.Id.Value}";
    }

    private static (string Name, double Elevation) LevelOf(Document document, Element element)
    {
        var level = document.GetElement(element.LevelId) as Level;
        if (level is null)
        {
            foreach (var builtIn in new[] { BuiltInParameter.LEVEL_PARAM, BuiltInParameter.SCHEDULE_LEVEL_PARAM, BuiltInParameter.FAMILY_LEVEL_PARAM, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, BuiltInParameter.INSTANCE_REFERENCE_LEVEL_PARAM })
            {
                if (element.get_Parameter(builtIn) is { StorageType: StorageType.ElementId } parameter && document.GetElement(parameter.AsElementId()) is Level found)
                {
                    level = found;
                    break;
                }
            }
        }

        return level is null ? ("-", 0.0) : (level.Name, level.Elevation);
    }

    private static string MaterialName(Document document, Element element) =>
        ConcreteTypes.Material(document, element)?.Name is { Length: > 0 } name ? name : "-";

    private static (double B, double H) Section(Document document, Element element)
    {
        var type = document.GetElement(element.GetTypeId());
        double? Read(string name) =>
            type?.LookupParameter(name) is { HasValue: true, StorageType: StorageType.Double } parameter ? Length.FeetToMm(parameter.AsDouble()) : null;

        var b = Read("b");
        var h = Read("h");
        if (b is null || h is null)
        {
            var (nameB, nameH) = InpQuantities.SizeFromName(type?.Name);
            b ??= nameB;
            h ??= nameH;
        }

        return (b ?? 0.0, h ?? 0.0);
    }

    private static double ColumnLength(Document document, Element column)
    {
        if (column.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_PARAM)?.AsElementId() is { } baseId
            && column.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM)?.AsElementId() is { } topId
            && document.GetElement(baseId) is Level baseLevel && document.GetElement(topId) is Level top)
        {
            var baseOffset = Double(column, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM) ?? 0.0;
            var topOffset = Double(column, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM) ?? 0.0;
            return (top.Elevation + topOffset - (baseLevel.Elevation + baseOffset)) * FeetToMetres;
        }

        return column.get_BoundingBox(null) is { } box ? Math.Abs(box.Max.Z - box.Min.Z) * FeetToMetres : 0.0;
    }

    private static double BeamLength(Element beam)
    {
        if (beam.Location is LocationCurve { Curve: { } curve })
        {
            return curve.Length * FeetToMetres;
        }

        return beam.get_BoundingBox(null) is { } box ? Math.Max(Math.Abs(box.Max.X - box.Min.X), Math.Abs(box.Max.Y - box.Min.Y)) * FeetToMetres : 0.0;
    }

    private static double SolidVolume(Element element, Options options)
    {
        var total = 0.0;
        try
        {
            if (element.get_Geometry(options) is not { } geometry)
            {
                return 0.0;
            }

            foreach (var item in geometry)
            {
                if (item is Solid solid && solid.Volume > 1e-9)
                {
                    total += solid.Volume;
                }
                else if (item is GeometryInstance instance)
                {
                    total += instance.GetInstanceGeometry().OfType<Solid>().Where(s => s.Volume > 1e-9).Sum(s => s.Volume);
                }
            }
        }
        catch (RevitException ex)
        {
            FileLog.Info($"Take-off: geometry of {element.Id.Value} not read: {ex.Message}");
        }

        return total * CubicFeetToCubicMetres;
    }
}
