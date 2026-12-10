using AnonGee.Features.Data.ParameterSync;
using AnonGee.Features.Data.Resources;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Data. <see cref="RibbonLayout"/> decides where they sit;
/// this file only defines them (text, command, tooltip, icon).
/// </summary>
internal static class DataRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry ParameterSync { get; } = new(ParameterSyncCommand.ToolKey, "Parameter\nSync", typeof(ParameterSyncCommand),
        "Export a schedule's or a category's parameters to Excel, edit them there, and import them back with a preview.",
        "How to use\n"
        + "  1. Export: pick a schedule (its fields are ticked) or a category, tick parameters, click Export to Excel.\n"
        + "  2. Edit the white columns in Excel and save. Grey columns are for reference and are never imported.\n"
        + "  3. Import: Open workbook. The preview lists every change, conflict and problem; nothing is written yet.\n"
        + "  4. Click Apply ticked: every ticked line is written in one step (one Ctrl+Z).\n\n"
        + "Notes\n"
        + "  • Rows are matched by UniqueId, so sorting, filtering or deleting rows in Excel is safe.\n"
        + "  • Conflict: changed in Excel and also in Revit since the export. Left unticked; Tick conflicts overwrites.\n"
        + "  • Numbers are in the unit shown in the header ([mm]); type parameters say (Type) and change every element of the type.\n"
        + "  • Yes/No takes Yes, No, TRUE, FALSE, 1 or 0; element values keep their \"[id]\" (\"[311] Level 1\").\n"
        + "  • The window stays open: edit, save, Re-check, Apply.",
        Icons);
}
