using AnonGee.Revit.Documents;
using AnonGee.Revit.Hosting;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.DB;
using Autodesk.Revit.UI;

namespace AnonGee.Features.Essentials.ToggleRevitLinks;

/// <summary>
/// Shows or hides the Revit Links category in the active view, with one click.
/// </summary>
/// <remarks>
/// <para>Ported from <c>Modify.stack/ToggleLinked.pushbutton</c>.</para>
/// <para>
/// If the view's template controls Revit Links visibility, toggling the view would
/// do nothing, so the user chooses: stop the template controlling that one setting,
/// or remove the template from the view. Both and the toggle are one undo step.
/// </para>
/// <para>A one-shot command, not a window: there is nothing to keep open.</para>
/// </remarks>
[Transaction(TransactionMode.Manual)]
public sealed class ToggleRevitLinksCommand : AnonGeeCommand
{
    private const string Title = "Toggle Revit Links";

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var document = app.RequireActiveDocument();
        var view = document.ActiveView;
        var linksCategory = new ElementId(BuiltInCategory.OST_RvtLinks);

        if (view is null || !view.CanCategoryBeHidden(linksCategory))
        {
            TaskDialog.Show(Title, "Revit Links cannot be shown or hidden in this view.");
            return Result.Cancelled;
        }

        var template = ControllingTemplate(document, view);
        var fix = template is null ? TemplateFix.None : AskHowToFix(template);
        if (fix == TemplateFix.Cancelled)
        {
            return Result.Cancelled;
        }

        document.Change(Title, () =>
        {
            if (fix == TemplateFix.ReleaseSetting)
            {
                ReleaseLinksFromTemplate(template!);
            }
            else if (fix == TemplateFix.RemoveTemplate)
            {
                view.ViewTemplateId = ElementId.InvalidElementId;
            }

            view.SetCategoryHidden(linksCategory, !view.GetCategoryHidden(linksCategory));
            return true;
        });

        return Result.Succeeded;
    }

    /// <summary>The view's template if it controls Revit Links visibility, else null.</summary>
    private static View? ControllingTemplate(Document document, View view)
    {
        if (view.ViewTemplateId == ElementId.InvalidElementId
            || document.GetElement(view.ViewTemplateId) is not View template)
        {
            return null;
        }

        var linksSetting = new ElementId(BuiltInParameter.VIS_GRAPHICS_RVT_LINKS);
        return template.GetNonControlledTemplateParameterIds().Contains(linksSetting) ? null : template;
    }

    private static void ReleaseLinksFromTemplate(View template)
    {
        var nonControlled = template.GetNonControlledTemplateParameterIds();
        nonControlled.Add(new ElementId(BuiltInParameter.VIS_GRAPHICS_RVT_LINKS));
        template.SetNonControlledTemplateParameterIds(nonControlled);
    }

    private static TemplateFix AskHowToFix(View template)
    {
        var dialog = new TaskDialog(Title)
        {
            MainIcon = TaskDialogIcon.TaskDialogIconWarning,
            MainInstruction = "A view template controls Revit Links here",
            MainContent = $"The view template \"{template.Name}\" controls Revit Links visibility on this view, so toggling would have no effect. How do you want to fix it?",
            CommonButtons = TaskDialogCommonButtons.Cancel,
            DefaultButton = TaskDialogResult.Cancel,
        };
        dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink1,
            "Edit the template", "Stop it controlling Revit Links; every view using it is affected.");
        dialog.AddCommandLink(TaskDialogCommandLinkId.CommandLink2,
            "Remove the template from this view", "Only this view changes.");

        return dialog.Show() switch
        {
            TaskDialogResult.CommandLink1 => TemplateFix.ReleaseSetting,
            TaskDialogResult.CommandLink2 => TemplateFix.RemoveTemplate,
            _ => TemplateFix.Cancelled,
        };
    }

    private enum TemplateFix
    {
        None,
        ReleaseSetting,
        RemoveTemplate,
        Cancelled,
    }
}
