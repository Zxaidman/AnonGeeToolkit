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
        "Tag untagged elements and line tags up in the active view; dimension grids, levels, walls and selected elements in many views.",
        "Tag tab\n"
        + "  • Lists every taggable category in the view with its untagged count. Pick the tag type per category.\n"
        + "  • Tags go above, below, left, right or on the centre, a set gap away on the printed sheet.\n"
        + "  • Room, space and area tags go on their element's location point.\n\n"
        + "Arrange tab\n"
        + "  • Select tags in Revit, click Read again, then align (left, centre, right, top, middle, bottom),\n"
        + "    space them evenly, or stack them in a column or row.\n\n"
        + "Dimension tab (replaces AutoDIM)\n"
        + "  • Tick the views to dimension; the active view starts ticked.\n"
        + "  • One chain per direction across parallel grids, and across levels in sections and elevations,\n"
        + "    with an optional overall string.\n"
        + "  • Selected elements: each one's own size; selected grids or levels get one string.\n"
        + "  • Wall thickness: every wall each view shows.\n\n"
        + "The window stays open while you work. Every run is one Ctrl+Z.",
        Icons);
}
