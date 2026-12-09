using AnonGee.Features.Essentials.BulkTools;
using AnonGee.Features.Essentials.Resources;
using AnonGee.Features.Essentials.ToggleRevitLinks;

namespace AnonGee.App.Ribbon;

/// <summary>
/// What the AnonGee ribbon shows. Mirrors the pyRevit tab's panels and stacks; each
/// release adds the tools it ports.
/// </summary>
/// <remarks>
/// Tooltip text is carried over from each pushbutton's bundle.yaml. Version lines
/// are dropped: the whole add-in has one version, shown in the log and installer.
/// </remarks>
internal static class RibbonLayout
{
    /// <summary>
    /// Ribbon tab name. Separate from the pyRevit "AnonGee" tab while both exist, so
    /// it is always clear which engine ran a tool. Becomes "AnonGee" at 3.0.0.
    /// </summary>
    public const string TabName = "AnonGee Beta";

    private const string Essentials = ToolIcons.AssemblyName;

    public static IReadOnlyList<PanelEntry> Panels { get; } =
    [
        new PanelEntry("Essential",
        [
            new StackEntry(
            [
                BulkPulldown("BulkRename", "Bulk Rename", "Find and replace in many names at once.",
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
                ]),
                BulkPulldown("BulkDelete", "Bulk Delete", "Delete many unused styles and patterns at once.",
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
                ]),
            ]),
            new StackEntry(
            [
                new ButtonEntry("ToggleRevitLinks", "Toggle\nLinks", typeof(ToggleRevitLinksCommand),
                    "Shows or hides linked Revit models in the active view.",
                    "One click toggles the Revit Links category in the current view.\n\n"
                    + "If the view template controls Revit Links visibility, you choose: stop the template "
                    + "controlling that setting (affects every view using it), or remove the template from "
                    + "this view. Undo reverses the whole change with one Ctrl+Z.",
                    Essentials),
            ]),
        ]),
    ];

    private static PulldownEntry BulkPulldown(string key, string text, string toolTip, IReadOnlyList<ButtonEntry> buttons) =>
        new(key, text, toolTip, Essentials, buttons);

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
            Essentials);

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
            Essentials);
}
