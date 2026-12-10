using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.Annotation;

/// <summary>
/// An axis-aligned rectangle in a view's own plane: U runs along the view's right direction,
/// V along its up direction. Used for where an element or a tag sits on the sheet.
/// </summary>
/// <remarks>
/// Annotation-only on purpose: the general 2D/3D box types are owned by the Geometry layer
/// (Core/Geometry3D). When those land, this type is replaced by them.
/// </remarks>
/// <param name="MinU">Left edge.</param>
/// <param name="MinV">Bottom edge.</param>
/// <param name="MaxU">Right edge.</param>
/// <param name="MaxV">Top edge.</param>
public readonly record struct ViewRect(double MinU, double MinV, double MaxU, double MaxV)
{
    /// <summary>Width along U.</summary>
    public double Width => MaxU - MinU;

    /// <summary>Height along V.</summary>
    public double Height => MaxV - MinV;

    /// <summary>The centre point.</summary>
    public Point2 Center => new((MinU + MaxU) * 0.5, (MinV + MaxV) * 0.5);

    /// <summary>The smallest rectangle holding every point.</summary>
    /// <exception cref="ArgumentException">No points were given.</exception>
    public static ViewRect Around(IEnumerable<Point2> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        double minU = double.PositiveInfinity, minV = double.PositiveInfinity;
        double maxU = double.NegativeInfinity, maxV = double.NegativeInfinity;
        var any = false;
        foreach (var p in points)
        {
            any = true;
            minU = Math.Min(minU, p.X);
            minV = Math.Min(minV, p.Y);
            maxU = Math.Max(maxU, p.X);
            maxV = Math.Max(maxV, p.Y);
        }

        return any ? new ViewRect(minU, minV, maxU, maxV) : throw new ArgumentException("At least one point is needed.", nameof(points));
    }

    /// <summary>A rectangle of zero size at <paramref name="point"/>.</summary>
    public static ViewRect At(Point2 point) => new(point.X, point.Y, point.X, point.Y);

    /// <summary>This rectangle moved by <paramref name="delta"/>.</summary>
    public ViewRect Offset(Point2 delta) => new(MinU + delta.X, MinV + delta.Y, MaxU + delta.X, MaxV + delta.Y);
}
