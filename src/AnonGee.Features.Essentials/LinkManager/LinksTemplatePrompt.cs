using AnonGee.Revit.Views;
using AnonGee.UI.Windows;

namespace AnonGee.Features.Essentials.LinkManager;

/// <summary>
/// The one question Toggle Links and Link Manager ask when a view template locks Revit Links
/// visibility: edit the template, or take it off this view.
/// </summary>
public static class LinksTemplatePrompt
{
    /// <summary>The two choices, in the order <see cref="Ask"/> offers them.</summary>
    public static IReadOnlyList<string> Options { get; } =
    [
        "Edit the template: stop it controlling Revit Links (every view using it changes)",
        "Remove the template from this view (only this view changes)",
    ];

    /// <summary>Asks how to get past <paramref name="templateName"/>; null when the user cancels.</summary>
    public static ViewTemplateFix? Ask(IDialogService dialogs, string title, string templateName)
    {
        ArgumentNullException.ThrowIfNull(dialogs);
        var choice = dialogs.Choose(
            title,
            $"The view template \"{templateName}\" controls Revit Links visibility in this view, so the change would have no effect. "
            + "Both choices and the change are one Undo step.",
            Options);
        return choice switch
        {
            0 => ViewTemplateFix.ReleaseSetting,
            1 => ViewTemplateFix.RemoveTemplate,
            _ => null,
        };
    }
}
