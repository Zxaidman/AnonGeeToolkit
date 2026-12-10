using AnonGee.Core.Diagnostics;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling.Bridge;

/// <summary>Starts the bridge's HTTP routes when Revit starts, as pyRevit's <c>startup.py</c> registered them.</summary>
/// <remarks>
/// The add-in calls <see cref="Start"/> once, after the service container is built. The server
/// is a singleton the container owns, so disposing the container at shutdown stops it and frees
/// the port; nothing else is needed. Jobs are only picked up while the Bridge Listener window
/// is watching, exactly as before; <c>/ping</c> and <c>/status</c> answer regardless.
/// </remarks>
public static class BridgeStartup
{
    /// <summary>
    /// Binds the bridge port (48884, or the next free one up to 48892). Never throws: a port that
    /// will not bind is logged and shown by Bridge Check, and Revit starts normally.
    /// </summary>
    /// <returns>True when the routes are being served.</returns>
#pragma warning disable CA1031 // Startup must never take Revit down; every failure is logged.
    public static bool Start(IServiceProvider services)
    {
        try
        {
            ArgumentNullException.ThrowIfNull(services);
            return services.GetRequiredService<BridgeServer>().Start();
        }
        catch (Exception ex)
        {
            FileLog.Error("Bridge: the routes did not start", ex);
            return false;
        }
    }
#pragma warning restore CA1031
}
