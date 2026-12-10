using AnonGee.Features.Essentials.AutoDim;
using AnonGee.Features.Essentials.BulkTools;
using AnonGee.Features.Essentials.ExportSchedule;
using AnonGee.Features.Essentials.JoinPriority;
using AnonGee.Features.Essentials.Resources;
using AnonGee.Features.Essentials.RotateColumn;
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

    public static PulldownEntry BulkRename { get; } = Pulldown("BulkRename", "Bulk Rename", "Find and replace in many names at once.",
    [
        RenameButton(BulkTarget.LineStyles, typeof(BulkRenameLineStylesCommand),
            "Bulk find-and-replace across all Line Style (Lines subcategory) names.",
            "Built-in or system line styles that cannot be renamed are skipped and reported."),
        RenameButton(BulkTarget.LinePatterns, typeof(BulkRenameLinePatternsCommand),
            "Bulk find-and-replace across all Line Pattern names in the model.",
            "System-locked or duplicate-name patterns are skipped and reported."),
        RenameButton(BulkTarget.FillPatterns, typeof(BulkRenameFillPatternsCommand),
            "Bulk find-and-replace across all Fill Pattern names in the model.",
            "System-locked or duplicate-name patterns are skipped and reported."),
    ]);

    public static PulldownEntry BulkDelete { get; } = Pulldown("BulkDelete", "Bulk Delete", "Delete many unused styles and patterns at once.",
    [
        DeleteButton(BulkTarget.LineStyles, typeof(BulkDeleteLineStylesCommand),
            "Bulk delete Line Styles (Lines subcategory) from the model.",
            "Built-in or in-use line styles that cannot be deleted are skipped and reported."),
        DeleteButton(BulkTarget.LinePatterns, typeof(BulkDeleteLinePatternsCommand),
            "Bulk delete Line Patterns from the model.",
            "System-locked or in-use patterns are skipped and reported."),
        DeleteButton(BulkTarget.FillPatterns, typeof(BulkDeleteFillPatternsCommand),
            "Bulk delete Fill Patterns from the model.",
            "System-locked or in-use patterns are skipped and reported."),
    ]);

    public static ButtonEntry ToggleRevitLinks { get; } = new("ToggleRevitLinks", "Toggle\nLinks", typeof(ToggleRevitLinksCommand),
        "Shows or hides linked Revit models in the active view.",
        "One click toggles the Revit Links category in the current view.\n\n"
        + "If the view template controls Revit Links visibility, you choose: stop the template "
        + "controlling that setting (affects every view using it), or remove the template from "
        + "this view. Undo reverses the whole change with one Ctrl+Z.",
        Icons);

    public static ButtonEntry RotateColumn { get; } = new("RotateColumn", "Rotate\nColumn", typeof(RotateColumnCommand),
        "Rotates the selected columns one after another by a growing angle.",
        "How to use\n"
        + "  1. Select architectural or structural columns (or run the tool and pick them).\n"
        + "  2. Columns are ordered row by row (by Y, then X).\n"
        + "  3. With n columns, the k-th turns k × 360°/n about its own vertical axis.\n\n"
        + "Notes\n"
        + "  • Slanted columns turn about the vertical through their midpoint.\n"
        + "  • Columns Revit refuses to rotate (pinned, grouped) are reported; the rest go ahead.\n"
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

    private static PulldownEntry Pulldown(string key, string text, string toolTip, IReadOnlyList<ButtonEntry> buttons) =>
        new(key, text, toolTip, Icons, buttons);

    private static ButtonEntry RenameButton(BulkTarget target, Type command, string summary, string skipNote) =>
        new($"BulkRename.{target}", BulkTargetInfo.For(target).Title, command, summary,
            "How to use\n"
            + "  1. Enter the text to find and the replacement text.\n"
            + "  2. Turn on Match case if the search should be case-sensitive.\n"
            + "  3. The footer shows a live match count as you type.\n"
            + "  4. Click Rename: every matching name changes in one transaction.\n\n"
            + "Notes\n"
            + "  • Leave Replace empty to delete the found text from names.\n"
            + "  • Renames that would duplicate an existing name are reported, not attempted.\n"
            + $"  • {skipNote}\n"
            + "  • The window stays open while you work in the model.",
            Icons);

    private static ButtonEntry DeleteButton(BulkTarget target, Type command, string summary, string skipNote) =>
        new($"BulkDelete.{target}", BulkTargetInfo.For(target).Title, command, summary,
            "How to use\n"
            + "  1. Search and tick the items to remove (All and None help).\n"
            + "  2. The footer shows a live \"selected of total\" count.\n"
            + "  3. Click Delete Selected and confirm: everything ticked goes in one transaction.\n\n"
            + "Notes\n"
            + "  • Destructive: only Ctrl+Z brings deleted items back.\n"
            + $"  • {skipNote}\n"
            + "  • The window stays open while you work in the model.",
            Icons);
}
