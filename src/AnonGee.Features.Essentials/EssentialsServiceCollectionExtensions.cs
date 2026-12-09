using AnonGee.Features.Essentials.BulkTools;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Essentials;

/// <summary>Registers the Essential panel's services.</summary>
public static class EssentialsServiceCollectionExtensions
{
    /// <summary>Adds the services the Essential tools need.</summary>
    public static IServiceCollection AddEssentials(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IBulkTargetRepository, RevitBulkTargetRepository>();
        return services;
    }
}
