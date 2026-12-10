using AnonGee.Features.Annotation.Resources;
using AnonGee.Features.Annotation.TagAnnotate;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Annotation. <see cref="RibbonLayout"/> decides where
/// they sit; this file only defines them (text, command, tooltip, icon).
/// </summary>
internal static class AnnotationRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry TagAnnotate { get; } = new(TagAnnotateCommand.Key, "Tag and\nAnnotate", typeof(TagAnnotateCommand),
        "Tags untagged elements, lines tags up, and dimensions grids, levels and walls in the active view.",
        "Tag tab\n"
        + "  • Lists every taggable category in the view with its untagged count. Pick the tag type per category.\n"
        + "  • Tags go above, below, left, right or on the centre, a set gap away on the printed sheet.\n"
        + "  • Room, space and area tags go on their element's location point.\n\n"
        + "Arrange tab\n"
        + "  • Select tags in Revit, click Refresh, then align (left, centre, right, top, middle, bottom),\n"
        + "    space them evenly, or stack them in a column or row.\n\n"
        + "Dimension tab\n"
        + "  • One chain per direction across parallel grids, and across levels in sections and elevations,\n"
        + "    with an optional overall string; wall thickness uses AutoDIM's rule.\n\n"
        + "The window stays open while you work. Every run is one Ctrl+Z.",
        Icons);
}
