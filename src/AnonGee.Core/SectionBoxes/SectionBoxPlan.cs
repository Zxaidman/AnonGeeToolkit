using AnonGee.Core.Geometry3D;
using AnonGee.Core.Text;

namespace AnonGee.Core.SectionBoxes;

/// <summary>What Section and Callout Box makes.</summary>
public enum BoxOutput
{
    /// <summary>A section box on a 3D view.</summary>
    SectionBox3D,

    /// <summary>A new section view.</summary>
    Section,

    /// <summary>A new callout in the active plan, section or elevation.</summary>
    Callout,
}

/// <summary>What the box is fitted around.</summary>
public enum BoxSourceKind
{
    /// <summary>Selected model elements.</summary>
    Selection,

    /// <summary>Rooms or spaces, by their boundary and height.</summary>
    Rooms,
}

/// <summary>One box around everything, or one per element or room.</summary>
public enum BoxGrouping
{
    /// <summary>One box around all sources.</summary>
    Together,

    /// <summary>One view per source.</summary>
    Each,
}

/// <summary>The user's choices in the Section and Callout Box window, in feet.</summary>
/// <param name="Output">What to make.</param>
/// <param name="Grouping">One box, or one per source.</param>
/// <param name="Alignment">Model axes or the tightest rotation.</param>
/// <param name="SideOffset">Added on the four sides.</param>
/// <param name="VerticalOffset">Added at top and bottom.</param>
/// <param name="BaseName">Start of each new view's name; empty for the output's default.</param>
public sealed record SectionBoxOptions(
    BoxOutput Output,
    BoxGrouping Grouping,
    BoxAlignment Alignment,
    double SideOffset,
    double VerticalOffset,
    string BaseName = "")
{
    /// <summary>Section only: which way it looks.</summary>
    public SectionFacing Facing { get; init; } = SectionFacing.Auto;

    /// <summary>Section only: where the cut plane sits.</summary>
    public SectionCut Cut { get; init; } = SectionCut.Front;
}

/// <summary>One view the tool will make or change.</summary>
/// <param name="Name">View name, unique in the model (ignored when an existing 3D view is reused).</param>
/// <param name="Box">The fitted box, offsets included.</param>
/// <param name="SourceIds">Element ids it was fitted around.</param>
public sealed record PlannedBox(string Name, OrientedBox Box, IReadOnlyList<long> SourceIds);

/// <summary>
/// The pure half of Section and Callout Box: fits boxes around the sources and names the
/// views, so the window can preview exactly what Create will do. The Revit half only draws it.
/// </summary>
public static class SectionBoxPlan
{
    /// <summary>The most views one run makes; more is almost always a wrong selection.</summary>
    public const int MaxViews = 50;

    /// <summary>The default start of a view name for <paramref name="output"/>.</summary>
    public static string DefaultBaseName(BoxOutput output) => output switch
    {
        BoxOutput.SectionBox3D => "Box",
        BoxOutput.Section => "Section",
        _ => "Callout",
    };

    /// <summary>
    /// Fits and names the boxes. Sources without geometry are skipped; with
    /// <see cref="BoxGrouping.Each"/> at most <see cref="MaxViews"/> are planned.
    /// </summary>
    /// <param name="sources">What to fit around.</param>
    /// <param name="options">The user's choices.</param>
    /// <param name="sourceKind">Elements or rooms, for the combined label.</param>
    /// <param name="existingNames">View names already in the model.</param>
    public static IReadOnlyList<PlannedBox> Build(
        IReadOnlyList<BoxSource> sources, SectionBoxOptions options, BoxSourceKind sourceKind, IEnumerable<string> existingNames)
    {
        ArgumentNullException.ThrowIfNull(sources);
        ArgumentNullException.ThrowIfNull(options);
        ArgumentNullException.ThrowIfNull(existingNames);

        var baseName = ElementNames.Sanitise(options.BaseName);
        if (baseName.Length == 0)
        {
            baseName = DefaultBaseName(options.Output);
        }

        var taken = existingNames.ToList();
        var planned = new List<PlannedBox>();
        if (options.Grouping == BoxGrouping.Together)
        {
            var usable = sources.Where(s => s.HasGeometry).ToList();
            if (BoxFitter.Fit(usable, options.Alignment, options.SideOffset, options.VerticalOffset) is { } box)
            {
                planned.Add(new PlannedBox(Name(baseName, CombinedLabel(usable, sourceKind), taken), box, usable.Select(s => s.Id).ToList()));
            }

            return planned;
        }

        foreach (var (source, box) in BoxFitter.FitEach(sources, options.Alignment, options.SideOffset, options.VerticalOffset).Take(MaxViews))
        {
            planned.Add(new PlannedBox(Name(baseName, source.Label, taken), box, [source.Id]));
        }

        return planned;
    }

    /// <summary>"101 Kitchen" for one source, "3 rooms" / "12 elements" for several.</summary>
    public static string CombinedLabel(IReadOnlyList<BoxSource> sources, BoxSourceKind kind)
    {
        ArgumentNullException.ThrowIfNull(sources);
        return sources.Count == 1
            ? sources[0].Label
            : Plural.Of(sources.Count, kind == BoxSourceKind.Rooms ? "room" : "element");
    }

    private static string Name(string baseName, string label, List<string> taken)
    {
        var cleanLabel = ElementNames.Sanitise(label);
        var desired = cleanLabel.Length == 0 ? baseName : $"{baseName} - {cleanLabel}";
        var name = ElementNames.Unique(desired, taken);
        taken.Add(name); // Two rooms with the same name still get two view names.
        return name;
    }
}
