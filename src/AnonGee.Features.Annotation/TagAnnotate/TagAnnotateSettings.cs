using AnonGee.Core.Annotation;
using AnonGee.Core.Dimensions;

namespace AnonGee.Features.Annotation.TagAnnotate;

/// <summary>What Tag and Annotate remembers between sessions (JSON, one file per tool).</summary>
/// <remarks>Adding a property is safe: older files read with the default.</remarks>
public sealed class TagAnnotateSettings
{
    /// <summary>Settings key.</summary>
    public const string Key = "TagAnnotate";

    /// <summary>Open tab.</summary>
    public AnnotateMode Mode { get; set; } = AnnotateMode.Tag;

    /// <summary>Tag position.</summary>
    public TagPosition Position { get; set; } = TagPosition.Above;

    /// <summary>Tag offset, printed mm.</summary>
    public double OffsetPaperMm { get; set; } = TagPlacement.DefaultOffsetPaperMm;

    /// <summary>Leaders on new tags.</summary>
    public bool Leader { get; set; }

    /// <summary>Text direction of new tags.</summary>
    public TagOrientationChoice Orientation { get; set; } = TagOrientationChoice.Horizontal;

    /// <summary>Last arrange mode.</summary>
    public ArrangeMode ArrangeMode { get; set; } = ArrangeMode.AlignLeft;

    /// <summary>Which tags Arrange works on.</summary>
    public ArrangeScope ArrangeScope { get; set; } = ArrangeScope.Selected;

    /// <summary>Gap between stacked tags, printed mm.</summary>
    public double GapPaperMm { get; set; } = TagPlacement.DefaultGapPaperMm;

    /// <summary>Dimension grids.</summary>
    public bool Grids { get; set; } = true;

    /// <summary>Dimension levels.</summary>
    public bool Levels { get; set; } = true;

    /// <summary>Strings at both ends.</summary>
    public bool BothEnds { get; set; }

    /// <summary>Overall strings.</summary>
    public bool Overall { get; set; } = true;

    /// <summary>Inset from datum ends, printed mm.</summary>
    public double InsetPaperMm { get; set; } = DatumDimensionRules.DefaultInsetPaperMm;

    /// <summary>Gap between chain and overall string, printed mm.</summary>
    public double StringGapPaperMm { get; set; } = DatumDimensionRules.DefaultStringGapPaperMm;

    /// <summary>Wall thickness dimensions.</summary>
    public bool WallThickness { get; set; }

    /// <summary>Dimension the selected elements (AutoDIM's rule). On by default, as AutoDIM was selection-first.</summary>
    public bool SelectedElements { get; set; } = true;
}
