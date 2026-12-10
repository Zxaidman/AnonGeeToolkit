using AnonGee.Core.Bridge;
using AnonGee.Features.Modeling.Bridge;
using AnonGee.Features.Modeling.Bridge.Commands;
using AnonGee.Features.Modeling.Inp;
using AnonGee.Features.Modeling.RcAutomation;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Modeling;

/// <summary>Registers the services of the Modeling tools.</summary>
public static class ModelingServiceCollectionExtensions
{
    /// <summary>Adds the services the Modeling tools need. Called once by the add-in at startup.</summary>
    public static IServiceCollection AddModelingTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IRcAutomationService, RevitRcAutomationService>();

        // Excel bridge: one job folder, one runner, one HTTP server (started by BridgeStartup.Start).
        services.AddSingleton(_ => new JobStore(BridgePaths.Home()));
        services.AddSingleton(_ => new BridgeCommandSet());
        services.AddSingleton<BridgeJobRunner>();
        services.AddSingleton<BridgeServer>();

        // BIM Generation and FramewinToBIM: one .inp creation path.
        services.AddSingleton<IInpBuildService, RevitInpBuildService>();
        return services;
    }
}
