using AnonGee.Features.Views.Resources;
using AnonGee.Features.Views.SectionBox;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Views. <see cref="RibbonLayout"/> decides where they
/// sit; this file only defines them (text, command, tooltip, icon).
/// </summary>
internal static class ViewsRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry SectionBox { get; } = new(SectionBoxCommand.ToolKey, "Section\nBox", typeof(SectionBoxCommand),
        "Fits a 3D section box, a section or a callout around the selection or around rooms, with an offset.",
        "How to use\n"
        + "  1. Select elements or rooms (or open the tool and click Use Revit selection to pick).\n"
        + "  2. Choose what to make: 3D section box, section, or callouts in the ticked plans and sections\n"
        + "     (each plan takes only the boxes its cut height passes through).\n"
        + "  3. Set the offset, one box for all or one each, and model axes or the tightest fit.\n"
        + "  4. The preview lists every view with its size; click Create: one Ctrl+Z undoes it.\n\n"
        + "Notes\n"
        + "  • Boxes fit the element geometry, so Tightest fit turns with diagonal walls and skewed wings.\n"
        + "  • Rooms use their boundary and their height up to the upper limit.\n"
        + "  • Sections run along a side of the box; Auto looks at the long side.\n"
        + "  • The window stays open while you work in the model.",
        Icons);
}
