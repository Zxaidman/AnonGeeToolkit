using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Geometry3D;

/// <summary>
/// What a box is fitted around: one element's or room's outline in plan and its height range,
/// read from the model by the Revit layer. Feet.
/// </summary>
/// <param name="Id">Element id in the model it came from.</param>
/// <param name="Label">What the user sees ("Walls · Basic Wall 200", "Room 101 Kitchen").</param>
/// <param name="PlanPoints">Points of its outline or geometry, projected to plan.</param>
/// <param name="MinZ">Lowest point.</param>
/// <param name="MaxZ">Highest point.</param>
public sealed record BoxSource(long Id, string Label, IReadOnlyList<Point2> PlanPoints, double MinZ, double MaxZ)
{
    /// <summary>True when there is something to fit around.</summary>
    public bool HasGeometry => PlanPoints.Count > 0 && double.IsFinite(MinZ) && double.IsFinite(MaxZ) && MaxZ >= MinZ;
}

/// <summary>How a fitted box is turned in plan.</summary>
public enum BoxAlignment
{
    /// <summary>Sides parallel to the model X and Y axes.</summary>
    ModelAxes,

    /// <summary>Turned to the smallest footprint, so a skewed wing or a diagonal wall gets a tight box.</summary>
    Tightest,
}

/// <summary>Fits <see cref="OrientedBox"/>es around <see cref="BoxSource"/>s.</summary>
public static class BoxFitter
{
    /// <summary>
    /// Smallest side Revit gets (feet): about 30 mm. A section box or crop with a zero side is
    /// refused, and one wall line or a flat slab has one.
    /// </summary>
    public const double MinimumSide = 0.1;

    /// <summary>One box around every source that has geometry.</summary>
    /// <param name="sources">What to fit around.</param>
    /// <param name="alignment">Model axes, or the tightest rotation.</param>
    /// <param name="side">Offset added on the four sides (feet).</param>
    /// <param name="vertical">Offset added at top and bottom (feet).</param>
    /// <returns>Null when no source has geometry.</returns>
    public static OrientedBox? Fit(IEnumerable<BoxSource> sources, BoxAlignment alignment, double side = 0, double vertical = 0)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var usable = sources.Where(s => s.HasGeometry).ToList();
        if (usable.Count == 0)
        {
            return null;
        }

        var points = usable.SelectMany(s => s.PlanPoints).ToList();
        var plan = alignment == BoxAlignment.Tightest ? MinimumAreaRectangle.Of(points) : MinimumAreaRectangle.AxisAligned(points);
        var box = new OrientedBox(plan, usable.Min(s => s.MinZ), usable.Max(s => s.MaxZ));
        return box.Expand(side, vertical).AtLeast(MinimumSide);
    }

    /// <summary>One box per source (sources without geometry are left out), keeping each source with its box.</summary>
    public static IReadOnlyList<(BoxSource Source, OrientedBox Box)> FitEach(
        IEnumerable<BoxSource> sources, BoxAlignment alignment, double side = 0, double vertical = 0)
    {
        ArgumentNullException.ThrowIfNull(sources);
        var result = new List<(BoxSource, OrientedBox)>();
        foreach (var source in sources)
        {
            if (Fit([source], alignment, side, vertical) is { } box)
            {
                result.Add((source, box));
            }
        }

        return result;
    }
}
