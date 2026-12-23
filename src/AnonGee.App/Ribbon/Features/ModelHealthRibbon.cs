using AnonGee.Features.ModelHealth;
using AnonGee.Features.ModelHealth.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>Ribbon button of AnonGee.Features.ModelHealth. <see cref="RibbonLayout"/> places it.</summary>
internal static class ModelHealthRibbon
{
    public static ButtonEntry ModelHealth { get; } = new(ModelHealthCommand.Key, "Model\nHealth", typeof(ModelHealthCommand),
        "Scores the model's health: warnings, in-place families, CAD files and file-size drivers, with a one-click report.",
        "How to use\n"
        + "  1. Open the tool: it reads the active model and shows a score out of 100 with the checks behind it.\n"
        + "  2. The tabs list warnings by type, in-place families and every CAD link or import.\n"
        + "  3. Double-click a row (or highlight rows and click Show in Revit) to select and zoom to its elements.\n"
        + "  4. Export report saves everything as Excel (.xlsx) or a web page (.html): pick the type in the save dialog.\n\n"
        + "Notes\n"
        + "  • Read-only: the tool never changes the model.\n"
        + "  • The scan is a snapshot; click Read again after you fix things.\n"
        + "  • File size is the saved file on disk; cloud models show n/a.\n"
        + "  • Thresholds are rules of thumb for one building; hover a check to see why it matters.",
        ToolIcons.AssemblyName);
}
