using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Dev;

/// <summary>Registers the services of the Dev tools.</summary>
public static class DevServiceCollectionExtensions
{
    /// <summary>Adds the services the Dev tools need. Called once by the add-in at startup.</summary>
    public static IServiceCollection AddDevTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        return services;
    }
}
