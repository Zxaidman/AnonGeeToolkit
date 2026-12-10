using AnonGee.Features.Rebar.BbsGenerator;
using AnonGee.Features.Rebar.CopyRebarVisibility;
using AnonGee.Features.Rebar.ObscuredRebar;
using AnonGee.Features.Rebar.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Rebar. <see cref="RibbonLayout"/> decides where they sit;
/// this file only defines them (text, command, tooltip from bundle.yaml, icon).
/// </summary>
internal static class RebarRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry CopyRebarVisibility { get; } =
        new(CopyRebarVisibilityWindow.ToolKey, "Copy Rebar Visibility", typeof(CopyRebarVisibilityCommand),
            "Copy rebar visibility settings from one view to multiple target views.",
            "Copies the hidden/unhidden state and the Unobscured setting of every rebar in the model.\n\n"
            + "How to use\n"
            + "  1. Pick a source view in the drop-down (the active view is preselected).\n"
            + "  2. Tick the target views.\n"
            + "  3. Click Apply: every target changes in one transaction (one Ctrl+Z).\n\n"
            + "Notes\n"
            + "  • Plans, ceiling plans, structural plans, sections, elevations and 3D views are listed.\n"
            + "  • The window stays open while you work in the model.",
            Icons);

    public static ButtonEntry ObscuredRebar { get; } =
        new(ObscuredRebarWindow.ToolKey, "Obscured Rebar", typeof(ObscuredRebarCommand),
            "Set rebars as Unobscured across selected views.",
            "If rebars are pre-selected, applies only to the selection. Otherwise operates on all rebars in the document.\n\n"
            + "Also sets view detail level: Fine for 3D views (rebar then shows solid), Medium for plan, "
            + "section and elevation views (skipped when a view template is assigned).\n\n"
            + "The window stays open; Refresh re-reads the selection.",
            Icons);

    /// <summary>Copy Rebar Visibility and Obscured Rebar behind one split button.</summary>
    public static SplitEntry RebarVisibility { get; } =
        new("RebarVisibility", "Rebar\nVisibility", Icons, [CopyRebarVisibility, ObscuredRebar], IconKey: "RebarPulldown");

    public static ButtonEntry BbsGenerator { get; } = new(BbsGeneratorWindow.ToolKey, "BBS\nGenerator", typeof(BbsGeneratorCommand),
        "Bar Bending Schedule Generator.",
        "What it does\n"
        + "  • Reads native Revit rebar from the active model.\n"
        + "  • Supports IS 2502:2019, BS 8666:2020, and ACI 318-19 / CRSI standards.\n"
        + "  • Organises output per floor level and per member (beam, column, slab, foundation).\n"
        + "  • Exports a formatted Excel workbook: BBS sheet, Calculation sheet, Summary sheet.\n"
        + "  • Optional PDF export from the same workbook (needs Microsoft Excel).\n"
        + "  • Revision tracking: compares against a previous BBS export and highlights changes.\n\n"
        + "Tabs\n"
        + "  1. Settings — standard, parameter mapping, sheets, unit weight, PDF, revision tracking.\n"
        + "  2. Scope — model / view / selection, level, member and diameter filters.\n"
        + "  3. Preview — grid of scheduled bars with the summary panel.\n"
        + "  4. Export — output folder, file name, export button and log.\n\n"
        + "Rebar must be native Revit rebar (not area or path reinforcement).",
        Icons);
}
