using AnonGee.Features.Structural.ConvertColumn;
using AnonGee.Features.Structural.ConvertFloor;
using AnonGee.Features.Structural.DrawFloor;
using AnonGee.Features.Structural.Resources;
using AnonGee.Features.Structural.RoundElementDist;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of the StrucBIM stack in AnonGee.Features.Structural (AutoLevel has its own
/// fragment). <see cref="RibbonLayout"/> decides where they sit.
/// </summary>
internal static class StructuralRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry ConvertFloor { get; } = new(ConvertFloorCommand.ToolKey, "Convert\nSlab", typeof(ConvertFloorCommand),
        "Convert Structural Floor <-> Structural Foundation (slab).",
        "Works on a pre-selection or lets you pick in plan, 3D, section or elevation. Shows a pre-flight "
        + "list of every slab with its resolved target type and anything that cannot survive the "
        + "conversion, and only touches the model after you confirm.\n\n"
        + "Preserved: sketch loops and sketched openings, level and height offset, slope arrow, slab shape "
        + "edits, structural flag, phase, workset, pin state, all writable instance/shared parameters, "
        + "geometry joins and join order, hosted reinforcement (re-hosted), Opening elements (recreated).\n\n"
        + "Lost by design (reported first): tags, dimensions, face-hosted instances, parts, slab edges, "
        + "analytical associations, element id.\n\n"
        + "The window stays open while you work; one Ctrl+Z undoes a whole run.",
        Icons);

    public static ButtonEntry ConvertColumn { get; } = new(ConvertColumnCommand.ToolKey, "Convert\nColumn", typeof(ConvertColumnCommand),
        "Convert Structural Column <-> Structural Wall, both ways, keeping size, rotation, levels and data.",
        "Columns become walls along their long side; walls up to 4 x their thickness (editable) become columns. "
        + "Shows a pre-flight list of every element with its target type and anything that blocks it, and only "
        + "touches the model after you confirm. A backup copy of the model file is saved first.\n\n"
        + "Preserved: plan section and rotation, base and top levels with offsets, structural material, workset, "
        + "phase, pin state, all writable instance/shared parameters, geometry joins and join order. The old "
        + "UniqueId and IFC GUID go to the 'AnonGee Source' parameter when the model has it, and to the report.\n\n"
        + "Skipped in this version (reported): L, T and round columns, slanted columns, walls with inserts or edited "
        + "profiles, elements with rebar, tags, dimensions or hosted instances, copy/monitored elements.\n\n"
        + "Groups: Normal skips grouped elements. 'Grouped elements only' builds the new elements over one group's "
        + "members, opens a 3D view (old red, new green) and guides you through Edit Group; Check groups confirms it.\n\n"
        + "One Ctrl+Z undoes a whole run.",
        Icons);

    public static ButtonEntry DrawFloor { get; } = new(DrawFloorCommand.ToolKey, "Draw\nFloor", typeof(DrawFloorCommand),
        "Click inside regions closed by beams and columns to create floors or foundation slabs on their inner faces.",
        "How to use\n"
        + "  1. Open a floor or structural plan.\n"
        + "  2. Choose Structural Floor or Foundation Slab, then the type.\n"
        + "  3. Click inside closed regions; each click creates one slab.\n"
        + "  4. Esc returns to the type dialog for another type; Esc again or Finish closes the tool.\n\n"
        + "Notes\n"
        + "  • The boundary follows the inner faces of the visible structural framing and columns; arcs stay arcs.\n"
        + "  • The geometry scan is reused while the beams and columns are unchanged. Choose Rescan geometry "
        + "(or Shift-click the button) after moving them.\n"
        + "  • A click that finds no region writes a diagnostic JSON file to the temp folder.\n"
        + "  • Each slab is its own undo step.",
        Icons);

    public static ButtonEntry RoundElementDist { get; } = new(RoundElementDistCommand.ToolKey, "Round\nElem Dist", typeof(RoundElementDistCommand),
        "Check element distances against one correct datum element or point and round them to a design value.",
        "Reports every deviation first; you approve each fix before anything moves. Skips pinned, grouped "
        + "and linked elements.\n\n"
        + "How to use\n"
        + "  1. Choose the datum, reference (centre or face), rounding and maximum shift.\n"
        + "  2. Select Elements: the selection is sorted into direction groups, each measured along its own normal.\n"
        + "  3. Check Distances: pick the correct element or point for each ticked group.\n"
        + "  4. Untick any fix you do not want, then Apply Fixes (one Ctrl+Z undoes it).\n\n"
        + "Notes\n"
        + "  • Walls are measured on their core (centreline or faces), not their cut solid.\n"
        + "  • Joined elements (core walls) move together as one rigid set, or not at all.\n"
        + "  • Touching pairs and shifts beyond the maximum are reported, never moved.",
        Icons);

    /// <summary>Draw Floor and Convert Slab behind one split button.</summary>
    public static SplitEntry Floors { get; } =
        new("Floors", "Floors", ToolIcons.AssemblyName, [DrawFloor, ConvertFloor], IconKey: "DrawFloor");
}
