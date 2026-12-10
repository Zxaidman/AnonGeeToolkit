using AnonGee.Features.Essentials.LinkManager;
using AnonGee.Revit.Documents;
using AnonGee.Revit.Hosting;
using AnonGee.Revit.Links;
using AnonGee.Revit.Views;
using AnonGee.UI.Dialogs;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials.ToggleRevitLinks;

/// <summary>
/// Shows or hides the Revit Links category in the active view, with one click.
/// </summary>
/// <remarks>
/// <para>Ported from <c>Modify.stack/ToggleLinked.pushbutton</c>.</para>
/// <para>
/// Superseded by Link Manager's visibility card, which runs the same shared code
/// (<see cref="LinksCategory"/>, <see cref="LinksTemplatePrompt"/>). This one-click button stays
/// until Link Manager has been checked in Revit, then goes.
/// </para>
/// <para>
/// If the view's template controls Revit Links visibility, toggling the view would do
/// nothing, so the user chooses: stop the template controlling that one setting, or remove
/// the template from the view. Both and the toggle are one undo step.
/// </para>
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
        var dialogs = ServiceHost.Provider.GetRequiredService<IDialogService>();
        var state = LinksCategory.StateOf(view);

        if (!state.CanHide)
        {
            dialogs.Alert(Title, "Revit Links cannot be shown or hidden in this view.", MessageKind.Warning);
            return Result.Cancelled;
        }

        var fix = ViewTemplateFix.None;
        if (state.ControllingTemplate is { } template)
        {
            if (LinksTemplatePrompt.Ask(dialogs, Title, template) is not { } chosen)
            {
                return Result.Cancelled;
            }

            fix = chosen;
        }

        LinksCategory.SetHidden(document, view, !state.IsHidden, fix);
        return Result.Succeeded;
    }
}
