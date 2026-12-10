namespace AnonGee.Core.Geometry3D;

/// <summary>A point (or vector) in model space, in Revit's internal unit (feet).</summary>
/// <param name="X">X coordinate.</param>
/// <param name="Y">Y coordinate.</param>
/// <param name="Z">Z coordinate.</param>
public readonly record struct Point3(double X, double Y, double Z)
{
    /// <summary>The origin.</summary>
    public static Point3 Zero { get; } = new(0, 0, 0);

    /// <summary>Unit vector along model Z (up).</summary>
    public static Point3 UnitZ { get; } = new(0, 0, 1);

    /// <summary>Vector length.</summary>
    public double Length => Math.Sqrt(Dot(this));

    /// <summary>Vector difference.</summary>
    public static Point3 operator -(Point3 left, Point3 right) => new(left.X - right.X, left.Y - right.Y, left.Z - right.Z);

    /// <summary>Vector sum.</summary>
    public static Point3 operator +(Point3 left, Point3 right) => new(left.X + right.X, left.Y + right.Y, left.Z + right.Z);

    /// <summary>Scales the vector.</summary>
    public static Point3 operator *(Point3 vector, double factor) => new(vector.X * factor, vector.Y * factor, vector.Z * factor);

    /// <summary>Reverses the vector.</summary>
    public static Point3 operator -(Point3 vector) => new(-vector.X, -vector.Y, -vector.Z);

    /// <summary>Vector difference (named alternative for <c>operator -</c>).</summary>
    public static Point3 Subtract(Point3 left, Point3 right) => left - right;

    /// <summary>Vector sum (named alternative for <c>operator +</c>).</summary>
    public static Point3 Add(Point3 left, Point3 right) => left + right;

    /// <summary>Scales the vector (named alternative for <c>operator *</c>).</summary>
    public static Point3 Multiply(Point3 vector, double factor) => vector * factor;

    /// <summary>Reverses the vector (named alternative for unary <c>operator -</c>).</summary>
    public static Point3 Negate(Point3 vector) => -vector;

    /// <summary>Dot product.</summary>
    public double Dot(Point3 other) => (X * other.X) + (Y * other.Y) + (Z * other.Z);

    /// <summary>Cross product (right-handed).</summary>
    public Point3 Cross(Point3 other) => new(
        (Y * other.Z) - (Z * other.Y),
        (Z * other.X) - (X * other.Z),
        (X * other.Y) - (Y * other.X));

    /// <summary>This vector scaled to length 1.</summary>
    /// <exception cref="InvalidOperationException">The vector has no length.</exception>
    public Point3 Normalised()
    {
        var length = Length;
        return length < 1e-12
            ? throw new InvalidOperationException("A zero vector has no direction.")
            : this * (1 / length);
    }
}
