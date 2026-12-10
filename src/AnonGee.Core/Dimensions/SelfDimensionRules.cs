namespace AnonGee.Core.Dimensions;

/// <summary>What kind of element AutoDIM is dimensioning; decides axes and placement.</summary>
public enum DimensionSubject
{
    /// <summary>A wall.</summary>
    Wall,

    /// <summary>Structural framing (beams, braces).</summary>
    Framing,

    /// <summary>A floor, slab or structural foundation.</summary>
    Slab,

    /// <summary>Columns and every other family instance or element.</summary>
    Other,
}

/// <summary>Which of the element's in-plane axes get a dimension.</summary>
public enum DimensionAxes
{
    /// <summary>Every axis that lies in the view plane.</summary>
    Both,

    /// <summary>Only the shorter in-plane extent (the width).</summary>
    WidthOnly,
}

/// <summary>Where the dimension line sits relative to the element.</summary>
public enum DimensionPlacement
{
    /// <summary>Outside the element's extent, by the offset.</summary>
    Outside,

    /// <summary>Inside the element, inset from the edge by the offset.</summary>
    Inset,

    /// <summary>Through the element's centre.</summary>
    OnBody,
}

/// <summary>
/// The pure rules of AutoDIM (Self Dimension): per-category placement and the distances it uses.
/// </summary>
/// <remarks>
/// Ported from <c>Action.stack/AutoDIM.pushbutton</c>. Distances are in millimetres here; the
/// Revit side converts them to feet.
/// <list type="bullet">
/// <item>Grids and levels: chained between them, near their end points (inset).</item>
/// <item>Columns and family instances: both extents, offset outside the bounding box.</item>
/// <item>Walls and beams: width only (the shorter axis), drawn on the body.</item>
/// <item>Floors and slabs: both extents, inset onto the body.</item>
/// </list>
/// </remarks>
public static class SelfDimensionRules
{
    /// <summary>Gap outside the element, inset from its edge, or inset from a datum's end.</summary>
    public const double OffsetMm = 300.0;

    /// <summary>Extra length on each end of the dimension line.</summary>
    public const double LineMarginMm = 150.0;

    /// <summary>|dot| at or above this treats two directions as parallel (about 10°).</summary>
    public const double ParallelMin = 0.985;

    /// <summary>|dot with the view normal| at or below this puts an axis in the view plane.</summary>
    public const double InPlaneMax = 0.150;

    /// <summary>Which axes and placement an element kind gets.</summary>
    public static (DimensionAxes Axes, DimensionPlacement Placement) Classify(DimensionSubject subject) => subject switch
    {
        DimensionSubject.Wall or DimensionSubject.Framing => (DimensionAxes.WidthOnly, DimensionPlacement.OnBody),
        DimensionSubject.Slab => (DimensionAxes.Both, DimensionPlacement.Inset),
        _ => (DimensionAxes.Both, DimensionPlacement.Outside),
    };

    /// <summary>
    /// How far the dimension line sits from the element's centre, sideways.
    /// </summary>
    /// <param name="placement">Where the line goes.</param>
    /// <param name="halfSide">Half the element's extent across the dimension direction.</param>
    /// <param name="offset">The offset, in the same unit as <paramref name="halfSide"/>.</param>
    public static double SideOffset(DimensionPlacement placement, double halfSide, double offset) => placement switch
    {
        DimensionPlacement.Outside => halfSide + offset,
        DimensionPlacement.Inset => Math.Max(0.0, halfSide - offset),
        _ => 0.0,
    };

    /// <summary>
    /// Where along parallel datums the chained dimension sits: pulled in by
    /// <paramref name="offset"/> from the far end, or midway when the datums are shorter than that.
    /// </summary>
    /// <param name="endPositions">Every datum end, measured along the datum direction.</param>
    /// <param name="offset">The inset, in the same unit.</param>
    public static double DatumLinePosition(IEnumerable<double> endPositions, double offset)
    {
        ArgumentNullException.ThrowIfNull(endPositions);
        var ends = endPositions.ToList();
        if (ends.Count == 0)
        {
            throw new ArgumentException("At least one datum end is needed.", nameof(endPositions));
        }

        var lo = ends.Min();
        var hi = ends.Max();
        var place = hi - offset;
        return place < lo ? (lo + hi) * 0.5 : place;
    }

    /// <summary>True when two unit vectors' dot product means "parallel".</summary>
    public static bool IsParallel(double dot) => Math.Abs(dot) >= ParallelMin;

    /// <summary>True when an axis' dot product with the view normal means "lies in the view plane".</summary>
    public static bool IsInViewPlane(double dotWithNormal) => Math.Abs(dotWithNormal) <= InPlaneMax;
}
