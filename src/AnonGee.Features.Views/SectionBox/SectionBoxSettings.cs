using AnonGee.Core.Geometry3D;
using AnonGee.Core.SectionBoxes;

namespace AnonGee.Features.Views.SectionBox;

/// <summary>Section and Callout Box choices remembered between sessions (offsets as typed, in mm unless a unit is given).</summary>
public sealed class SectionBoxSettings
{
    /// <summary>Settings file key.</summary>
    public const string Key = "SectionBox";

    /// <summary>Fit around elements or rooms.</summary>
    public BoxSourceKind Source { get; set; } = BoxSourceKind.Selection;

    /// <summary>What to make.</summary>
    public BoxOutput Output { get; set; } = BoxOutput.SectionBox3D;

    /// <summary>One box or one per item.</summary>
    public BoxGrouping Grouping { get; set; } = BoxGrouping.Together;

    /// <summary>Model axes or tightest.</summary>
    public BoxAlignment Alignment { get; set; } = BoxAlignment.ModelAxes;

    /// <summary>Side offset as typed.</summary>
    public string SideOffset { get; set; } = "300";

    /// <summary>Top and bottom offset as typed.</summary>
    public string VerticalOffset { get; set; } = "300";

    /// <summary>Section facing.</summary>
    public SectionFacing Facing { get; set; } = SectionFacing.Auto;

    /// <summary>Section cut plane.</summary>
    public SectionCut Cut { get; set; } = SectionCut.Front;

    /// <summary>Put a single 3D box on the active 3D view.</summary>
    public bool ReuseActive3D { get; set; } = true;

    /// <summary>Open the first new view.</summary>
    public bool OpenFirst { get; set; } = true;
}
