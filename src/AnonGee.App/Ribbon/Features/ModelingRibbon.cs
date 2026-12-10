using AnonGee.Features.Modeling.Bridge;
using AnonGee.Features.Modeling.ExtractTemplate;
using AnonGee.Features.Modeling.Inp;
using AnonGee.Features.Modeling.RcAutomation;
using AnonGee.Features.Modeling.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Modeling. <see cref="RibbonLayout"/> decides where they
/// sit; this file only defines them (text, command, tooltip from bundle.yaml, icon).
/// </summary>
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

    public static ButtonEntry BridgeCheck { get; } = new(BridgeCheckCommand.ToolKey, "Bridge Check", typeof(BridgeCheckCommand),
        "Ask the AnonGee Bridge whether it is running, from inside Revit.",
        "The bridge serves HTTP routes from inside this Revit session, and an Excel button calls them. When Excel gets no answer "
        + "there are five reasons and they look identical from Excel: the server is off, it did not start, Revit is busy, no document "
        + "is open, or a local port is blocked.\n\n"
        + "This calls the same URLs from the machine Revit is on and shows exactly what came back, which takes the network out of the question.\n\n"
        + "  ping    the server. Answers even while Revit is busy.\n"
        + "  status  the open model. Answers only once Revit is idle, because it runs through Revit's API queue, which is the thing being proven.\n\n"
        + "Ping answers and status does not: the server is up, the hand-over to Revit is not.\n"
        + "Neither answers: nothing is listening; the report says why (port taken, access denied) and what to do.\n\n"
        + "Read-only. No transaction, nothing written to the model, no undo step.",
        Icons);

    public static ButtonEntry BridgeListener { get; } = new(BridgeListenerWindow.ToolKey, "Bridge Listener", typeof(BridgeListenerCommand),
        "Watch for bridge jobs and run them, in a small modeless window that shows each one as it arrives.",
        "An Excel button posts a job to the bridge, which writes it into a folder; this is the half that notices it and does the work.\n\n"
        + "How it watches\n"
        + "  • A background timer looks at the job folder every 1.5 s, which is all it does: one directory listing.\n"
        + "  • Finding a job, it claims it and hands it to Revit, which runs it when it is idle. Nothing runs in the timer, so Revit is never held by it.\n"
        + "  • Claiming is an atomic rename, so two Revit sessions watching one folder never run the same job twice.\n"
        + "  • Closing the window stops watching.\n\n"
        + "Where jobs live\n"
        + "  %LOCALAPPDATA%\\Zxaidman\\AnonGee\\bridge by default. ANONGEE_BRIDGE_HOME remains the explicit override. "
        + "%APPDATA%\\AnonGee\\bridge is used only if LOCALAPPDATA is unavailable. Bridge Check reports where this session thinks that is.\n\n"
        + "What it will run\n"
        + "  Only commands that are both declared and built. The window lists both.\n\n"
        + "Notes\n"
        + "  • Nothing is written to the model except by a command that says it writes, and a job's dry run is on unless it is switched off.\n"
        + "  • A job that fails becomes a result file saying so. The listener does not stop: one bad job must not take the next five with it.",
        Icons);

    public static ButtonEntry BimGeneration { get; } = new(BimGenerationCommand.ToolKey, "BIM Generation", typeof(BimGenerationCommand),
        "Build a structural Revit model from a PLANWIN / FRAMEWIN INP file.",
        "Reads column, beam and slab data from the INP file. Creates or updates levels, structural columns, beams and floors "
        + "(with auto-sized type duplicates), insets slabs to the beams around them, and joins overlapping geometry.\n\n"
        + "Inputs\n"
        + "  • Input file: path to the INP file (for example FRAME.inp).\n"
        + "  • Prefix / Name / Suffix / Separator: how levels are named from the storey elevations.\n"
        + "  • Structural column, framing and floor types: base types duplicated for each size.\n\n"
        + "Nothing is built until Generate, and the whole run is one undo step. Elements built by an earlier run are updated, not duplicated.",
        Icons);

    public static ButtonEntry FramewinToBim { get; } = new(FramewinToBimCommand.ToolKey, "FramewinToBIM", typeof(FramewinToBimCommand),
        "Generate a structural RC frame (columns, beams, slabs) from a PLANWIN / FRAMEWIN .inp file, and its bill of quantities.",
        "One window collects the input file and level naming. Column, beam and slab types are detected automatically: the loaded "
        + "family or type that is concrete is picked, so no manual selection is needed (it can still be changed).\n\n"
        + "Levels are created where needed (existing levels keep their names). Sections become types named like 300x600mm, "
        + "slabs like 150mm RCC SLAB. Slabs are inset to the beam faces; columns cut beams and slabs, beams cut slabs.\n\n"
        + "After the build, a bill of quantities and material take-off (Columns, Beams, Slabs, Summary, BOQ) is written to a workbook "
        + "beside the .inp file. Concrete volume is the net solid after joins.\n\n"
        + "Nothing is built until Generate, and the whole run is one undo step. Elements built by an earlier run are updated, not duplicated.",
        Icons);

    /// <summary>The two INP model builders behind one split button.</summary>
    public static SplitEntry GenerateModel { get; } =
        new("GenerateModel", "BIM\nGeneration", Icons, [BimGeneration, FramewinToBim], IconKey: BimGenerationCommand.ToolKey);

    /// <summary>The Excel bridge's listener and its diagnostic.</summary>
    public static PulldownEntry ExcelBridge { get; } = new("ExcelBridge", "Excel\nBridge",
        "Let Excel send jobs to this Revit session, and check the connection.",
        Icons, [BridgeListener, BridgeCheck], IconKey: BridgeListenerWindow.ToolKey);
}
