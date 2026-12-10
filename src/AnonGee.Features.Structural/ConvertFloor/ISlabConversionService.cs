using AnonGee.Core.Results;
using AnonGee.Core.Slabs;
using AnonGee.Revit.Documents;

namespace AnonGee.Features.Structural.ConvertFloor;

/// <summary>The slabs picked for conversion.</summary>
/// <param name="Document">The model.</param>
/// <param name="SlabIds">Sketch-based floors and foundation slabs among the selection.</param>
/// <param name="Ignored">Selected elements that are not such slabs.</param>
public sealed record SlabSelection(DocumentKey Document, IReadOnlyList<long> SlabIds, int Ignored);

/// <summary>What a conversion run did.</summary>
/// <param name="Report">Per-slab results, groups and accepted losses.</param>
/// <param name="Converted">Slabs replaced.</param>
/// <param name="Attempted">Slabs attempted.</param>
public sealed record ConversionOutcome(RunReport Report, int Converted, int Attempted);

/// <summary>
/// Model access for Convert Floor. The window's view model uses only this interface, so it never
/// touches the Revit API and can be tested with a fake.
/// </summary>
public interface ISlabConversionService
{
    /// <summary>The selected slabs, or asks the user to pick some (filtered to slabs).</summary>
    /// <returns>Null when the user cancelled or picked nothing.</returns>
    Task<SlabSelection?> SelectAsync();

    /// <summary>Plans the conversion of <paramref name="slabIds"/>: target type, blockers, losses. Changes nothing.</summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<IReadOnlyList<SlabConversionPlan>> PlanAsync(DocumentKey document, IReadOnlyList<long> slabIds, SlabConvertSettings settings);

    /// <summary>
    /// Converts <paramref name="slabIds"/> as one undo step. Each slab is planned again first and
    /// skipped if it is now blocked; each runs in its own sub-transaction, so one failure rolls
    /// back that slab only.
    /// </summary>
    /// <exception cref="ModelChangedException">The active model is not <paramref name="document"/>.</exception>
    Task<ConversionOutcome> ConvertAsync(DocumentKey document, IReadOnlyList<long> slabIds, SlabConvertSettings settings);
}
