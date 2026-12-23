using AnonGee.Features.Filters.FilterViewManager;
using AnonGee.Features.Filters.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Filters. <see cref="RibbonLayout"/> decides where
/// they sit; this file only defines them (text, command, tooltip from bundle.yaml, icon).
/// </summary>
internal static class FiltersRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry FilterViewManager { get; } = new(
        FilterViewManagerCommand.ToolKey, "Filter\nView Manager", typeof(FilterViewManagerCommand),
        "Saved, rule-based views. Build a rule down Category > Family > Type > Parameter, name it, and pressing it shows only what the rule matches in the active view.",
        "What pressing a rule does\n"
        + "  • Temporarily isolates the matches, in the ACTIVE VIEW only.\n"
        + "  • Writes NOTHING to the project: no view filter is created and nothing appears in Manage > Filters.\n"
        + "  • Clear puts the view back, and so does Revit's own Reset Temporary Hide/Isolate.\n\n"
        + "Building a rule\n"
        + "  • Tick categories; Family and Type are optional.\n"
        + "  • Add parameter conditions combined with All or Any. Parameters Revit would refuse in a native\n"
        + "    view filter are marked \"(no view filter)\" and still work here.\n"
        + "  • A value is stored in the unit you typed it in.\n\n"
        + "Where rules live\n"
        + "  • This workstation (default), This project (beside the model) or Shared (one file the office points at).\n\n"
        + "Buttons\n"
        + "  Count, Show in Revit, Isolate in view, Isolate in views... (several views, one Undo), Make filter (the ONLY write: creates a real\n"
        + "  Revit view filter after showing you what it will be), Clear, Diagnostics.\n\n"
        + "The dockable panel\n"
        + "  • Press Panel to show it: the saved rules as buttons. It is registered at startup and hidden until shown.",
        Icons);
}
