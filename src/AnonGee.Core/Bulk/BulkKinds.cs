using AnonGee.Core.Text;

namespace AnonGee.Core.Bulk;

/// <summary>
/// The built-in element kinds. Keys equal the names of the 3.0.0-alpha <c>BulkTarget</c> enum, so the
/// usage counts users already saved keep ranking the drop-down.
/// </summary>
public static class BulkKinds
{
#pragma warning disable CS1591 // The constants are their own documentation.
    public const string Views = nameof(Views);
    public const string Sheets = nameof(Sheets);
    public const string Families = nameof(Families);
    public const string FamilyTypes = nameof(FamilyTypes);
    public const string Levels = nameof(Levels);
    public const string Grids = nameof(Grids);
    public const string Rooms = nameof(Rooms);
    public const string Materials = nameof(Materials);
    public const string Filters = nameof(Filters);
    public const string ViewTemplates = nameof(ViewTemplates);
    public const string LinePatterns = nameof(LinePatterns);
    public const string FillPatterns = nameof(FillPatterns);
    public const string LineStyles = nameof(LineStyles);
    public const string Worksets = nameof(Worksets);
    public const string Parameters = nameof(Parameters);
    public const string Doors = nameof(Doors);
    public const string Windows = nameof(Windows);
    public const string TextTypes = nameof(TextTypes);
    public const string DimensionTypes = nameof(DimensionTypes);
    public const string Walls = nameof(Walls);
    public const string Floors = nameof(Floors);
    public const string Ceilings = nameof(Ceilings);
    public const string Roofs = nameof(Roofs);
    public const string Columns = nameof(Columns);
    public const string StructuralFraming = nameof(StructuralFraming);
    public const string Foundations = nameof(Foundations);
    public const string Furniture = nameof(Furniture);
    public const string GenericModels = nameof(GenericModels);
    public const string Selection = nameof(Selection);
    public const string ActiveView = nameof(ActiveView);
    public const string ModelElements = nameof(ModelElements);
#pragma warning restore CS1591

    private const BulkCapabilities RenameDelete = BulkCapabilities.Rename | BulkCapabilities.Delete;
    private const BulkCapabilities ModelElement = BulkCapabilities.EditParameters | BulkCapabilities.AssignWorkset;

    /// <summary>Every built-in kind, in drop-down order.</summary>
    public static IReadOnlyList<BulkKindInfo> All { get; } =
    [
        new(Views, "view", "views", "Views", NameScope.Unique, RenameDelete | BulkCapabilities.Duplicate | BulkCapabilities.Purge | BulkCapabilities.EditParameters),
        new(Sheets, "sheet", "sheets", "Sheets", NameScope.Unique, RenameDelete | BulkCapabilities.Duplicate | BulkCapabilities.Renumber | BulkCapabilities.EditParameters),
        new(Families, "family", "families", "Families", NameScope.Unique, RenameDelete | BulkCapabilities.Purge),
        new(FamilyTypes, "type", "types", "Family Types", NameScope.UniqueWithinDetail, RenameDelete | BulkCapabilities.Purge | BulkCapabilities.EditParameters),
        new(Levels, "level", "levels", "Levels", NameScope.Unique, RenameDelete | BulkCapabilities.Renumber),
        new(Grids, "grid", "grids", "Grids", NameScope.Unique, RenameDelete | BulkCapabilities.Renumber),
        new(Rooms, "room", "rooms", "Rooms", NameScope.Free, RenameDelete | BulkCapabilities.Renumber | ModelElement),
        new(Doors, "door", "doors", "Doors", NameScope.Free, BulkCapabilities.Renumber | ModelElement),
        new(Windows, "window", "windows", "Windows", NameScope.Free, BulkCapabilities.Renumber | ModelElement),
        new(Walls, "wall", "walls", "Walls", NameScope.Free, ModelElement),
        new(Floors, "floor", "floors", "Floors", NameScope.Free, ModelElement),
        new(Ceilings, "ceiling", "ceilings", "Ceilings", NameScope.Free, ModelElement),
        new(Roofs, "roof", "roofs", "Roofs", NameScope.Free, ModelElement),
        new(Columns, "column", "columns", "Columns", NameScope.Free, ModelElement),
        new(StructuralFraming, "beam", "beams", "Structural Framing", NameScope.Free, ModelElement),
        new(Foundations, "foundation", "foundations", "Foundations", NameScope.Free, ModelElement),
        new(Furniture, "furniture item", "furniture items", "Furniture", NameScope.Free, ModelElement),
        new(GenericModels, "generic model", "generic models", "Generic Models", NameScope.Free, ModelElement),
        // Mixed categories: what is selected, what the active view shows, every placed model element.
        new(Selection, "element", "elements", "Selected Elements", NameScope.Free, ModelElement),
        new(ActiveView, "element", "elements", "Elements in Active View", NameScope.Free, ModelElement),
        new(ModelElements, "element", "elements", "All Model Elements", NameScope.Free, ModelElement),
        new(Materials, "material", "materials", "Materials", NameScope.Unique, RenameDelete | BulkCapabilities.Purge),
        new(Filters, "filter", "filters", "View Filters", NameScope.Unique, RenameDelete | BulkCapabilities.Purge | BulkCapabilities.ApplyToViews),
        new(ViewTemplates, "view template", "view templates", "View Templates", NameScope.Unique, RenameDelete | BulkCapabilities.Purge | BulkCapabilities.Duplicate | BulkCapabilities.ApplyToViews),
        new(LinePatterns, "line pattern", "line patterns", "Line Patterns", NameScope.Unique, RenameDelete | BulkCapabilities.Purge),
        new(FillPatterns, "fill pattern", "fill patterns", "Fill Patterns", NameScope.Unique, RenameDelete | BulkCapabilities.Purge),
        new(LineStyles, "line style", "line styles", "Line Styles", NameScope.Unique, RenameDelete),
        new(TextTypes, "text type", "text types", "Text Types", NameScope.Unique, BulkCapabilities.Purge),
        new(DimensionTypes, "dimension type", "dimension types", "Dimension Types", NameScope.Unique, BulkCapabilities.Purge),
        new(Worksets, "workset", "worksets", "Worksets", NameScope.Unique, BulkCapabilities.Rename),
        new(Parameters, "parameter", "parameters", "Parameters", NameScope.Unique, RenameDelete),
    ];

    /// <summary>The kinds that support <paramref name="capability"/>, in drop-down order.</summary>
    public static IReadOnlyList<BulkKindInfo> With(BulkCapabilities capability) => All.Where(k => k.Can(capability)).ToList();

    /// <summary>The kind with <paramref name="key"/>.</summary>
    /// <exception cref="KeyNotFoundException">No built-in kind has that key.</exception>
    public static BulkKindInfo Get(string key) =>
        All.FirstOrDefault(k => string.Equals(k.Key, key, StringComparison.Ordinal))
        ?? throw new KeyNotFoundException($"No Bulk element kind \"{key}\".");
}
