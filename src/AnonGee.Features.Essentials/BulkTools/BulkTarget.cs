namespace AnonGee.Features.Essentials.BulkTools;

/// <summary>The kinds of named element the Bulk tools work on.</summary>
public enum BulkTarget
{
    /// <summary>Fill patterns (<c>FillPatternElement</c>).</summary>
    FillPatterns,

    /// <summary>Line patterns (<c>LinePatternElement</c>).</summary>
    LinePatterns,

    /// <summary>Line styles: subcategories of the Lines category.</summary>
    LineStyles,
}

/// <summary>The words each Bulk tool uses for its target.</summary>
/// <param name="Target">Which elements.</param>
/// <param name="Noun">Singular, lower case: "line style".</param>
/// <param name="Plural">Plural, lower case: "line styles".</param>
/// <param name="Title">Title case plural: "Line Styles".</param>
public sealed record BulkTargetInfo(BulkTarget Target, string Noun, string Plural, string Title)
{
    /// <summary>The description of <paramref name="target"/>.</summary>
    public static BulkTargetInfo For(BulkTarget target) => target switch
    {
        BulkTarget.FillPatterns => new(target, "fill pattern", "fill patterns", "Fill Patterns"),
        BulkTarget.LinePatterns => new(target, "line pattern", "line patterns", "Line Patterns"),
        BulkTarget.LineStyles => new(target, "line style", "line styles", "Line Styles"),
        _ => throw new ArgumentOutOfRangeException(nameof(target), target, null),
    };
}
