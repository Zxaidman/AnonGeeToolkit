namespace AnonGee.Core.ModelHealth;

/// <summary>How one check came out.</summary>
public enum HealthStatus
{
    /// <summary>Within the healthy range.</summary>
    Good,

    /// <summary>Between the healthy range and the problem threshold.</summary>
    Watch,

    /// <summary>At or past the problem threshold.</summary>
    Poor,

    /// <summary>Shown for information only, or could not be measured.</summary>
    Info,
}

/// <summary>
/// One check of the health score: what is measured, where "healthy" ends and "problem" starts,
/// and how much it counts.
/// </summary>
/// <remarks>
/// The penalty grows linearly from 0 at <see cref="GoodAtMost"/> to 1 at <see cref="PoorFrom"/>,
/// so a model just past a threshold is not punished like one ten times past it, and the score
/// moves smoothly as a model is cleaned up.
/// </remarks>
/// <param name="Key">Stable id (<see cref="HealthKeys"/>), used in settings and tests.</param>
/// <param name="Label">What is measured, as shown ("Warnings").</param>
/// <param name="GoodAtMost">Highest value that is still fully healthy.</param>
/// <param name="PoorFrom">Value from which the check is a problem. Must be above <paramref name="GoodAtMost"/>.</param>
/// <param name="Weight">Share of the score. 0 shows the value without scoring it.</param>
/// <param name="Advice">One sentence on why it matters and what to do.</param>
/// <param name="Unit">Optional unit shown after the value ("MB").</param>
public sealed record HealthRule(string Key, string Label, double GoodAtMost, double PoorFrom, double Weight, string Advice, string Unit = "")
{
    /// <summary>True when the rule only informs and never changes the score.</summary>
    public bool IsInformational => Weight <= 0;

    /// <summary>0 when healthy, rising linearly to 1 at <see cref="PoorFrom"/> and beyond.</summary>
    public double PenaltyOf(double value)
    {
        if (IsInformational || double.IsNaN(value) || value <= GoodAtMost)
        {
            return 0;
        }

        return PoorFrom <= GoodAtMost ? 1 : Math.Clamp((value - GoodAtMost) / (PoorFrom - GoodAtMost), 0, 1);
    }

    /// <summary>The status of <paramref name="value"/>.</summary>
    public HealthStatus StatusOf(double value)
    {
        if (IsInformational || double.IsNaN(value))
        {
            return HealthStatus.Info;
        }

        var penalty = PenaltyOf(value);
        return penalty <= 0 ? HealthStatus.Good : penalty >= 1 ? HealthStatus.Poor : HealthStatus.Watch;
    }

    /// <summary>"Aim for 100 or fewer" style guide text.</summary>
    public string Guide => IsInformational
        ? "For information"
        : GoodAtMost <= 0 ? "Aim for none" : $"Aim for {Format(GoodAtMost)}{(Unit.Length > 0 ? " " + Unit : string.Empty)} or fewer";

    private static string Format(double value) => value.ToString("#,##0.##", System.Globalization.CultureInfo.InvariantCulture);
}

/// <summary>Keys of the built-in checks.</summary>
public static class HealthKeys
{
    /// <summary>Revit warnings.</summary>
    public const string Warnings = "warnings";

    /// <summary>File size on disk in MB.</summary>
    public const string FileSize = "file-size";

    /// <summary>Elements Revit's Purge Unused would remove.</summary>
    public const string Purgeable = "purgeable";

    /// <summary>Placed in-place family instances.</summary>
    public const string InPlace = "in-place";

    /// <summary>Imported (not linked) CAD files.</summary>
    public const string CadImports = "cad-imports";

    /// <summary>CAD (linked or imported) placed in 3D rather than in one view.</summary>
    public const string CadIn3D = "cad-3d";

    /// <summary>Loaded families.</summary>
    public const string Families = "families";

    /// <summary>Families with no placed instance.</summary>
    public const string FamiliesNotPlaced = "families-not-placed";

    /// <summary>Views not placed on any sheet.</summary>
    public const string ViewsNotOnSheets = "views-not-on-sheets";

    /// <summary>Placed model and detail groups.</summary>
    public const string Groups = "groups";

    /// <summary>Raster image types.</summary>
    public const string Images = "images";

    /// <summary>Line patterns that came in with CAD ("IMPORT-...").</summary>
    public const string ImportedLinePatterns = "imported-line-patterns";

    /// <summary>Design options.</summary>
    public const string DesignOptions = "design-options";

    /// <summary>Model elements (instances), for scale.</summary>
    public const string Elements = "elements";
}

/// <summary>The built-in checks and their thresholds.</summary>
/// <remarks>
/// Thresholds are common BIM-management rules of thumb for a single-building model, not
/// Autodesk limits; large campuses will sit higher. Weights favour what most often slows a
/// model or corrupts it: warnings, size, CAD imports and in-place families.
/// </remarks>
public static class HealthRules
{
    /// <summary>Every built-in rule, in display order.</summary>
    public static IReadOnlyList<HealthRule> Default { get; } =
    [
        new(HealthKeys.Warnings, "Warnings", 100, 500, 3,
            "Each warning is re-checked on edits; fix the commonest types first."),
        new(HealthKeys.FileSize, "File size", 200, 500, 2,
            "Large files open, sync and save slowly; purge, then audit.", "MB"),
        new(HealthKeys.CadImports, "CAD imports", 0, 10, 2,
            "Imported CAD bloats the file and brings layers, patterns and styles; link instead."),
        new(HealthKeys.InPlace, "In-place family instances", 5, 25, 2,
            "In-place families are heavy and cannot be scheduled or reused; make loadable families."),
        new(HealthKeys.Purgeable, "Purgeable elements", 100, 1000, 1,
            "Unused types and families add size and clutter; run Purge Unused."),
        new(HealthKeys.CadIn3D, "CAD placed in 3D", 2, 10, 1,
            "CAD placed in 3D shows in every view; place it in the current view only."),
        new(HealthKeys.ViewsNotOnSheets, "Views not on sheets", 100, 500, 1,
            "Unplaced views regenerate and add size; delete working views you no longer need."),
        new(HealthKeys.Families, "Loaded families", 300, 800, 1,
            "Many families slow loading and the type selector."),
        new(HealthKeys.FamiliesNotPlaced, "Families not placed", 50, 200, 0.5,
            "Families with no placed instance; many are purgeable (tags and profiles can be in use)."),
        new(HealthKeys.Groups, "Groups placed", 100, 500, 0.5,
            "Many group instances make edits slow; consider families or links."),
        new(HealthKeys.Images, "Raster images", 10, 50, 0.5,
            "Each image is stored in the file; remove unused images."),
        new(HealthKeys.ImportedLinePatterns, "Imported line patterns", 5, 50, 0.5,
            "IMPORT- line patterns come from exploded or imported CAD; purge them."),
        new(HealthKeys.DesignOptions, "Design options", 10, 40, 0.5,
            "Every option is modelled and regenerated; accept or delete finished ones."),
        new(HealthKeys.Elements, "Model elements", double.MaxValue, double.MaxValue, 0,
            "For scale: model elements placed in the project."),
    ];

    /// <summary>The rule with <paramref name="key"/> from <paramref name="rules"/>, or null.</summary>
    public static HealthRule? Find(IEnumerable<HealthRule> rules, string key) =>
        rules?.FirstOrDefault(r => string.Equals(r.Key, key, StringComparison.Ordinal));
}
