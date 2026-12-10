using System.Text.Json.Serialization;

namespace AnonGee.Core.Slabs;

/// <summary>How a converted slab's type is chosen.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<TypeNameMode>))]
public enum TypeNameMode
{
    /// <summary>The target type carries the source type's name verbatim; reused if it exists, else created.</summary>
    Same,

    /// <summary>Prefix/suffix rules, then identical layers, then thickness within tolerance, then create.</summary>
    Convention,
}

/// <summary>Prefix/suffix rewriting for <see cref="TypeNameMode.Convention"/>.</summary>
public sealed class TypeNameRule
{
    /// <summary>The first matching prefix (case-insensitive) is removed from the source name.</summary>
    public List<string> StripPrefixes { get; set; } = [];

    /// <summary>The first matching suffix (case-insensitive) is removed from the source name.</summary>
    public List<string> StripSuffixes { get; set; } = [];

    /// <summary>Added in front of the stripped name.</summary>
    public string Prefix { get; set; } = string.Empty;

    /// <summary>Added after the stripped name.</summary>
    public string Suffix { get; set; } = string.Empty;
}

/// <summary>
/// Convert Floor options, remembered between sessions. Defaults are those of
/// <c>slab_convert_config.json</c> shipped with Convert Slab 1.4.1.
/// </summary>
public sealed class SlabConvertSettings
{
    /// <summary>Type naming mode.</summary>
    public TypeNameMode TypeNameMode { get; set; } = TypeNameMode.Same;

    /// <summary>Convert slabs inside model groups (ungroup, convert, regroup). Off skips grouped slabs.</summary>
    public bool GroupsEnabled { get; set; } = true;

    /// <summary>
    /// Allow converting inside a group type placed more than once. Regrouping makes a new type,
    /// so the group type splits; off blocks those slabs (the Python "block" default).
    /// </summary>
    public bool AllowSplittingGroups { get; set; }

    /// <summary>Thickness match tolerance for <see cref="TypeNameMode.Convention"/>, mm.</summary>
    public double ThicknessToleranceMm { get; set; } = 0.5;

    /// <summary>In convention mode, only accept a type with identical layers (no thickness match).</summary>
    public bool RequireIdenticalLayers { get; set; }

    /// <summary>Create a missing target type by duplicating a seed type of the target category.</summary>
    public bool CreateMissingTypes { get; set; } = true;

    /// <summary>Keep Revit warning dialogs out of the run.</summary>
    public bool SwallowWarnings { get; set; } = true;

    /// <summary>Select the new slabs when the run ends.</summary>
    public bool SelectResultsAfterRun { get; set; } = true;

    /// <summary>Naming rule for floors becoming foundation slabs.</summary>
    public TypeNameRule FloorToFoundation { get; set; } = new()
    {
        StripPrefixes = ["FLR_", "FLR-", "FLOOR_", "SLAB_"],
        Prefix = "FND_",
    };

    /// <summary>Naming rule for foundation slabs becoming floors.</summary>
    public TypeNameRule FoundationToFloor { get; set; } = new()
    {
        StripPrefixes = ["FND_", "FND-", "FOUNDATION_", "FOOTING_"],
        Prefix = "FLR_",
    };

    /// <summary>The naming rule for converting a slab of <paramref name="from"/> kind.</summary>
    public TypeNameRule RuleFor(SlabKind from) => from == SlabKind.Floor ? FloorToFoundation : FoundationToFloor;
}
