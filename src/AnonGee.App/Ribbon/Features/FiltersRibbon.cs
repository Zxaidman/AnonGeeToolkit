using AnonGee.Features.Filters.FilterParameter;
using AnonGee.Features.Filters.FilterViewManager;
using AnonGee.Features.Filters.ParameterCombine;
using AnonGee.Features.Filters.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Filters. <see cref="RibbonLayout"/> decides where
/// they sit; this file only defines them (text, command, tooltip from bundle.yaml, icon).
/// Intended placement: Advance panel [FilterParameter split, ParameterCombine]; Dev panel
/// FilterViewManager as a large button at the end.
/// </summary>
internal static class FiltersRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry OneFilterParameter { get; } = new(
        "OneFilterParameter", "One Filter\nParameter", typeof(OneFilterParameterCommand),
        "Filter elements by a single parameter condition, preview the matches in a table, then batch-change a parameter on everything that passes.",
        "How to use\n"
        + "  1. Choose the scope (whole model / active view / selection) and tick categories.\n"
        + "  2. Load Parameters, pick one parameter, an operator and a value, then Apply Filter.\n"
        + "     The matches preview in the grid; typing in the value narrows it live.\n"
        + "  3. Under Edit Parameter choose what to change (Set / Prefix / Suffix / Replace / Delete);\n"
        + "     the grid previews the new value per element.\n"
        + "  4. Execute changes the ticked rows in one transaction.\n\n"
        + "Notes\n"
        + "  • Select in Revit pushes the ticked rows to the Revit selection.\n"
        + "  • Type parameters are changed once per type.",
        Icons);

    public static ButtonEntry MultiFilterParameter { get; } = new(
        "MultiFilterParameter", "Multi Filter\nParameter", typeof(MultiFilterParameterCommand),
        "Filter elements by several parameter conditions, then batch-edit parameters on everything that matches.",
        "How to use\n"
        + "  1. Choose the scope (whole model / active view / selection) and tick categories.\n"
        + "  2. Load Parameters, add conditions and choose All or Any, then Apply Filter.\n"
        + "  3. Add edit rows (Set / Prefix / Suffix / Replace / Delete) and Execute.\n\n"
        + "Notes\n"
        + "  • Select in Revit pushes the matched elements to the Revit selection.\n"
        + "  • All edits happen in a single transaction.",
        Icons);

    public static SplitEntry FilterParameter { get; } = new(
        "FilterParameter", "Filter\nParameter", Icons, [OneFilterParameter, MultiFilterParameter]);

    public static ButtonEntry ParameterCombine { get; } = new(
        ParameterCombineCommand.ToolKey, "Parameter\nCombine", typeof(ParameterCombineCommand),
        "Write a value into a target parameter across model elements, built from one of four operations, with a live per-element preview before you apply.",
        "Operations\n"
        + "  • Formula: combine source parameters (and optional math) into the target.\n"
        + "  • Find & Replace: substitute text in the existing value.\n"
        + "  • Prefix / Suffix: wrap the existing value.\n"
        + "  • Sequence: number elements from a start value and step.\n\n"
        + "Notes\n"
        + "  • No selection needed: pick a scope (Active View or Whole Model) and the categories to load,\n"
        + "    or pick elements in the view.\n"
        + "  • Tick the rows to change in the preview; an output text case can be forced.\n"
        + "  • All edits run in a single transaction.",
        Icons);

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
        + "  Count, Select, Apply, Views... (several views, one Undo), Make filter (the ONLY write: creates a real\n"
        + "  Revit view filter after showing you what it will be), Clear, Diagnostics.\n\n"
        + "The dockable panel\n"
        + "  • Press Panel to show it: the saved rules as buttons. It is registered at startup and hidden until shown.",
        Icons);
}
