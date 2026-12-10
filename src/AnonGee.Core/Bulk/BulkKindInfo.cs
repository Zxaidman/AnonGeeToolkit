using AnonGee.Core.Text;

namespace AnonGee.Core.Bulk;

/// <summary>What a Bulk tool may do with one kind of element.</summary>
[Flags]
public enum BulkCapabilities
{
    /// <summary>Nothing.</summary>
    None = 0,

    /// <summary>Bulk Rename.</summary>
    Rename = 1 << 0,

    /// <summary>Bulk Delete.</summary>
    Delete = 1 << 1,

    /// <summary>Bulk Purge and Cleanup offers the unused ones.</summary>
    Purge = 1 << 2,

    /// <summary>Bulk Renumber.</summary>
    Renumber = 1 << 3,

    /// <summary>Bulk Duplicate and Copy.</summary>
    Duplicate = 1 << 4,

    /// <summary>Bulk Parameter Edit.</summary>
    EditParameters = 1 << 5,

    /// <summary>Bulk Workset Assign (model elements).</summary>
    AssignWorkset = 1 << 6,

    /// <summary>Bulk View Template Apply: the kind is what gets applied to views (templates, filters).</summary>
    ApplyToViews = 1 << 7,
}

/// <summary>
/// One kind of element the Bulk tools work on, and the words every window uses for it.
/// </summary>
/// <remarks>
/// Kinds are identified by <see cref="Key"/>, a stable string, rather than an enum, so a new kind
/// is one registration in the Revit layer and no switch statement grows. Keys are also what the
/// most-used ranking saves, so never rename one (see <see cref="BulkKinds"/>).
/// </remarks>
/// <param name="Key">Stable identifier, saved in settings: "Views".</param>
/// <param name="Noun">Singular, lower case: "line style".</param>
/// <param name="Plural">Plural, lower case: "line styles".</param>
/// <param name="Title">Title case plural for the drop-down: "Line Styles".</param>
/// <param name="Scope">Where Revit requires names to be unique.</param>
/// <param name="Capabilities">Which Bulk tools offer this kind.</param>
public sealed record BulkKindInfo(
    string Key, string Noun, string Plural, string Title, NameScope Scope, BulkCapabilities Capabilities)
{
    /// <summary>True when every flag of <paramref name="capability"/> is set.</summary>
    public bool Can(BulkCapabilities capability) => capability != BulkCapabilities.None && (Capabilities & capability) == capability;

    /// <inheritdoc />
    public override string ToString() => Title;
}
