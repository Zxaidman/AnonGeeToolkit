using AnonGee.Core.ColumnWall;
using AnonGee.Core.Geometry2D;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>Where an element starts and ends vertically, in Revit's terms.</summary>
/// <param name="BaseLevelId">Base level.</param>
/// <param name="BaseOffset">Offset above the base level, ft.</param>
/// <param name="TopLevelId">Top level, or invalid for an unconnected wall.</param>
/// <param name="TopOffset">Offset from the top level, ft.</param>
/// <param name="UnconnectedHeight">Height of an unconnected wall, ft.</param>
internal sealed record VerticalExtent(ElementId BaseLevelId, double BaseOffset, ElementId TopLevelId, double TopOffset, double UnconnectedHeight);

/// <summary>Reads the plan section, levels and materials of structural columns and basic walls.</summary>
internal static class ColumnWallReader
{
    /// <summary>A section side this close to the wall's own width counts as the same, ft (1 mm).</summary>
    private const double WidthTolerance = 1.0 / 304.8;

    /// <summary>The kind of <paramref name="element"/>, or null when Convert Column does not handle it.</summary>
    public static ColumnWallKind? KindOf(Element element) => element switch
    {
        FamilyInstance { Category.BuiltInCategory: BuiltInCategory.OST_StructuralColumns } => ColumnWallKind.Column,
        Wall { WallType.Kind: WallKind.Basic } => ColumnWallKind.Wall,
        _ => null,
    };

    /// <summary>Type name of <paramref name="element"/>, or "?".</summary>
    public static string TypeName(Element element) =>
        element.Document.GetElement(element.GetTypeId()) is { } type ? type.Name : "?";

    /// <summary>
    /// The column's plan section from its un-cut family geometry, its volume and its height, or
    /// the reason it cannot be read as a vertical rectangular prism.
    /// </summary>
    /// <remarks>
    /// <c>FamilyInstance.GetOriginalGeometry</c> is read rather than the instance geometry,
    /// because floors and beams joined to a column cut it and would make a rectangle look like an L.
    /// </remarks>
    public static (PlanSection Section, double Volume, double Height)? ReadColumnSection(FamilyInstance column, double rectangularTolerance, out string? why)
    {
        ArgumentNullException.ThrowIfNull(column);
        why = null;
        if (column.IsSlantedColumn || column.Location is not LocationPoint)
        {
            why = "slanted column";
            return null;
        }

        var options = new Options { DetailLevel = ViewDetailLevel.Fine, ComputeReferences = false };
        var solids = Solids(column.GetOriginalGeometry(options), Transform.Identity).ToList();
        if (solids.Count == 0)
        {
            why = "no solid geometry";
            return null;
        }

        // The original geometry is in family coordinates; place it with the instance transform.
        // Should a Revit version hand it back already placed, the untransformed points are the
        // ones that land inside the instance's bounding box.
        var transform = column.GetTransform();
        var placed = Points(solids, transform);
        var raw = Points(solids, Transform.Identity);
        var box = column.get_BoundingBox(null);
        var points = box is not null && !Inside(Centre(placed.Plan), box) && Inside(Centre(raw.Plan), box) ? raw : placed;

        var rectangle = MinimumAreaRectangle.Of(points.Plan);
        var section = ColumnWallGeometry.SectionFrom(rectangle);
        var volume = solids.Sum(s => s.Volume);
        var height = points.MaxZ - points.MinZ;
        if (!ColumnWallGeometry.IsRectangularPrism(volume, section.Area, height, rectangularTolerance))
        {
            why = "not a rectangular section (L, T, round or tapered)";
            return null;
        }

        return (section, volume, height);
    }

    /// <summary>
    /// The wall's footprint: along the wall from its location line, across it from its geometry
    /// (so the location line setting does not matter), or the reason it cannot be read.
    /// </summary>
    public static PlanSection? ReadWallSection(Wall wall, out string? why)
    {
        ArgumentNullException.ThrowIfNull(wall);
        why = null;
        if (wall.Location is not LocationCurve { Curve: Line line })
        {
            why = "curved wall";
            return null;
        }

        var start = new Point2(line.GetEndPoint(0).X, line.GetEndPoint(0).Y);
        var end = new Point2(line.GetEndPoint(1).X, line.GetEndPoint(1).Y);
        var direction = end - start;
        if (direction.Length < 1e-9)
        {
            why = "wall has no length";
            return null;
        }

        var angle = Math.Atan2(direction.Y, direction.X);
        var options = new Options { DetailLevel = ViewDetailLevel.Fine, ComputeReferences = false };
        var plan = Points(Solids(wall.get_Geometry(options), Transform.Identity), Transform.Identity).Plan;
        if (plan.Count == 0)
        {
            why = "no solid geometry";
            return null;
        }

        var across = MinimumAreaRectangle.Along(plan, angle);
        if (Math.Abs(across.Depth - wall.Width) > WidthTolerance)
        {
            why = "not a vertical wall of constant thickness";
            return null;
        }

        var u = new Point2(Math.Cos(angle), Math.Sin(angle));
        var v = new Point2(-u.Y, u.X);
        var alongCentre = ((start + end) * 0.5).Dot(u);
        var acrossCentre = (across.MinV + across.MaxV) / 2;
        return new PlanSection((u * alongCentre) + (v * acrossCentre), direction.Length, wall.Width, angle);
    }

    /// <summary>Base and top of a column.</summary>
    public static VerticalExtent ColumnExtent(FamilyInstance column) => new(
        column.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_PARAM)?.AsElementId() ?? column.LevelId,
        column.get_Parameter(BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM)?.AsDouble() ?? 0,
        column.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_PARAM)?.AsElementId() ?? ElementId.InvalidElementId,
        column.get_Parameter(BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM)?.AsDouble() ?? 0,
        0);

    /// <summary>Base and top of a wall.</summary>
    public static VerticalExtent WallExtent(Wall wall) => new(
        wall.get_Parameter(BuiltInParameter.WALL_BASE_CONSTRAINT)?.AsElementId() ?? wall.LevelId,
        wall.get_Parameter(BuiltInParameter.WALL_BASE_OFFSET)?.AsDouble() ?? 0,
        wall.get_Parameter(BuiltInParameter.WALL_HEIGHT_TYPE)?.AsElementId() ?? ElementId.InvalidElementId,
        wall.get_Parameter(BuiltInParameter.WALL_TOP_OFFSET)?.AsDouble() ?? 0,
        wall.get_Parameter(BuiltInParameter.WALL_USER_HEIGHT_PARAM)?.AsDouble() ?? 0);

    /// <summary>The column's structural material (instance first, then type), or invalid.</summary>
    public static ElementId ColumnMaterial(FamilyInstance column)
    {
        var id = column.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM)?.AsElementId();
        if (id is not null && id != ElementId.InvalidElementId)
        {
            return id;
        }

        return column.Symbol?.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
    }

    /// <summary>The material of a wall type's structural layer (or its only layer), or invalid.</summary>
    public static ElementId WallTypeMaterial(WallType type)
    {
        if (type.GetCompoundStructure() is not { LayerCount: > 0 } structure)
        {
            return ElementId.InvalidElementId;
        }

        var index = structure.StructuralMaterialIndex;
        return structure.GetMaterialId(index >= 0 && index < structure.LayerCount ? index : 0);
    }

    /// <summary>A material's name, or null.</summary>
    public static string? MaterialName(Document document, ElementId id) =>
        id != ElementId.InvalidElementId ? document.GetElement(id)?.Name : null;

    /// <summary>Every basic wall type, as the resolver sees it.</summary>
    public static List<WallTypeInfo> WallTypes(Document document) =>
        new FilteredElementCollector(document).OfClass(typeof(WallType)).Cast<WallType>()
            .Where(t => t.Kind == WallKind.Basic)
            .Select(t => new WallTypeInfo(t.Id.Value, t.Name, t.Width, MaterialName(document, WallTypeMaterial(t))))
            .ToList();

    /// <summary>Every structural column type whose family has readable width and depth parameters.</summary>
    public static List<ColumnTypeInfo> ColumnTypes(Document document, ColumnWallSettings settings)
    {
        var result = new List<ColumnTypeInfo>();
        foreach (var symbol in new FilteredElementCollector(document).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_StructuralColumns).Cast<FamilySymbol>())
        {
            if (SizeParameter(symbol, settings.ColumnWidthParameters) is { } b && SizeParameter(symbol, settings.ColumnDepthParameters) is { } h)
            {
                var material = symbol.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM)?.AsElementId() ?? ElementId.InvalidElementId;
                result.Add(new ColumnTypeInfo(symbol.Id.Value, symbol.Name, symbol.FamilyName, b.AsDouble(), h.AsDouble(), MaterialName(document, material)));
            }
        }

        return result;
    }

    /// <summary>The first of <paramref name="names"/> that is a length type parameter of <paramref name="symbol"/>.</summary>
    public static Parameter? SizeParameter(FamilySymbol symbol, IEnumerable<string> names) =>
        names.Select(symbol.LookupParameter).FirstOrDefault(p => p is { StorageType: StorageType.Double });

    /// <summary>How many structural framing elements touch the element's bounding box (beams framing into it).</summary>
    public static int FramingTouching(Element element)
    {
        if (element.get_BoundingBox(null) is not { } box)
        {
            return 0;
        }

        var margin = new XYZ(0.01, 0.01, 0.01);
        var filter = new BoundingBoxIntersectsFilter(new Outline(box.Min - margin, box.Max + margin));
        return new FilteredElementCollector(element.Document).OfCategory(BuiltInCategory.OST_StructuralFraming)
            .WhereElementIsNotElementType().WherePasses(filter).GetElementCount();
    }

    /// <summary>True when an analytical element is associated with <paramref name="element"/>.</summary>
    public static bool HasAnalytical(Element element)
    {
        var manager = AnalyticalToPhysicalAssociationManager.GetAnalyticalToPhysicalAssociationManager(element.Document);
        return manager is not null && manager.GetAssociatedElementId(element.Id) is { } id && id != ElementId.InvalidElementId;
    }

    private static IEnumerable<Solid> Solids(GeometryElement? geometry, Transform transform)
    {
        if (geometry is null)
        {
            yield break;
        }

        foreach (var item in geometry)
        {
            switch (item)
            {
                case Solid { Volume: > 0 } solid:
                    yield return transform.IsIdentity ? solid : SolidUtils.CreateTransformed(solid, transform);
                    break;
                case GeometryInstance instance:
                    foreach (var nested in Solids(instance.GetInstanceGeometry(), transform))
                    {
                        yield return nested;
                    }

                    break;
            }
        }
    }

    private static (List<Point2> Plan, double MinZ, double MaxZ) Points(IEnumerable<Solid> solids, Transform transform)
    {
        var plan = new List<Point2>();
        double minZ = double.MaxValue, maxZ = double.MinValue;
        foreach (var solid in solids)
        {
            foreach (Edge edge in solid.Edges)
            {
                foreach (var local in edge.Tessellate())
                {
                    var p = transform.OfPoint(local);
                    plan.Add(new Point2(p.X, p.Y));
                    minZ = Math.Min(minZ, p.Z);
                    maxZ = Math.Max(maxZ, p.Z);
                }
            }
        }

        return (plan, minZ, maxZ);
    }

    private static Point2 Centre(List<Point2> points) =>
        points.Count == 0 ? Point2.Zero : new Point2(points.Average(p => p.X), points.Average(p => p.Y));

    private static bool Inside(Point2 point, BoundingBoxXYZ box) =>
        point.X >= box.Min.X - 1e-6 && point.X <= box.Max.X + 1e-6 && point.Y >= box.Min.Y - 1e-6 && point.Y <= box.Max.Y + 1e-6;
}
