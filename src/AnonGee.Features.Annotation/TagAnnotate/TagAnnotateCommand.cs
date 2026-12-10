using AnonGee.Core.Settings;
using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Annotation.TagAnnotate;

/// <summary>Labs › Tag and Annotate: one modeless window to tag, arrange tags and dimension the active view.</summary>
[Transaction(TransactionMode.Manual)] // Every change opens its own named transaction.
public sealed class TagAnnotateCommand : AnonGeeCommand
{
    /// <summary>Window and icon key.</summary>
    public const string Key = "TagAnnotate";

    /// <summary>The tool name, as the window and the Undo menu show it.</summary>
    public const string Title = "Tag and Annotate";

    /// <inheritdoc />
    protected override string ToolName => Title;

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () =>
            new TagAnnotateWindow(
                new TagAnnotateViewModel(
                    services.GetRequiredService<ITagAnnotateRepository>(),
                    services.GetRequiredService<ISettingsStore>()),
                Key));
        return Result.Succeeded;
    }
}
