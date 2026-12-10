using AnonGee.Features.ModelHealth.Health;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.ModelHealth;

/// <summary>Registers Model Health's services.</summary>
public static class ModelHealthServiceCollectionExtensions
{
    /// <summary>Adds the services Model Health needs.</summary>
    public static IServiceCollection AddModelHealth(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IModelHealthRepository, RevitModelHealthRepository>();
        services.AddSingleton<IReportExporter, ReportExporter>();
        return services;
    }
}
