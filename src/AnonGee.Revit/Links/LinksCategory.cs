using AnonGee.Core.Links;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Views;
using Autodesk.Revit.DB;

namespace AnonGee.Revit.Links;

/// <summary>
/// Shows or hides the whole Revit Links category in a view, handling a view template that
/// locks the setting. Shared by Toggle Links and Link Manager.
/// </summary>
public static class LinksCategory
{
    /// <summary>The template setting that controls Revit Links visibility (V/G › Revit Links).</summary>
    public const BuiltInParameter TemplateSetting = BuiltInParameter.VIS_GRAPHICS_RVT_LINKS;

    private static ElementId CategoryId => new(BuiltInCategory.OST_RvtLinks);

    /// <summary>The category's state in <paramref name="view"/>.</summary>
    public static LinksCategoryState StateOf(View? view)
    {
        if (view is null || view.IsTemplate || !view.CanCategoryBeHidden(CategoryId))
        {
            return LinksCategoryState.NotApplicable;
        }

        return new LinksCategoryState(true, view.GetCategoryHidden(CategoryId), view.TemplateControlling(TemplateSetting)?.Name);
    }

    /// <summary>
    /// Hides or shows the category in <paramref name="view"/> in one named transaction, first
    /// applying <paramref name="fix"/> if a template locks the setting.
    /// </summary>
    /// <exception cref="System.InvalidOperationException">The view cannot show or hide the category, or a template locks it and <paramref name="fix"/> is None.</exception>
    public static void SetHidden(Document document, View view, bool hidden, ViewTemplateFix fix)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(view);
        var state = StateOf(view);
        if (!state.CanHide)
        {
            throw new InvalidOperationException("Revit Links cannot be shown or hidden in this view.");
        }

        if (state.ControllingTemplate is not null && fix == ViewTemplateFix.None)
        {
            throw new InvalidOperationException(
                $"The view template \"{state.ControllingTemplate}\" controls Revit Links in this view, so the change would have no effect.");
        }

        document.Change(hidden ? "AnonGee · Hide Revit Links" : "AnonGee · Show Revit Links", () =>
        {
            view.ApplyTemplateFix(TemplateSetting, fix);
            view.SetCategoryHidden(CategoryId, hidden);
        });
    }
}
