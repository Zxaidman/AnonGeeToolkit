using AnonGee.Features.Rebar.BbsGenerator;
using AnonGee.Features.Rebar.Shared;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Rebar;

/// <summary>Registers the services of the Rebar tools.</summary>
public static class RebarServiceCollectionExtensions
{
    /// <summary>Adds the services the Rebar tools need. Called once by the add-in at startup.</summary>
    public static IServiceCollection AddRebarTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddSingleton<IRebarViewRepository, RevitRebarViewRepository>();
        services.AddSingleton<IBbsRebarReader, RevitBbsRebarReader>();
        services.AddSingleton<IParameterListEditor, ParameterListEditor>();
        return services;
    }
}
