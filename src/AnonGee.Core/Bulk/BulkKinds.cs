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
#pragma warning restore CS1591

    private const BulkCapabilities RenameDelete = BulkCapabilities.Rename | BulkCapabilities.Delete;

    /// <summary>Every built-in kind, in drop-down order.</summary>
    public static IReadOnlyList<BulkKindInfo> All { get; } =
    [
        new(Views, "view", "views", "Views", NameScope.Unique, RenameDelete | BulkCapabilities.Duplicate | BulkCapabilities.Purge | BulkCapabilities.EditParameters),
        new(Sheets, "sheet", "sheets", "Sheets", NameScope.Unique, RenameDelete | BulkCapabilities.Duplicate | BulkCapabilities.Renumber | BulkCapabilities.EditParameters),
        new(Families, "family", "families", "Families", NameScope.Unique, RenameDelete | BulkCapabilities.Purge),
        new(FamilyTypes, "type", "types", "Family Types", NameScope.UniqueWithinDetail, RenameDelete | BulkCapabilities.Purge | BulkCapabilities.EditParameters),
        new(Levels, "level", "levels", "Levels", NameScope.Unique, RenameDelete | BulkCapabilities.Renumber),
        new(Grids, "grid", "grids", "Grids", NameScope.Unique, RenameDelete | BulkCapabilities.Renumber),
        new(Rooms, "room", "rooms", "Rooms", NameScope.Free, RenameDelete | BulkCapabilities.Renumber | BulkCapabilities.EditParameters),
        new(Doors, "door", "doors", "Doors", NameScope.Free, BulkCapabilities.Renumber | BulkCapabilities.EditParameters),
        new(Windows, "window", "windows", "Windows", NameScope.Free, BulkCapabilities.Renumber | BulkCapabilities.EditParameters),
        new(Materials, "material", "materials", "Materials", NameScope.Unique, RenameDelete | BulkCapabilities.Purge),
        new(Filters, "filter", "filters", "View Filters", NameScope.Unique, RenameDelete | BulkCapabilities.Purge),
        new(ViewTemplates, "view template", "view templates", "View Templates", NameScope.Unique, RenameDelete | BulkCapabilities.Purge | BulkCapabilities.Duplicate),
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
