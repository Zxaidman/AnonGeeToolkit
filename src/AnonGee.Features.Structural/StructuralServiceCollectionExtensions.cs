using AnonGee.Features.Structural.ConvertColumn;
using AnonGee.Features.Structural.ConvertFloor;
using AnonGee.Features.Structural.DrawFloor;
using AnonGee.Features.Structural.RoundElementDist;
using Microsoft.Extensions.DependencyInjection;

namespace AnonGee.Features.Structural;

/// <summary>Registers the services of the Structural tools.</summary>
public static class StructuralServiceCollectionExtensions
{
    /// <summary>Adds the services the Structural tools need. Called once by the add-in at startup.</summary>
    public static IServiceCollection AddStructuralTools(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        // StrucBIM stack: Round Element Distance, Draw Floor, Convert Floor.
        services.AddSingleton<IElementDistanceService, RevitElementDistanceService>();
        services.AddSingleton<RegionScanner>(); // Holds Draw Floor's scan cache for the session.
        services.AddSingleton<ISlabConversionService, RevitSlabConversionService>();

        // Labs: Convert Column (Structural Column <-> Structural Wall).
        services.AddSingleton<IColumnWallConversionService, RevitColumnWallConversionService>();

        // ── Auto Level Manager (AutoLevel/) ──
        // The model behind the level window, and the DXF/DWG text reader (ACadSharp).
        services.AddSingleton<AutoLevel.IAutoLevelRepository, AutoLevel.RevitAutoLevelRepository>();
        services.AddSingleton<AutoLevel.ICadTextReader, AutoLevel.AcadTextReader>();
        // ── end Auto Level Manager ──

        return services;
    }
}
