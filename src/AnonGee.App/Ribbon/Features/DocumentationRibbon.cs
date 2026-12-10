using AnonGee.Features.Documentation.Resources;
using AnonGee.Features.Documentation.SheetManager;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Documentation. <see cref="RibbonLayout"/> decides where
/// they sit; this file only defines them (text, command, tooltip, icon).
/// </summary>
internal static class DocumentationRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry SheetManager { get; } = new(SheetManagerCommand.Key, "Sheet\nManager", typeof(SheetManagerCommand),
        "Create and update sheets from Excel, place views on them, and line viewports up across sheets.",
        "Sheets from Excel\n"
        + "  1. Export sheets writes this model's sheets to a workbook, or open your own.\n"
        + "  2. Columns: Sheet Number, Sheet Name, Title Block (\"Family : Type\"), Views (separate with ;),\n"
        + "     then one column per sheet or title-block parameter (Drawn By, Checked By, ...).\n"
        + "  3. The preview shows what each row does: create, update, unchanged or error.\n"
        + "  4. Apply: everything in one step (one Ctrl+Z). Blank cells leave values as they are.\n\n"
        + "Align viewports\n"
        + "  • Pick a reference viewport; every other sheet's viewport of the same view type is listed.\n"
        + "  • Model origin lines grids up on every sheet; or match the box centre or a corner.\n\n"
        + "Notes\n"
        + "  • Sheets are matched by number; numbers are never changed.\n"
        + "  • A view already on another sheet is reported, not moved.\n"
        + "  • The window stays open while you work in the model.",
        Icons);
}
