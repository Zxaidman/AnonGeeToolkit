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
        return services;
    }
}
