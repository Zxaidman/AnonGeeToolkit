using AnonGee.Features.Essentials.AutoDim;
using AnonGee.Features.Essentials.BulkTools;
using AnonGee.Features.Essentials.ExportSchedule;
using AnonGee.Features.Essentials.JoinPriority;
using AnonGee.Features.Essentials.Resources;
using AnonGee.Features.Essentials.RotateColumn;
using AnonGee.Features.Essentials.LinkManager;
using AnonGee.Features.Essentials.ToggleRevitLinks;
using AnonGee.Features.Essentials.UnjoinByCategory;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Essentials. <see cref="RibbonLayout"/> decides where
/// they sit; this file only defines them (text, command, tooltip from bundle.yaml, icon).
/// </summary>
internal static class EssentialsRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    public static ButtonEntry BulkRename { get; } = new(BulkRenameCommand.Key, "Bulk Rename", typeof(BulkRenameCommand),
        "Rename many views, sheets, types, levels, materials, patterns and more at once.",
        "How to use\n"
        + "  1. Pick the element type (your three most used are listed first) and tick the names.\n"
        + "  2. Set rules in the cards: find and replace, prefix and suffix, case, running number.\n"
        + "  3. The preview shows every current and new name as you type.\n"
        + "  4. Click Rename: everything in the preview changes in one step (one Ctrl+Z).\n\n"
        + "Notes\n"
        + "  • Names that would duplicate an existing name are shown and skipped, not attempted.\n"
        + "  • Type names only need to be unique within their family; room names may repeat.\n"
        + "  • System items Revit will not rename (built-in line styles, shared parameters) are skipped and counted.\n"
        + "  • The window stays open while you work in the model.",
        Icons);

    public static ButtonEntry BulkDelete { get; } = new(BulkDeleteCommand.Key, "Bulk Delete", typeof(BulkDeleteCommand),
        "Delete many views, sheets, types, filters, patterns and more at once, seeing what depends on them.",
        "How to use\n"
        + "  1. Pick the element type (your three most used are listed first) and tick the items.\n"
        + "  2. The right side lists what each ticked item takes with it (instances, views) and where it is used.\n"
        + "  3. Untick in use keeps only items nothing depends on: tick All, then Untick in use, to purge.\n"
        + "  4. Click Delete Ticked and confirm: everything goes in one step (one Ctrl+Z).\n\n"
        + "Notes\n"
        + "  • Built-in items, the open view and the last view of a model are skipped and counted.\n"
        + "  • Worksets are rename-only.\n"
        + "  • The window stays open while you work in the model.",
        Icons);

    public static ButtonEntry ToggleRevitLinks { get; } = new("ToggleRevitLinks", "Toggle\nLinks", typeof(ToggleRevitLinksCommand),
        "Shows or hides linked Revit models in the active view.",
        "One click toggles the Revit Links category in the current view.\n\n"
        + "If the view template controls Revit Links visibility, you choose: stop the template "
        + "controlling that setting (affects every view using it), or remove the template from "
        + "this view. Undo reverses the whole change with one Ctrl+Z.",
        Icons);

    public static ButtonEntry LinkManager { get; } = new(LinkManagerCommand.Key, "Link\nManager", typeof(LinkManagerCommand),
        "Reload, reload from, unload, pin and hide every Revit and CAD link from one list.",
        "How to use\n"
        + "  1. Every Revit link and CAD file is listed with its status, pins and visibility in the active view.\n"
        + "  2. Filter with Revit / CAD / Needs attention, or search names and paths, then tick links.\n"
        + "  3. Use the cards: Load (Reload, Reload from, Unload, Unload for me), Pin, Visibility.\n"
        + "  4. The Visibility card also hides or shows the whole Revit Links category (the old Toggle Links).\n\n"
        + "Notes\n"
        + "  • Loading or unloading a Revit link clears Revit's Undo history, as Manage Links does; you are asked first.\n"
        + "  • Pin, hide and CAD reloads are one Undo step each.\n"
        + "  • The Revit API cannot unload CAD links; only DWG links can be reloaded from a new file.\n"
        + "  • The window stays open while you work in the model; press Refresh after switching views.",
        Icons);

    public static ButtonEntry RotateColumn { get; } = new(RotateColumnCommand.Key, "Rotate\nColumn", typeof(RotateColumnCommand),
        "Rotate many columns at once: turn by an angle, set to an angle, or step row by row.",
        "How to use\n"
        + "  1. Every column is listed with its level and grid (\"Level 2 · A-3\"); search to narrow by level or grid.\n"
        + "  2. Columns selected in Revit start ticked.\n"
        + "  3. Pick the rule and the angle; the preview shows each column's angle now and after.\n\n"
        + "Notes\n"
        + "  • Slanted columns turn about the vertical through their midpoint.\n"
        + "  • Columns Revit refuses to rotate (pinned, grouped) are skipped and counted.\n"
        + "  • One Ctrl+Z undoes the whole run.",
        Icons);

    public static ButtonEntry AutoDim { get; } = new("AutoDim", "AutoDIM", typeof(AutoDimCommand),
        "Dimensions each selected element's own extents in the active view.",
        "How to use\n"
        + "  • Select one or several elements: each is dimensioned along its own orientation.\n"
        + "  • Select 2+ parallel grids or levels: one chained dimension between them.\n\n"
        + "Placement\n"
        + "  • Columns and family instances: both extents, outside the element.\n"
        + "  • Walls and beams: width only, on the body.\n"
        + "  • Floors and foundations: both extents, inset onto the body.\n"
        + "  • Grids and levels: near their ends.\n\n"
        + "Works in plans, elevations and sections. One Ctrl+Z undoes the whole run.",
        Icons);

    public static ButtonEntry ExportSchedule { get; } = new("ExportSchedule", "Export\nSchedule", typeof(ExportScheduleCommand),
        "Exports Revit schedules to one Excel workbook (.xlsx) with borders, fonts and header styling.",
        "How to use\n"
        + "  1. The window lists every schedule, all ticked; search, All and None help.\n"
        + "  2. Set the options, click Export and choose where to save.\n"
        + "  3. The workbook opens when it is done.\n\n"
        + "Options\n"
        + "  Strip Units: removes unit suffixes (mm, m, kg...) and stores numbers.\n"
        + "  Include Hidden: exports hidden fields too; the model is left unchanged.\n"
        + "  Zebra Shading: alternating row background.\n"
        + "  Save PDF: also saves a PDF next to the workbook (needs Microsoft Excel).\n\n"
        + "Notes\n"
        + "  • Excel is not needed for the .xlsx; when installed it fits the columns exactly.\n"
        + "  • Schedule templates and schedules with 3 rows or fewer are not listed.",
        Icons);

    public static ButtonEntry UnjoinByCategory { get; } = new("UnjoinByCategory", "Unjoin by\nCategory", typeof(UnjoinByCategoryCommand),
        "Unjoins the selected elements from everything they are joined to in the categories you pick.",
        "How to use\n"
        + "  1. Select one or more elements (or run the tool and pick on screen).\n"
        + "  2. Tick one or more categories in the list (for example Floors).\n"
        + "  3. Every join between a selected element and an element of a ticked category is removed.\n\n"
        + "Notes\n"
        + "  • All other joins stay untouched.\n"
        + "  • Revit warnings are dismissed and counted in the report; one Ctrl+Z undoes the run.",
        Icons);

    public static ButtonEntry JoinPriority { get; } = new("JoinPriority", "Join\nPriority", typeof(JoinPriorityCommand),
        "Reorders joins so higher-priority categories cut lower-priority ones.",
        "How to use\n"
        + "  1. Select elements (or open the tool and pick on screen).\n"
        + "  2. Order the categories: the top one cuts everything below it. The order is remembered.\n"
        + "  3. Optional: auto-join model elements that overlap the selection but are not joined yet.\n"
        + "  4. Optional: refresh edge-to-edge joins (unjoin + rejoin) so the joined-edge linework shows again.\n"
        + "  5. Click Apply: one Ctrl+Z undoes everything.\n\n"
        + "Notes\n"
        + "  • Same-category joins are left untouched.\n"
        + "  • The window stays open; Use Selection reads a new selection.",
        Icons);

    /// <summary>Join Priority and Unjoin by Category in one drop-down.</summary>
    public static PulldownEntry Joins { get; } = new("Joins", "Joins", "Set which category cuts which, or remove joins by category.",
        Icons, [JoinPriority, UnjoinByCategory], IconKey: "JoinPriority");
}
