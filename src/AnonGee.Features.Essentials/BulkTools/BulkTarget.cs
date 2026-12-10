using AnonGee.Core.Text;

namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>The kinds of named element the Bulk tools work on.</summary>
public enum BulkTarget
{
    /// <summary>Views (plans, sections, 3D, schedules, legends...), not templates or sheets.</summary>
    Views,

    /// <summary>Sheets (<c>ViewSheet</c>); the sheet name, not its number.</summary>
    Sheets,

    /// <summary>Loadable and in-place families.</summary>
    Families,

    /// <summary>Family and system types (<c>ElementType</c>), unique within their family.</summary>
    FamilyTypes,

    /// <summary>Levels.</summary>
    Levels,

    /// <summary>Grids.</summary>
    Grids,

    /// <summary>Rooms; names may repeat.</summary>
    Rooms,

    /// <summary>Materials.</summary>
    Materials,

    /// <summary>View filters, rule-based and selection.</summary>
    Filters,

    /// <summary>View templates.</summary>
    ViewTemplates,

    /// <summary>Line patterns (<c>LinePatternElement</c>).</summary>
    LinePatterns,

    /// <summary>Fill patterns (<c>FillPatternElement</c>).</summary>
    FillPatterns,

    /// <summary>Line styles: subcategories of the Lines category.</summary>
    LineStyles,

    /// <summary>User worksets of a workshared model. Rename only.</summary>
    Worksets,

    /// <summary>Project, shared and global parameters (<c>ParameterElement</c>).</summary>
    Parameters,
}

/// <summary>The words and rules each Bulk tool uses for its target.</summary>
/// <param name="Target">Which elements.</param>
/// <param name="Noun">Singular, lower case: "line style".</param>
/// <param name="Plural">Plural, lower case: "line styles".</param>
/// <param name="Title">Title case plural: "Line Styles".</param>
/// <param name="Scope">Where Revit requires the names to be unique.</param>
/// <param name="CanDelete">False when Bulk Delete does not offer the kind.</param>
public sealed record BulkTargetInfo(BulkTarget Target, string Noun, string Plural, string Title, NameScope Scope = NameScope.Unique, bool CanDelete = true)
{
    /// <summary>
    /// The kinds shown first in the drop-down until the user's own use says otherwise:
    /// the ones a BIM coordinator renames most.
    /// </summary>
    public static IReadOnlyList<BulkTarget> DefaultFrequent { get; } = [BulkTarget.Views, BulkTarget.Sheets, BulkTarget.FamilyTypes];

    /// <summary>Every kind, in drop-down order.</summary>
    public static IReadOnlyList<BulkTargetInfo> All { get; } = Enum.GetValues<BulkTarget>().Select(For).ToList();

    /// <summary>The description of <paramref name="target"/>.</summary>
    public static BulkTargetInfo For(BulkTarget target) => target switch
    {
        BulkTarget.Views => new(target, "view", "views", "Views"),
        BulkTarget.Sheets => new(target, "sheet", "sheets", "Sheets"),
        BulkTarget.Families => new(target, "family", "families", "Families"),
        BulkTarget.FamilyTypes => new(target, "type", "types", "Family Types", NameScope.UniqueWithinDetail),
        BulkTarget.Levels => new(target, "level", "levels", "Levels"),
        BulkTarget.Grids => new(target, "grid", "grids", "Grids"),
        BulkTarget.Rooms => new(target, "room", "rooms", "Rooms", NameScope.Free),
        BulkTarget.Materials => new(target, "material", "materials", "Materials"),
        BulkTarget.Filters => new(target, "filter", "filters", "View Filters"),
        BulkTarget.ViewTemplates => new(target, "view template", "view templates", "View Templates"),
        BulkTarget.LinePatterns => new(target, "line pattern", "line patterns", "Line Patterns"),
        BulkTarget.FillPatterns => new(target, "fill pattern", "fill patterns", "Fill Patterns"),
        BulkTarget.LineStyles => new(target, "line style", "line styles", "Line Styles"),
        BulkTarget.Worksets => new(target, "workset", "worksets", "Worksets", CanDelete: false),
        BulkTarget.Parameters => new(target, "parameter", "parameters", "Parameters"),
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
    };
}
