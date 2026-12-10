using Autodesk.Revit.DB;

namespace AnonGee.Revit.Views;

/// <summary>How to change a view whose template locks a setting the user wants to change.</summary>
public enum ViewTemplateFix
{
    /// <summary>No template controls the setting; change the view directly.</summary>
    None,

    /// <summary>Stop the template controlling that one setting. Every view using the template is affected.</summary>
    ReleaseSetting,

    /// <summary>Remove the template from this view only.</summary>
    RemoveTemplate,
}

/// <summary>
/// View template checks shared by every tool that changes a view's settings
/// (Link Manager, Toggle Links, Bulk View Template Apply).
/// </summary>
/// <remarks>
/// A view whose template includes a setting ignores direct changes to it, so a tool would
/// appear to do nothing. Ask <see cref="TemplateControlling"/> first; if it returns a template,
/// let the user choose a <see cref="ViewTemplateFix"/> and apply it with
/// <see cref="ApplyTemplateFix"/> inside the same transaction as the change.
/// </remarks>
public static class ViewTemplateExtensions
{
    /// <summary>
    /// The template applied to <paramref name="view"/> if it controls <paramref name="setting"/>,
    /// else null (no template, or the template leaves the setting to the view).
    /// </summary>
    public static View? TemplateControlling(this View view, BuiltInParameter setting)
    {
        ArgumentNullException.ThrowIfNull(view);
        if (view.ViewTemplateId == ElementId.InvalidElementId
            || view.Document.GetElement(view.ViewTemplateId) is not View template)
        {
            return null;
        }

        return template.GetNonControlledTemplateParameterIds().Contains(new ElementId(setting)) ? null : template;
    }

    /// <summary>Stops <paramref name="template"/> controlling <paramref name="setting"/>. Needs an open transaction.</summary>
    public static void StopControlling(this View template, BuiltInParameter setting)
    {
        ArgumentNullException.ThrowIfNull(template);
        var nonControlled = template.GetNonControlledTemplateParameterIds();
        var id = new ElementId(setting);
        if (!nonControlled.Contains(id))
        {
            nonControlled.Add(id);
            template.SetNonControlledTemplateParameterIds(nonControlled);
        }
    }

    /// <summary>
    /// Applies <paramref name="fix"/> so that <paramref name="view"/> accepts a direct change to
    /// <paramref name="setting"/>. Does nothing for <see cref="ViewTemplateFix.None"/> or when no
    /// template controls the setting. Needs an open transaction.
    /// </summary>
    public static void ApplyTemplateFix(this View view, BuiltInParameter setting, ViewTemplateFix fix)
    {
        ArgumentNullException.ThrowIfNull(view);
        var template = view.TemplateControlling(setting);
        if (template is null)
        {
            return;
        }

        switch (fix)
        {
            case ViewTemplateFix.ReleaseSetting:
                template.StopControlling(setting);
                break;
            case ViewTemplateFix.RemoveTemplate:
                view.ViewTemplateId = ElementId.InvalidElementId;
                break;
            case ViewTemplateFix.None:
                break;
            default:
                throw new ArgumentOutOfRangeException(nameof(fix), fix, null);
        }
    }
}
