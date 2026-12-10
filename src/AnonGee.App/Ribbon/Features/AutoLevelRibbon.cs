using AnonGee.Features.Structural.AutoLevel;
using AnonGee.Features.Structural.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon button of the Auto Level Manager (AnonGee.Features.Structural). <see cref="RibbonLayout"/>
/// decides where it sits (Essential panel, a large button after the StrucBIM stack); this file
/// only defines it (text, command, tooltip from bundle.yaml, icon).
/// </summary>
internal static class AutoLevelRibbon
{
    public static ButtonEntry AutoLevel { get; } = new(AutoLevelCommand.ToolKey, "Auto Level\nManager", typeof(AutoLevelCommand),
        "Manage every level in the model from one modeless window, with the stack drawn to scale beside the table.",
        "Revit stays interactive while the window is open. The stack is drawn to scale beside the table, "
        + "so a level typed as 35000 instead of 3500 is visible, not buried in a column.\n\n"
        + "Smart text detection\n"
        + "  • Reads level marks out of drawing text: \"FFL +3.500\", \"LVL. +3500\", \"TOS -1.200\", "
        + "\"± 0.00\", \"EL. 3.50 M\", \"TERRACE +14'-6\"\".\n"
        + "  • Sources: the active view's text notes and spot elevations, the current Revit selection, "
        + "every text note in the model, a DXF or DWG on disk, or one already linked into the model. "
        + "There is also a paste box.\n"
        + "  • Works out mm / cm / m / feet from the storey heights, and cross-checks each text against "
        + "where it sits on the drawing.\n"
        + "  • A detected level that lands on one you already have is matched, not duplicated.\n\n"
        + "Also does\n"
        + "  • Add levels by count × storey height, named by continuing the model's own convention or "
        + "from a template ({n} {nn} {ORDINAL} {Word} {roman} {elev_m}).\n"
        + "  • Inline edit of name, elevation and Δ below (the storey height under a row).\n"
        + "  • Batch rename; re-space the ticked levels evenly; delete with a count of what is hosted on each level first.\n"
        + "  • Optional floor / ceiling / structural plan views for every new level, with a view template.\n\n"
        + "Notes\n"
        + "  • Undo / Redo (Ctrl+Z / Ctrl+Y) step through the staged changes before anything reaches the model.\n"
        + "  • Nothing touches the model until Apply changes, which lands as one undo step.\n"
        + "  • The Guide tab has the whole tool on one page.",
        ToolIcons.AssemblyName);
}
