namespace AnonGee.Core.Geometry2D;

/// <summary>A point (or vector) in plan, in Revit's internal unit (feet) unless a caller says otherwise.</summary>
/// <param name="X">X coordinate.</param>
/// <param name="Y">Y coordinate.</param>
public readonly record struct Point2(double X, double Y)
{
    /// <summary>The origin.</summary>
    public static Point2 Zero { get; } = new(0, 0);

    /// <summary>Length of the vector from the origin.</summary>
    public double Length => Math.Sqrt((X * X) + (Y * Y));

    /// <summary>Vector difference.</summary>
    public static Point2 operator -(Point2 left, Point2 right) => new(left.X - right.X, left.Y - right.Y);

    /// <summary>Vector sum.</summary>
    public static Point2 operator +(Point2 left, Point2 right) => new(left.X + right.X, left.Y + right.Y);

    /// <summary>Scales the vector.</summary>
    public static Point2 operator *(Point2 vector, double factor) => new(vector.X * factor, vector.Y * factor);

    /// <summary>Vector difference (named alternative for <c>operator -</c>).</summary>
    public static Point2 Subtract(Point2 left, Point2 right) => left - right;

    /// <summary>Vector sum (named alternative for <c>operator +</c>).</summary>
    public static Point2 Add(Point2 left, Point2 right) => left + right;

    /// <summary>Scales the vector (named alternative for <c>operator *</c>).</summary>
    public static Point2 Multiply(Point2 vector, double factor) => vector * factor;

    /// <summary>Z of the 3D cross product: positive when <paramref name="other"/> turns left of this vector.</summary>
    public double Cross(Point2 other) => (X * other.Y) - (Y * other.X);

    /// <summary>Dot product.</summary>
    public double Dot(Point2 other) => (X * other.X) + (Y * other.Y);

    /// <summary>Distance to <paramref name="other"/>.</summary>
    public double DistanceTo(Point2 other) => (this - other).Length;

    /// <summary>The point at parameter <paramref name="t"/> on the segment from this point to <paramref name="other"/>.</summary>
    public Point2 Lerp(Point2 other, double t) => new(X + ((other.X - X) * t), Y + ((other.Y - Y) * t));
}

/// <summary>A straight piece of a plan outline, remembering which original curve it came from.</summary>
/// <param name="A">Start point.</param>
/// <param name="B">End point.</param>
/// <param name="Source">Index into a <see cref="CurveSourceTable"/>; <see cref="CurveSourceTable.Line"/> for straight edges.</param>
public readonly record struct Segment2(Point2 A, Point2 B, int Source)
{
    /// <summary>Segment length.</summary>
    public double Length => A.DistanceTo(B);
}
