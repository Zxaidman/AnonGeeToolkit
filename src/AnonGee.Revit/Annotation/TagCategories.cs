using Autodesk.Revit.DB;

namespace AnonGee.Revit.Annotation;

/// <summary>How an element category is tagged.</summary>
public enum TagKind
{
    /// <summary>An <see cref="IndependentTag"/> (doors, walls, equipment, ...).</summary>
    Independent,

    /// <summary>A room tag.</summary>
    Room,

    /// <summary>A space tag.</summary>
    Space,

    /// <summary>An area tag (area plans only).</summary>
    Area,
}

/// <summary>
/// The element categories Tag and Annotate can tag, and the tag category each one uses.
/// </summary>
/// <remarks>
/// Revit has no API for "the tag category of a category", so the common pairs are listed
/// here. Adding a pair is a minor change; the build fails if a category name does not exist
/// in one of the supported Revit versions.
/// </remarks>
public static class TagCategories
{
    private static readonly Dictionary<BuiltInCategory, (BuiltInCategory Tag, TagKind Kind)> Pairs = new()
    {
        [BuiltInCategory.OST_Doors] = (BuiltInCategory.OST_DoorTags, TagKind.Independent),
        [BuiltInCategory.OST_Windows] = (BuiltInCategory.OST_WindowTags, TagKind.Independent),
        [BuiltInCategory.OST_Walls] = (BuiltInCategory.OST_WallTags, TagKind.Independent),
        [BuiltInCategory.OST_Floors] = (BuiltInCategory.OST_FloorTags, TagKind.Independent),
        [BuiltInCategory.OST_Ceilings] = (BuiltInCategory.OST_CeilingTags, TagKind.Independent),
        [BuiltInCategory.OST_Roofs] = (BuiltInCategory.OST_RoofTags, TagKind.Independent),
        [BuiltInCategory.OST_Furniture] = (BuiltInCategory.OST_FurnitureTags, TagKind.Independent),
        [BuiltInCategory.OST_FurnitureSystems] = (BuiltInCategory.OST_FurnitureSystemTags, TagKind.Independent),
        [BuiltInCategory.OST_Casework] = (BuiltInCategory.OST_CaseworkTags, TagKind.Independent),
        [BuiltInCategory.OST_GenericModel] = (BuiltInCategory.OST_GenericModelTags, TagKind.Independent),
        [BuiltInCategory.OST_SpecialityEquipment] = (BuiltInCategory.OST_SpecialityEquipmentTags, TagKind.Independent),
        [BuiltInCategory.OST_PlumbingFixtures] = (BuiltInCategory.OST_PlumbingFixtureTags, TagKind.Independent),
        [BuiltInCategory.OST_MechanicalEquipment] = (BuiltInCategory.OST_MechanicalEquipmentTags, TagKind.Independent),
        [BuiltInCategory.OST_ElectricalEquipment] = (BuiltInCategory.OST_ElectricalEquipmentTags, TagKind.Independent),
        [BuiltInCategory.OST_ElectricalFixtures] = (BuiltInCategory.OST_ElectricalFixtureTags, TagKind.Independent),
        [BuiltInCategory.OST_LightingFixtures] = (BuiltInCategory.OST_LightingFixtureTags, TagKind.Independent),
        [BuiltInCategory.OST_DuctTerminal] = (BuiltInCategory.OST_DuctTerminalTags, TagKind.Independent),
        [BuiltInCategory.OST_Sprinklers] = (BuiltInCategory.OST_SprinklerTags, TagKind.Independent),
        [BuiltInCategory.OST_DuctCurves] = (BuiltInCategory.OST_DuctTags, TagKind.Independent),
        [BuiltInCategory.OST_PipeCurves] = (BuiltInCategory.OST_PipeTags, TagKind.Independent),
        [BuiltInCategory.OST_CableTray] = (BuiltInCategory.OST_CableTrayTags, TagKind.Independent),
        [BuiltInCategory.OST_Conduit] = (BuiltInCategory.OST_ConduitTags, TagKind.Independent),
        [BuiltInCategory.OST_StructuralColumns] = (BuiltInCategory.OST_StructuralColumnTags, TagKind.Independent),
        [BuiltInCategory.OST_StructuralFraming] = (BuiltInCategory.OST_StructuralFramingTags, TagKind.Independent),
        [BuiltInCategory.OST_StructuralFoundation] = (BuiltInCategory.OST_StructuralFoundationTags, TagKind.Independent),
        [BuiltInCategory.OST_Rebar] = (BuiltInCategory.OST_RebarTags, TagKind.Independent),
        [BuiltInCategory.OST_Stairs] = (BuiltInCategory.OST_StairsTags, TagKind.Independent),
        [BuiltInCategory.OST_StairsRailing] = (BuiltInCategory.OST_StairsRailingTags, TagKind.Independent),
        [BuiltInCategory.OST_Parking] = (BuiltInCategory.OST_ParkingTags, TagKind.Independent),
        [BuiltInCategory.OST_Planting] = (BuiltInCategory.OST_PlantingTags, TagKind.Independent),
        [BuiltInCategory.OST_CurtainWallPanels] = (BuiltInCategory.OST_CurtainWallPanelTags, TagKind.Independent),
        [BuiltInCategory.OST_Rooms] = (BuiltInCategory.OST_RoomTags, TagKind.Room),
        [BuiltInCategory.OST_MEPSpaces] = (BuiltInCategory.OST_MEPSpaceTags, TagKind.Space),
        [BuiltInCategory.OST_Areas] = (BuiltInCategory.OST_AreaTags, TagKind.Area),
    };

    /// <summary>Every category this tool can tag.</summary>
    public static IEnumerable<BuiltInCategory> Taggable => Pairs.Keys;

    /// <summary>The tag category and kind for <paramref name="category"/>, or null when it can't be tagged here.</summary>
    public static (BuiltInCategory Tag, TagKind Kind)? For(BuiltInCategory category) =>
        Pairs.TryGetValue(category, out var pair) ? pair : null;
}
