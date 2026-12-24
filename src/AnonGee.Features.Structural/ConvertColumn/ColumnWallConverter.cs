using System.Globalization;
using AnonGee.Core.ColumnWall;
using AnonGee.Core.Diagnostics;
using AnonGee.Core.Slabs;
using AnonGee.Core.Text;
using AnonGee.Features.Structural.Swap;
using Autodesk.Revit.DB;
using Autodesk.Revit.DB.Structure;

namespace AnonGee.Features.Structural.ConvertColumn;

/// <summary>The outcome of converting one column or wall.</summary>
/// <param name="OldId">The source element's id.</param>
/// <param name="OldUniqueId">The source element's UniqueId.</param>
/// <param name="NewId">The new element's id, when it worked.</param>
/// <param name="NewUniqueId">The new element's UniqueId, when it worked.</param>
/// <param name="TargetType">The type it got.</param>
/// <param name="Notes">What was copied, created or corrected.</param>
internal sealed record ColumnWallResult(long OldId, string OldUniqueId, ElementId? NewId, string? NewUniqueId, string TargetType, IReadOnlyList<string> Notes)
{
    /// <summary>True when the new element exists.</summary>
    public bool Succeeded => NewId is not null;
}

/// <summary>Thrown inside an element's transaction to roll it back with a reason.</summary>
internal sealed class ColumnWallException(string message) : Exception(message);

/// <summary>
/// Rebuilds one column as a wall or one wall as a column. Runs inside the caller's transaction;
/// throws to roll it back.
/// </summary>
/// <remarks>
/// The order follows the agreed swap sequence: the original stays while the new element is built
/// in place and given its data; the original is deleted last (never, in guided group mode).
/// </remarks>
internal static class ColumnWallConverter
{
    internal const string ToolTitle = "Convert Column";

    /// <summary>
    /// Placement and identity the converter sets itself, so the generic copy must leave them. The
    /// IFC GUID stays with the old element: the new one gets its own, and the old one goes to the
    /// trace parameter (decision of 2026-12-22).
    /// </summary>
    private static readonly HashSet<string> NotCopied = new(StringComparer.Ordinal)
    {
        "IFC_GUID", "IFC_TYPE_GUID",
        "FAMILY_BASE_LEVEL_PARAM", "FAMILY_BASE_LEVEL_OFFSET_PARAM", "FAMILY_TOP_LEVEL_PARAM", "FAMILY_TOP_LEVEL_OFFSET_PARAM",
        "WALL_BASE_CONSTRAINT", "WALL_BASE_OFFSET", "WALL_HEIGHT_TYPE", "WALL_TOP_OFFSET", "WALL_USER_HEIGHT_PARAM",
        "WALL_KEY_REF_PARAM", "WALL_STRUCTURAL_USAGE_PARAM", "WALL_STRUCTURAL_SIGNIFICANT",
        "SLANTED_COLUMN_TYPE_PARAM", "STRUCTURAL_MATERIAL_PARAM", "INSTANCE_MOVES_WITH_GRID_PARAM",
    };

    /// <summary>A placed element further than this from where it should be is moved, ft (0.5 mm).</summary>
    private const double PlacementTolerance = 0.5 / 304.8;

    /// <summary>Converts the planned element; the source is deleted on success unless <paramref name="keepSource"/>.</summary>
    /// <exception cref="ColumnWallException">The conversion cannot complete; roll the transaction back.</exception>
    public static ColumnWallResult Convert(ColumnWallPlanContext context, ColumnWallSettings settings, bool keepSource)
    {
        var source = context.Source;
        var document = source.Document;
        var notes = new List<string>();
        var oldUniqueId = source.UniqueId;
        var oldIfcGuid = source.get_Parameter(BuiltInParameter.IFC_GUID)?.AsString();
        var wasPinned = source.Pinned;

        Element created = context.Plan.Kind == ColumnWallKind.Column
            ? BuildWall(context, settings, notes)
            : BuildColumn(context, settings, notes);

        // Data: every instance parameter with a counterpart, then placement again so it wins.
        var (copied, missed) = ElementParameters.CopyInstance(source, created, ToolTitle, NotCopied);
        notes.Add($"{copied} params copied");
        if (missed.Count > 0)
        {
            var names = missed.Distinct(StringComparer.Ordinal).Order(StringComparer.Ordinal).ToList();
            notes.Add($"{names.Count} param(s) had no counterpart: {string.Join(", ", names.Take(4))}");
        }

        SetExtent(created, context.Extent);
        document.Regenerate();
        Verify(context, created, notes);

        if (created.LookupParameter(settings.TraceParameterName) is { StorageType: StorageType.String, IsReadOnly: false } trace)
        {
            trace.Set(string.IsNullOrEmpty(oldIfcGuid) ? oldUniqueId : $"{oldUniqueId} | {oldIfcGuid}");
            notes.Add("source traced");
        }

        if (!keepSource)
        {
            if (wasPinned)
            {
                source.Pinned = false;
            }

            document.Delete(source.Id);
            document.Regenerate();
            var restored = SwapReader.RestoreJoins(created, context.Joins, ToolTitle);
            if (context.Joins.Count > 0)
            {
                notes.Add($"{restored}/{context.Joins.Count} joins restored");
            }

            if (wasPinned)
            {
                created.Pinned = true;
            }
        }
        else
        {
            notes.Add("original kept (finish in Edit Group)");
        }

        var typeName = document.GetElement(created.GetTypeId())?.Name ?? context.Plan.TargetTypeName;
        return new ColumnWallResult(context.Plan.Id, oldUniqueId, created.Id, created.UniqueId, typeName, notes);
    }

    /// <summary>"Column 123 → Wall 456" or "Column 123 failed".</summary>
    public static string Describe(ColumnWallKind kind, ColumnWallResult result) => result.NewId is { } id
        ? string.Create(CultureInfo.InvariantCulture, $"{kind.ShortName()} {result.OldId} → {kind.Opposite().ShortName()} {id.Value}")
        : string.Create(CultureInfo.InvariantCulture, $"{kind.ShortName()} {result.OldId}");

    private static Wall BuildWall(ColumnWallPlanContext context, ColumnWallSettings settings, List<string> notes)
    {
        var document = context.Source.Document;
        var line = ColumnWallGeometry.WallFrom(context.Section);
        var type = ResolveWallType(document, context, line.Thickness, notes);
        var extent = context.Extent;
        var baseLevel = document.GetElement(extent.BaseLevelId) as Level ?? throw new ColumnWallException("base level not found");
        var topLevel = document.GetElement(extent.TopLevelId) as Level ?? throw new ColumnWallException("top level not found");
        var height = topLevel.Elevation + extent.TopOffset - (baseLevel.Elevation + extent.BaseOffset);
        if (height <= 0)
        {
            throw new ColumnWallException("column has no height");
        }

        var curve = Line.CreateBound(new XYZ(line.Start.X, line.Start.Y, baseLevel.Elevation), new XYZ(line.End.X, line.End.Y, baseLevel.Elevation));
        var wall = Wall.Create(document, curve, type.Id, baseLevel.Id, height, extent.BaseOffset, false, true);

        // A column never joins walls at its ends; the wall that replaces it should not either,
        // or it would extend into its neighbours and change shape.
        WallUtils.DisallowWallJoinAtEnd(wall, 0);
        WallUtils.DisallowWallJoinAtEnd(wall, 1);
        if (wall.get_Parameter(BuiltInParameter.WALL_KEY_REF_PARAM) is { IsReadOnly: false } keyRef && keyRef.AsInteger() != (int)WallLocationLine.WallCenterline)
        {
            keyRef.Set((int)WallLocationLine.WallCenterline);
        }

        if (wall.get_Parameter(BuiltInParameter.WALL_STRUCTURAL_USAGE_PARAM) is { IsReadOnly: false } usage)
        {
            usage.Set((int)settings.WallUsage);
        }

        return wall;
    }

    private static FamilyInstance BuildColumn(ColumnWallPlanContext context, ColumnWallSettings settings, List<string> notes)
    {
        var document = context.Source.Document;
        var symbol = ResolveColumnType(document, context, settings, notes);
        var extent = context.Extent;
        var baseLevel = document.GetElement(extent.BaseLevelId) as Level ?? throw new ColumnWallException("base level not found");
        if (!symbol.IsActive)
        {
            symbol.Activate();
            document.Regenerate();
        }

        var centre = context.Section.Centre;
        var point = new XYZ(centre.X, centre.Y, baseLevel.Elevation);
        var column = document.Create.NewFamilyInstance(point, symbol, baseLevel, StructuralType.Column);
        var turn = context.Section.Angle + (context.QuarterTurn ? Math.PI / 2 : 0);
        if (Math.Abs(turn) > 1e-9)
        {
            ElementTransformUtils.RotateElement(document, column.Id, Line.CreateBound(point, point + XYZ.BasisZ), turn);
        }

        if (context.MaterialId != ElementId.InvalidElementId
            && column.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM) is { IsReadOnly: false } material
            && material.AsElementId() != context.MaterialId)
        {
            material.Set(context.MaterialId);
        }

        return column;
    }

    /// <summary>Sets base and top on the new element; an unconnected wall becomes a column topped by an offset from its base level.</summary>
    private static void SetExtent(Element created, VerticalExtent extent)
    {
        if (created is Wall wall)
        {
            Set(wall, BuiltInParameter.WALL_BASE_CONSTRAINT, extent.BaseLevelId);
            Set(wall, BuiltInParameter.WALL_BASE_OFFSET, extent.BaseOffset);
            Set(wall, BuiltInParameter.WALL_HEIGHT_TYPE, extent.TopLevelId);
            Set(wall, BuiltInParameter.WALL_TOP_OFFSET, extent.TopOffset);
            return;
        }

        var connected = extent.TopLevelId != ElementId.InvalidElementId;
        Set(created, BuiltInParameter.FAMILY_BASE_LEVEL_PARAM, extent.BaseLevelId);
        Set(created, BuiltInParameter.FAMILY_BASE_LEVEL_OFFSET_PARAM, extent.BaseOffset);
        Set(created, BuiltInParameter.FAMILY_TOP_LEVEL_PARAM, connected ? extent.TopLevelId : extent.BaseLevelId);
        Set(created, BuiltInParameter.FAMILY_TOP_LEVEL_OFFSET_PARAM, connected ? extent.TopOffset : extent.BaseOffset + extent.UnconnectedHeight);
    }

    /// <summary>
    /// Reads the new element back and corrects it: a quarter turn when the family's width runs
    /// the other way, a move when its centre is off. Anything still off is flagged for checking.
    /// </summary>
    private static void Verify(ColumnWallPlanContext context, Element created, List<string> notes)
    {
        var document = created.Document;
        var expected = context.Section;
        PlanSection? Read() => created switch
        {
            FamilyInstance column => ColumnWallReader.ReadColumnSection(column, 0.05, out _)?.Section,
            Wall wall => ColumnWallReader.ReadWallSection(wall, out _),
            _ => null,
        };

        if (Read() is not { } actual)
        {
            notes.Add("PLACEMENT NOT VERIFIED - check manually");
            return;
        }

        if (created is FamilyInstance { Location: LocationPoint point } && ColumnWallGeometry.IsQuarterTurned(expected, actual, PlacementTolerance))
        {
            ElementTransformUtils.RotateElement(document, created.Id, Line.CreateBound(point.Point, point.Point + XYZ.BasisZ), Math.PI / 2);
            document.Regenerate();
            notes.Add("turned 90° to match");
            actual = Read() ?? actual;
        }

        var (centreGap, _) = ColumnWallGeometry.Compare(expected, actual);
        if (centreGap > PlacementTolerance)
        {
            var shift = expected.Centre - actual.Centre;
            ElementTransformUtils.MoveElement(document, created.Id, new XYZ(shift.X, shift.Y, 0));
            document.Regenerate();
            notes.Add(string.Create(CultureInfo.InvariantCulture, $"moved {ColumnWallTypes.Mm(centreGap)} mm to match"));
            actual = Read() ?? actual;
        }

        var (gap, sizeGap) = ColumnWallGeometry.Compare(expected, actual);
        if (gap > PlacementTolerance || sizeGap > PlacementTolerance)
        {
            notes.Add(string.Create(CultureInfo.InvariantCulture,
                $"GEOMETRY DIFFERS (centre {ColumnWallTypes.Mm(gap)} mm, size {ColumnWallTypes.Mm(sizeGap)} mm) - verify"));
        }
    }

    private static WallType ResolveWallType(Document document, ColumnWallPlanContext context, double thickness, List<string> notes)
    {
        var resolution = context.Resolution ?? throw new ColumnWallException("no target type");
        if (resolution.Kind == TypeResolutionKind.Existing)
        {
            return document.GetElement(new ElementId(resolution.TypeId!.Value)) as WallType
                ?? throw new ColumnWallException($"type '{resolution.TargetName}' no longer exists");
        }

        // A type planned "to create" may have been created by an earlier element of this run.
        var basic = new FilteredElementCollector(document).OfClass(typeof(WallType)).Cast<WallType>().Where(t => t.Kind == WallKind.Basic).ToList();
        if (basic.FirstOrDefault(t => ElementNames.Same(t.Name, resolution.TargetName) && Math.Abs(t.Width - thickness) < PlacementTolerance) is { } earlier)
        {
            notes.Add("reused new type");
            return earlier;
        }

        var seed = basic.FirstOrDefault() ?? throw new ColumnWallException("no basic wall type to duplicate");
        var created = (WallType)seed.Duplicate(ElementNames.Unique(resolution.TargetName, basic.Select(t => t.Name)));
        created.SetCompoundStructure(CompoundStructure.CreateSingleLayerCompoundStructure(MaterialFunctionAssignment.Structure, thickness, context.MaterialId));
        notes.Add($"created type '{created.Name}'");
        return created;
    }

    private static FamilySymbol ResolveColumnType(Document document, ColumnWallPlanContext context, ColumnWallSettings settings, List<string> notes)
    {
        var resolution = context.Resolution ?? throw new ColumnWallException("no target type");
        if (resolution.Kind == TypeResolutionKind.Existing)
        {
            return document.GetElement(new ElementId(resolution.TypeId!.Value)) as FamilySymbol
                ?? throw new ColumnWallException($"type '{resolution.TargetName}' no longer exists");
        }

        var symbols = new FilteredElementCollector(document).OfClass(typeof(FamilySymbol)).OfCategory(BuiltInCategory.OST_StructuralColumns).Cast<FamilySymbol>()
            .Where(s => ColumnWallReader.SizeParameter(s, settings.ColumnWidthParameters) is not null && ColumnWallReader.SizeParameter(s, settings.ColumnDepthParameters) is not null)
            .ToList();
        var width = context.Section.Width;
        var depth = context.Section.Depth;
        if (symbols.FirstOrDefault(s => ElementNames.Same(s.Name, resolution.TargetName)
                && Math.Abs(ColumnWallReader.SizeParameter(s, settings.ColumnWidthParameters)!.AsDouble() - width) < PlacementTolerance
                && Math.Abs(ColumnWallReader.SizeParameter(s, settings.ColumnDepthParameters)!.AsDouble() - depth) < PlacementTolerance) is { } earlier)
        {
            notes.Add("reused new type");
            return earlier;
        }

        var seed = (string.IsNullOrWhiteSpace(settings.SeedColumnFamily)
                ? symbols.FirstOrDefault()
                : symbols.FirstOrDefault(s => ElementNames.Same(s.FamilyName, settings.SeedColumnFamily)))
            ?? throw new ColumnWallException(string.IsNullOrWhiteSpace(settings.SeedColumnFamily)
                ? "no rectangular structural column family loaded (load one with b and h type parameters)"
                : $"column family '{settings.SeedColumnFamily}' not loaded");
        var siblings = symbols.Where(s => s.Family.Id == seed.Family.Id).Select(s => s.Name);
        var created = (FamilySymbol)seed.Duplicate(ElementNames.Unique(resolution.TargetName, siblings));
        ColumnWallReader.SizeParameter(created, settings.ColumnWidthParameters)!.Set(width);
        ColumnWallReader.SizeParameter(created, settings.ColumnDepthParameters)!.Set(depth);
        if (context.MaterialId != ElementId.InvalidElementId
            && created.get_Parameter(BuiltInParameter.STRUCTURAL_MATERIAL_PARAM) is { IsReadOnly: false } material)
        {
            material.Set(context.MaterialId);
        }

        notes.Add($"created type '{created.FamilyName}: {created.Name}'");
        return created;
    }

    private static void Set(Element element, BuiltInParameter id, ElementId value)
    {
        if (element.get_Parameter(id) is { IsReadOnly: false } parameter && parameter.AsElementId() != value)
        {
            TrySet(() => parameter.Set(value), element, id);
        }
    }

    private static void Set(Element element, BuiltInParameter id, double value)
    {
        if (element.get_Parameter(id) is { IsReadOnly: false } parameter && Math.Abs(parameter.AsDouble() - value) > 1e-9)
        {
            TrySet(() => parameter.Set(value), element, id);
        }
    }

    private static void TrySet(Action set, Element element, BuiltInParameter id)
    {
        try
        {
            set();
        }
        catch (Autodesk.Revit.Exceptions.ApplicationException ex)
        {
            FileLog.Info($"{ToolTitle}: {id} not set on {element.Id.Value}: {ex.Message}");
        }
    }
}
