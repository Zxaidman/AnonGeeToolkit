using AnonGee.Features.Bulk.Duplicate;
using AnonGee.Features.Bulk.ParameterEdit;
using AnonGee.Features.Bulk.Purge;
using AnonGee.Features.Bulk.Renumber;
using AnonGee.Features.Bulk.Resources;
using AnonGee.Features.Bulk.ViewFilters;
using AnonGee.Features.Bulk.ViewTemplateApply;
using AnonGee.Features.Bulk.WorksetAssign;

namespace AnonGee.App.Ribbon.Features;

/// <summary>
/// Ribbon buttons of AnonGee.Features.Bulk, and the one "Bulk" drop-down that holds every
/// edit-many-at-once tool (Rename and Delete included). <see cref="RibbonLayout"/> decides
/// where it sits.
/// </summary>
internal static class BulkRibbon
{
    private const string Icons = ToolIcons.AssemblyName;

    private const string Common =
        "\n\nEvery Bulk tool\n"
        + "  • Pick the element type at the top left (your three most used come first), tick items.\n"
        + "  • The preview on the right is exactly what Apply does; nothing changes before Apply.\n"
        + "  • Apply runs in one step: one Ctrl+Z undoes all of it. Items Revit refuses are skipped and counted.\n"
        + "  • The window stays open while you work in the model.";

    public static ButtonEntry ParameterEdit { get; } = new(ParameterEditCommand.ToolKey, "Parameter Edit", typeof(ParameterEditCommand),
        "Change one parameter on many elements: set, prefix, suffix, find and replace, case, clear, calculate, formula or sequence.",
        "How to use\n"
        + "  1. Pick the elements: a category, Selected Elements, Elements in Active View or All Model Elements.\n"
        + "  2. Pick the parameter (instance or type) and an operation.\n"
        + "  3. Where (optional): only elements that pass these conditions are changed. Select puts them in Revit's selection.\n"
        + "  4. Formula: {Mark}-{Level} for text, {Width} * 2 for a number. Sequence: D-01, D-02... in list order.\n"
        + "  5. Calculate works in the value's own units: 3000 mm × 1.1 = 3300 mm. Read-only values show as skipped." + Common,
        Icons);

    public static ButtonEntry Purge { get; } = new(PurgeCommand.ToolKey, "Purge and Cleanup", typeof(PurgeCommand),
        "List unused families, types, materials, filters, templates and patterns, or views on no sheet, and purge the ones you tick.",
        "How to use\n"
        + "  1. Pick the element type: only unused items are listed, nothing is ticked.\n"
        + "  2. Deep scan also lists what becomes unused once those go (slower, never changes the model).\n"
        + "  3. Tick what to purge and Apply: each item is checked again just before it is deleted." + Common,
        Icons);

    public static ButtonEntry Renumber { get; } = new(RenumberCommand.ToolKey, "Renumber", typeof(RenumberCommand),
        "Renumber sheets, rooms, doors, windows, levels or grids with prefix, counter and suffix.",
        "How to use\n"
        + "  1. Pick the element type and tick the items.\n"
        + "  2. Set prefix, start, step, digits and suffix; pick the order (number, name, position, level).\n"
        + "  3. Sheet numbers must stay unique: a number held by an unticked sheet shows as a conflict.\n"
        + "  4. Swapping numbers between ticked items works (A101 ↔ A102)." + Common,
        Icons);

    public static ButtonEntry Duplicate { get; } = new(DuplicateCommand.ToolKey, "Duplicate", typeof(DuplicateCommand),
        "Copy many views, sheets or view templates at once, with detailing or as dependents, named by a pattern.",
        "How to use\n"
        + "  1. Pick Views, Sheets or View Templates and tick what to copy.\n"
        + "  2. Pick how to copy and how many copies each (1 to 50).\n"
        + "  3. Name pattern: {name} is the source name, {n} the copy number.\n"
        + "  4. Items Revit cannot copy that way show as skipped with the reason." + Common,
        Icons);

    public static ButtonEntry ViewTemplateApply { get; } = new(ViewTemplateApplyCommand.ToolKey, "View Template Apply", typeof(ViewTemplateApplyCommand),
        "Apply view templates to many views by rules.",
        "How to use\n"
        + "  1. Tick the views.\n"
        + "  2. Add rules: when Category (view type), Name, Level or a parameter matches → template.\n"
        + "  3. The first rule that matches a view wins." + Common,
        Icons);

    public static ButtonEntry ViewFilters { get; } = new(ViewFiltersCommand.ToolKey, "View Filters", typeof(ViewFiltersCommand),
        "Add or remove a set of view filters on many views or view templates at once.",
        "How to use\n"
        + "  1. Pick Views or View Templates at the top left and tick them.\n"
        + "  2. Choose Add or Remove and tick the filters.\n"
        + "  3. The preview shows each view's filters now and after.\n"
        + "  4. A view whose template controls filters is skipped unless you choose to release the setting\n"
        + "     or remove the template." + Common,
        Icons);

    public static ButtonEntry WorksetAssign { get; } = new(WorksetAssignCommand.ToolKey, "Workset Assign", typeof(WorksetAssignCommand),
        "Move many elements to worksets by rules: category, level, name or any parameter.",
        "How to use\n"
        + "  1. Pick the element type and tick the elements (workshared models only).\n"
        + "  2. Add rules: when Level is Level 1 → Workset Architecture. The first match wins.\n"
        + "  3. Hosted and grouped elements follow their host or group; borrowed elements are skipped." + Common,
        Icons);

    public static PulldownEntry Bulk { get; } = new("BulkTools", "Bulk", "Bulk tools: edit many elements at once with a live preview and one Undo.",
        Icons, [EssentialsRibbon.BulkRename, EssentialsRibbon.BulkDelete, ParameterEdit, Purge, Renumber, Duplicate, ViewTemplateApply, ViewFilters, WorksetAssign],
        IconKey: ParameterEditCommand.ToolKey);
}
