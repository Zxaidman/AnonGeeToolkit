namespace AnonGee.Core.Geometry3D;

/// <summary>An axis-aligned rectangle in a view's own 2D coordinates (U right, V up), in feet.</summary>
/// <param name="MinU">Left edge.</param>
/// <param name="MinV">Bottom edge.</param>
/// <param name="MaxU">Right edge.</param>
/// <param name="MaxV">Top edge.</param>
public readonly record struct ViewRectangle(double MinU, double MinV, double MaxU, double MaxV)
{
    /// <summary>Size along U.</summary>
    public double Width => MaxU - MinU;

    /// <summary>Size along V.</summary>
    public double Height => MaxV - MinV;

    /// <summary>Centre, as (U, V).</summary>
    public (double U, double V) Center => ((MinU + MaxU) / 2, (MinV + MaxV) / 2);

    /// <summary>The rectangle moved by (<paramref name="du"/>, <paramref name="dv"/>).</summary>
    public ViewRectangle Offset(double du, double dv) => new(MinU + du, MinV + dv, MaxU + du, MaxV + dv);

    /// <summary>The rectangle grown by <paramref name="margin"/> on every side (shrunk when negative, never past its centre).</summary>
    public ViewRectangle Expand(double margin)
    {
        var halfU = Math.Max(0, (Width / 2) + margin);
        var halfV = Math.Max(0, (Height / 2) + margin);
        var (cu, cv) = Center;
        return new ViewRectangle(cu - halfU, cv - halfV, cu + halfU, cv + halfV);
    }
}

/// <summary>
/// A view's drawing plane: <see cref="Origin"/>, and the unit <see cref="Right"/> and
/// <see cref="Up"/> directions of the screen (Revit's View.Origin, RightDirection, UpDirection).
/// </summary>
/// <remarks>
/// Converts between model points and the view's 2D (U, V) coordinates. Depth is measured along
/// <see cref="Toward"/> (Right × Up), which points at the viewer like Revit's ViewDirection.
/// </remarks>
/// <param name="Origin">A point on the plane.</param>
/// <param name="Right">Screen right, unit length.</param>
/// <param name="Up">Screen up, unit length, perpendicular to <paramref name="Right"/>.</param>
public readonly record struct ViewPlane(Point3 Origin, Point3 Right, Point3 Up)
{
    /// <summary>The plane of a plan view: right is model X, up is model Y, at height <paramref name="elevation"/>.</summary>
    public static ViewPlane Plan(double elevation = 0) => new(new Point3(0, 0, elevation), new Point3(1, 0, 0), new Point3(0, 1, 0));

    /// <summary>Unit vector toward the viewer (Right × Up).</summary>
    public Point3 Toward => Right.Cross(Up);

    /// <summary>The (U, V) coordinates of <paramref name="point"/> projected onto the plane.</summary>
    public (double U, double V) ToPlane(Point3 point)
    {
        var d = point - Origin;
        return (d.Dot(Right), d.Dot(Up));
    }

    /// <summary>How far <paramref name="point"/> lies toward the viewer from the plane (the depth <see cref="ToModel"/> takes).</summary>
    public double Depth(Point3 point) => (point - Origin).Dot(Toward);

    /// <summary>The model point at (<paramref name="u"/>, <paramref name="v"/>), <paramref name="depth"/> toward the viewer from the plane.</summary>
    public Point3 ToModel(double u, double v, double depth = 0) =>
        Origin + (Right * u) + (Up * v) + (Toward * depth);

    /// <summary>The smallest view rectangle holding every point, projected onto the plane.</summary>
    /// <exception cref="ArgumentException">No points.</exception>
    public ViewRectangle Project(IEnumerable<Point3> points)
    {
        ArgumentNullException.ThrowIfNull(points);
        double minU = double.MaxValue, minV = double.MaxValue, maxU = double.MinValue, maxV = double.MinValue;
        var any = false;
        foreach (var p in points)
        {
            var (u, v) = ToPlane(p);
            minU = Math.Min(minU, u);
            maxU = Math.Max(maxU, u);
            minV = Math.Min(minV, v);
            maxV = Math.Max(maxV, v);
            any = true;
        }

        return any ? new ViewRectangle(minU, minV, maxU, maxV) : throw new ArgumentException("At least one point is needed.", nameof(points));
    }
}
