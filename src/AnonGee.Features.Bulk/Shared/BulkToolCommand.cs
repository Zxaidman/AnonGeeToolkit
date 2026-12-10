using AnonGee.Revit.Hosting;
using AnonGee.UI.Windows;
using Autodesk.Revit.UI;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Bulk.Shared;

/// <summary>
/// A ribbon command that opens one modeless Bulk window (a second click brings the open one
/// forward). Each tool only says how to build its window.
/// </summary>
public abstract class BulkToolCommand : AnonGeeCommand
{
    /// <summary>Window and icon key, also the ribbon button id.</summary>
    protected abstract string Key { get; }

    /// <summary>Builds the window from the add-in's services.</summary>
    protected abstract ToolWindow CreateWindow(IServiceProvider services);

    /// <inheritdoc />
    protected override Result Run(UIApplication app)
    {
        var services = ServiceHost.Provider;
        services.GetRequiredService<IWindowManager>().ShowSingle(Key, () => CreateWindow(services));
        return Result.Succeeded;
    }
}
