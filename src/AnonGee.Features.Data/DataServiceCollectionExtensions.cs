using AnonGee.Features.Data.ParameterSync;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Data;

/// <summary>Registers the data tools' services.</summary>
public static class DataServiceCollectionExtensions
{
    /// <summary>Adds the services the data tools need.</summary>
    public static IServiceCollection AddData(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IParameterSyncRepository, RevitParameterSyncRepository>();
        services.AddSingleton<IParameterSyncWorkbook, ParameterSyncWorkbook>();
        return services;
    }
}
