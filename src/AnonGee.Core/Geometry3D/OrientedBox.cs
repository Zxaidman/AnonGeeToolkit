using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Geometry3D;

/// <summary>
/// A box with vertical sides, turned about the model Z axis: a <see cref="RotatedRectangle"/>
/// in plan, extruded from <see cref="MinZ"/> to <see cref="MaxZ"/>. All values in feet.
/// </summary>
/// <remarks>
/// Revit's section boxes, sections and callouts are always upright, so a rotation about Z is
/// the only one a box needs. Keeping it that narrow makes every conversion exact and testable.
/// </remarks>
/// <param name="Plan">Footprint.</param>
/// <param name="MinZ">Bottom.</param>
/// <param name="MaxZ">Top.</param>
public readonly record struct OrientedBox(RotatedRectangle Plan, double MinZ, double MaxZ)
{
    /// <summary>Length along the plan U axis.</summary>
    public double Width => Plan.Width;

    /// <summary>Length along the plan V axis.</summary>
    public double Depth => Plan.Depth;

    /// <summary>Height.</summary>
    public double Height => MaxZ - MinZ;

    /// <summary>Rotation of the U axis from model X, in radians.</summary>
    public double Angle => Plan.Angle;

    /// <summary>Unit U axis as a model vector.</summary>
    public Point3 AxisU => new(Plan.AxisU.X, Plan.AxisU.Y, 0);

    /// <summary>Unit V axis as a model vector.</summary>
    public Point3 AxisV => new(Plan.AxisV.X, Plan.AxisV.Y, 0);

    /// <summary>Centre of the box in model coordinates.</summary>
    public Point3 Center
    {
        get
        {
            var u = (Plan.MinU + Plan.MaxU) / 2;
            var v = (Plan.MinV + Plan.MaxV) / 2;
            return (AxisU * u) + (AxisV * v) + new Point3(0, 0, (MinZ + MaxZ) / 2);
        }
    }

    /// <summary>The eight corners in model coordinates (bottom four first).</summary>
    public IReadOnlyList<Point3> Corners()
    {
        var corners = new List<Point3>(8);
        foreach (var z in new[] { MinZ, MaxZ })
        {
            foreach (var (u, v) in new[] { (Plan.MinU, Plan.MinV), (Plan.MaxU, Plan.MinV), (Plan.MaxU, Plan.MaxV), (Plan.MinU, Plan.MaxV) })
            {
                corners.Add((AxisU * u) + (AxisV * v) + new Point3(0, 0, z));
            }
        }

        return corners;
    }

    /// <summary>
    /// The box grown by <paramref name="side"/> on its four sides and <paramref name="vertical"/>
    /// at top and bottom (feet). A negative value shrinks it, never past its centre.
    /// </summary>
    public OrientedBox Expand(double side, double vertical)
    {
        static (double Min, double Max) Grow(double min, double max, double by)
        {
            var mid = (min + max) / 2;
            var half = Math.Max(0, ((max - min) / 2) + by);
            return (mid - half, mid + half);
        }

        var (minU, maxU) = Grow(Plan.MinU, Plan.MaxU, side);
        var (minV, maxV) = Grow(Plan.MinV, Plan.MaxV, side);
        var (minZ, maxZ) = Grow(MinZ, MaxZ, vertical);
        return new OrientedBox(Plan with { MinU = minU, MaxU = maxU, MinV = minV, MaxV = maxV }, minZ, maxZ);
    }

    /// <summary>
    /// The box with every side at least <paramref name="minimum"/> long (feet), grown about its
    /// centre. Revit refuses a section box or crop region with a side of (almost) zero, which a
    /// single wall line or a flat floor would otherwise give.
    /// </summary>
    public OrientedBox AtLeast(double minimum)
    {
        var grownU = Math.Max(0, (minimum - Width) / 2);
        var grownV = Math.Max(0, (minimum - Depth) / 2);
        var grownZ = Math.Max(0, (minimum - Height) / 2);
        return new OrientedBox(
            Plan with { MinU = Plan.MinU - grownU, MaxU = Plan.MaxU + grownU, MinV = Plan.MinV - grownV, MaxV = Plan.MaxV + grownV },
            MinZ - grownZ,
            MaxZ + grownZ);
    }
}
