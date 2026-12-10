using AnonGee.Features.Modeling.ExtractTemplate;
using AnonGee.Features.Modeling.RcAutomation;
using AnonGee.Features.Modeling.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Modeling. <see cref="RibbonLayout"/> decides where they
/// sit; this file only defines them (text, command, tooltip from bundle.yaml, icon).
/// </summary>
/// <remarks>
/// Wanted placement (Dev panel, as on the pyRevit tab): col1 stack [BBS Generator,
/// <see cref="ExtractTemplate"/>]; col2 stack [Bridge Check, Bridge Listener, <see cref="RcAutomation"/>].
/// </remarks>
internal static class ModelingRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry RcAutomation { get; } = new(RcAutomationWindow.ToolKey, "RC Automation", typeof(RcAutomationCommand),
        "Read an Excel reinforcement schedule, check it, work out what every footing would get, and build it.",
        "Nothing is written until Create, and Create does exactly what the plan showed. The whole run lands as ONE undo step.\n\n"
        + "How to use\n"
        + "  1. Browse to the schedule (.xlsx / .xlsm, a folder of .csv/.txt sheets, or one .csv/.txt with '#SHEET,<name>' rows).\n"
        + "  2. Pick the Mode and what to do about identity parameters, then Load and validate.\n"
        + "  3. Probe model (read-only): levels, bar types, hosts, and whether they can take rebar.\n"
        + "  4. Plan reinforcement: what each footing would get, and why anything is skipped.\n"
        + "  5. Create rebar: builds the plan after a confirmation naming the counts.\n\n"
        + "Modes\n"
        + "  • Create structure and reinforcement — footings (as structural floors), then their rebar.\n"
        + "  • Reinforce existing structure — rebar into what is already modelled.\n"
        + "  • Reconcile against the model — report only.\n\n"
        + "Notes\n"
        + "  • Validates against BS 8666:2020 and reports every finding against its cell.\n"
        + "  • Cover is written onto the footing as FOOTING TOP / FOOTING BOTTOM / FOOTING ALL SIDE cover types.\n"
        + "  • Bars are constrained to the host's cover; tapered pads get varying sets.\n"
        + "  • Footings that already carry rebar are left alone; tick Replace mine to rebuild this tool's bars.\n"
        + "  • Writes ID, ID_LIC, ID_V, ITEM, LEVEL_V (and Host Category, Host Mark on bars).\n"
        + "  • Columns are not created yet; their reinforcement is worked out but not placed.",
        Icons);

    public static ButtonEntry ExtractTemplate { get; } = new(ExtractTemplateCommand.ToolKey, "Extract Template", typeof(ExtractTemplateCommand),
        "Write everything this model contains to a Markdown file, so it can be read, diffed and argued with outside Revit.",
        "A .rvt cannot be read by anything but Revit, so the model describes itself: every category, every family and type "
        + "inside it, and every parameter with its scope — shared, project, global, family, instance, type.\n\n"
        + "What it writes\n"
        + "  Categories      what the model uses, with how many of each\n"
        + "  Families        loaded families, their types, and each type's dimensions\n"
        + "  Parameters      every parameter, grouped by where it comes from\n"
        + "  Datum           levels and grids, with elevations and positions\n"
        + "  Views & sheets  view templates, sheets, and the title blocks on them\n\n"
        + "Read-only: no transaction, nothing written to the model, no undo step.\n"
        + "The file lands beside the model (<model>-template.md), or in the bridge folder when the model has not been saved.",
        Icons);
}
