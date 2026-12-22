using System.Text.Json.Serialization;

namespace AnonGee.Core.ColumnWall;

/// <summary>What a new structural wall's Structural Usage is set to.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<WallUsage>))]
public enum WallUsage
{
    /// <summary>Bearing.</summary>
    Bearing = 1,

    /// <summary>Shear: the usual reason a column becomes a wall.</summary>
    Shear = 2,

    /// <summary>Structural combined.</summary>
    Combined = 3,
}

/// <summary>What Convert Column does with elements inside model groups.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<GroupMode>))]
public enum GroupMode
{
    /// <summary>Grouped elements are skipped and reported. Groups are never touched.</summary>
    Skip,

    /// <summary>
    /// Grouped elements only, from one group instance (the first selected): the new elements are
    /// built over the old ones without ungrouping or deleting anything, and the user finishes in
    /// Edit Group (delete the old members, Add the new ones). The group is never regrouped, so its
    /// origin cannot move.
    /// </summary>
    Guided,
}

/// <summary>Convert Column options, remembered between sessions.</summary>
/// <remarks>
/// Defaults follow the version 1 scope agreed with Akshad on 2026-12-22: missing types are
/// created from a name pattern, walls up to 4 × their thickness may become columns, a backup copy
/// is saved before the originals are deleted.
/// </remarks>
public sealed class ColumnWallSettings
{
    /// <summary>Name of a wall type created for a column; tokens in <see cref="ColumnWallTypes.TypeNameTokens"/>.</summary>
    public string WallTypeNamePattern { get; set; } = "SW {t}";

    /// <summary>Name of a column type created for a wall; tokens in <see cref="ColumnWallTypes.TypeNameTokens"/>.</summary>
    public string ColumnTypeNamePattern { get; set; } = "C {b}x{h}";

    /// <summary>Create a missing target type from the name pattern. Off blocks elements without a matching type.</summary>
    public bool CreateMissingTypes { get; set; } = true;

    /// <summary>Only reuse a target type whose structural material matches the source's.</summary>
    public bool MatchMaterial { get; set; } = true;

    /// <summary>How close a target type's size must be to count as the same, mm.</summary>
    public double SizeToleranceMm { get; set; } = 0.5;

    /// <summary>
    /// How far a column's volume may differ from its bounding rectangle × height and still count
    /// as rectangular (0.01 = 1 %). L, T and round sections fall well outside this.
    /// </summary>
    public double RectangularTolerance { get; set; } = 0.01;

    /// <summary>A wall qualifies to become a column when its length is at most this many times its thickness.</summary>
    public double MaxWallLengthRatio { get; set; } = 4.0;

    /// <summary>
    /// When set, a column only becomes a wall if its long side is at least this many times its
    /// short side. Null converts every ticked column.
    /// </summary>
    public double? MinColumnRatio { get; set; }

    /// <summary>Structural Usage of a new wall.</summary>
    public WallUsage WallUsage { get; set; } = WallUsage.Shear;

    /// <summary>Column family type parameters read as the section width, first match wins.</summary>
    public List<string> ColumnWidthParameters { get; set; } = ["b", "Width", "B", "w"];

    /// <summary>Column family type parameters read as the section depth, first match wins.</summary>
    public List<string> ColumnDepthParameters { get; set; } = ["h", "Depth", "H", "d", "D"];

    /// <summary>Family to duplicate a new column type from. Empty: the first rectangular structural column family.</summary>
    public string SeedColumnFamily { get; set; } = string.Empty;

    /// <summary>
    /// Text parameter that receives "old UniqueId | old IFC GUID" on the new element, when the
    /// model has it. The run report keeps the same map either way.
    /// </summary>
    public string TraceParameterName { get; set; } = "AnonGee Source";

    /// <summary>What happens to elements inside model groups.</summary>
    public GroupMode GroupMode { get; set; } = GroupMode.Skip;

    /// <summary>Copy the model file into "AnonGee backups" next to it before anything changes.</summary>
    public bool BackupBeforeRun { get; set; } = true;

    /// <summary>Keep Revit warning dialogs out of the run.</summary>
    public bool SwallowWarnings { get; set; } = true;

    /// <summary>Select the new elements when the run ends.</summary>
    public bool SelectResultsAfterRun { get; set; } = true;
}
