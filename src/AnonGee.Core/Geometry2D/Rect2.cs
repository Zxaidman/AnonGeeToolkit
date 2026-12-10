namespace AnonGee.Core.Geometry2D;

/// <summary>An axis-aligned rectangle, for example a viewport's box on a sheet.</summary>
/// <param name="MinX">Left edge.</param>
/// <param name="MinY">Bottom edge.</param>
/// <param name="MaxX">Right edge.</param>
/// <param name="MaxY">Top edge.</param>
public readonly record struct Rect2(double MinX, double MinY, double MaxX, double MaxY)
{
    /// <summary>Width (never negative).</summary>
    public double Width => Math.Max(0, MaxX - MinX);

    /// <summary>Height (never negative).</summary>
    public double Height => Math.Max(0, MaxY - MinY);

    /// <summary>Area.</summary>
    public double Area => Width * Height;

    /// <summary>The middle point.</summary>
    public Point2 Centre => new((MinX + MaxX) / 2, (MinY + MaxY) / 2);

    /// <summary>The top-left corner.</summary>
    public Point2 TopLeft => new(MinX, MaxY);

    /// <summary>The bottom-left corner.</summary>
    public Point2 BottomLeft => new(MinX, MinY);

    /// <summary>A rectangle of the given size centred on <paramref name="centre"/>.</summary>
    public static Rect2 FromCentre(Point2 centre, double width, double height) =>
        new(centre.X - (width / 2), centre.Y - (height / 2), centre.X + (width / 2), centre.Y + (height / 2));

    /// <summary>The rectangle shrunk by <paramref name="margin"/> on every side; never smaller than its centre point.</summary>
    public Rect2 Inset(double margin)
    {
        var dx = Math.Min(margin, Width / 2);
        var dy = Math.Min(margin, Height / 2);
        return new Rect2(MinX + dx, MinY + dy, MaxX - dx, MaxY - dy);
    }
}
