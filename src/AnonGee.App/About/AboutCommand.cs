using AnonGee.Core.Product;
using AnonGee.Revit.Hosting;
using AnonGee.UI.About;
using AnonGee.UI.Windows;
using Autodesk.Revit.Attributes;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.App.About;

/// <summary>Shows which AnonGee version is installed (or brings the window to the front).</summary>
[Transaction(TransactionMode.ReadOnly)]
public sealed class AboutCommand : AnonGeeCommand
{
    /// <summary>Ribbon, icon and window key.</summary>
    public const string ToolKey = "About";

    /// <inheritdoc />
    protected override string ToolName => "About AnonGee";

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);
        var revit = app.Application;
        ServiceHost.Provider.GetRequiredService<IWindowManager>().ShowSingle(ToolKey, () =>
            new AboutWindow(new AboutViewModel(
                ProductVersion.Parse(AnonGeeApplication.Version),
                $"Autodesk Revit {revit.SubVersionNumber} ({revit.VersionBuild})")));
        return Result.Succeeded;
    }
}
