using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Structural;

/// <summary>Registers the services of the Structural tools.</summary>
public static class StructuralServiceCollectionExtensions
{
    /// <summary>Adds the services the Structural tools need. Called once by the add-in at startup.</summary>
    public static IServiceCollection AddStructuralTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // ── Auto Level Manager (AutoLevel/) ──
        // The model behind the level window, and the DXF/DWG text reader (ACadSharp).
        services.AddSingleton<AutoLevel.IAutoLevelRepository, AutoLevel.RevitAutoLevelRepository>();
        services.AddSingleton<AutoLevel.ICadTextReader, AutoLevel.AcadTextReader>();
        // ── end Auto Level Manager ──

        return services;
    }
}
