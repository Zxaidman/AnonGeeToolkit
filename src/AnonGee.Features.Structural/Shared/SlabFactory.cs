using AnonGee.Core.Diagnostics;
using Autodesk.Revit.DB;

namespace AnonGee.Features.Structural.Slabs;

/// <summary>Creates sketch-based slabs. Callers open the transaction.</summary>
/// <remarks>
/// One <c>Floor.Create</c> path for both kinds: the category of the new element follows the
/// category of the type passed in, so a Foundation Slab type makes a foundation slab.
/// </remarks>
public static class SlabFactory
{
    /// <summary>Creates a slab from closed, horizontal <paramref name="loops"/> (outer boundary and openings).</summary>
    /// <param name="document">The model, inside an open transaction.</param>
    /// <param name="loops">Boundary loops.</param>
    /// <param name="typeId">A Floor or Foundation Slab type.</param>
    /// <param name="levelId">The level the slab is hosted on.</param>
    /// <param name="structural">Value for the Structural flag.</param>
    /// <param name="slopeArrow">Slope arrow to replay, or null for a flat slab.</param>
    /// <param name="slope">Slope along the arrow (rise over run).</param>
    /// <param name="usedSlopeArrow">True when the sloped overload succeeded.</param>
    public static Floor Create(
        Document document,
        IList<CurveLoop> loops,
        ElementId typeId,
        ElementId levelId,
        bool structural,
        Line? slopeArrow,
        double slope,
        out bool usedSlopeArrow)
    {
        ArgumentNullException.ThrowIfNull(document);
        usedSlopeArrow = false;
        if (slopeArrow is not null)
        {
            try
            {
                var sloped = Floor.Create(document, loops, typeId, levelId, structural, slopeArrow, slope);
                usedSlopeArrow = true;
                return sloped;
            }
            catch (Autodesk.Revit.Exceptions.ApplicationException ex)
            {
                // Revit rejects some arrows (outside the boundary, degenerate); keep the slab flat
                // and let the caller report the lost slope.
                FileLog.Info($"Sloped Floor.Create refused, creating flat: {ex.Message}");
            }
        }

        var floor = Floor.Create(document, loops, typeId, levelId);
        SetStructural(floor, structural);
        return floor;
    }

    /// <summary>Sets the Structural flag when the slab exposes it as writable.</summary>
    public static void SetStructural(Element slab, bool structural)
    {
        ArgumentNullException.ThrowIfNull(slab);
        var flag = slab.get_Parameter(BuiltInParameter.FLOOR_PARAM_IS_STRUCTURAL);
        if (flag is { IsReadOnly: false })
        {
            flag.Set(structural ? 1 : 0);
        }
    }
}
