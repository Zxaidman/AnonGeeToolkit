using AnonGee.Core.Geometry2D;

namespace AnonGee.Core.ColumnWall;

/// <summary>
/// A rectangular section in plan: its centre, its two side lengths and the direction of the first
/// side. A column's footprint and a straight wall's footprint are both this.
/// </summary>
/// <param name="Centre">Centre of the rectangle, ft.</param>
/// <param name="Width">Side length along <see cref="Angle"/>, ft.</param>
/// <param name="Depth">Side length across <see cref="Angle"/>, ft.</param>
/// <param name="Angle">Direction of the <see cref="Width"/> side from the model X axis, radians.</param>
public readonly record struct PlanSection(Point2 Centre, double Width, double Depth, double Angle)
{
    /// <summary>Unit vector along <see cref="Width"/>.</summary>
    public Point2 AxisU => new(Math.Cos(Angle), Math.Sin(Angle));

    /// <summary>Unit vector along <see cref="Depth"/>.</summary>
    public Point2 AxisV => new(-Math.Sin(Angle), Math.Cos(Angle));

    /// <summary>The longer side, ft.</summary>
    public double LongSide => Math.Max(Width, Depth);

    /// <summary>The shorter side, ft.</summary>
    public double ShortSide => Math.Min(Width, Depth);

    /// <summary>Plan area, ft².</summary>
    public double Area => Width * Depth;

    /// <summary>Long side over short side; infinity for a zero-thickness section.</summary>
    public double Ratio => ShortSide > 0 ? LongSide / ShortSide : double.PositiveInfinity;
}

/// <summary>A straight wall in plan: its centre line and thickness.</summary>
/// <param name="Start">Start of the centre line, ft.</param>
/// <param name="End">End of the centre line, ft.</param>
/// <param name="Thickness">Wall thickness, ft.</param>
public readonly record struct WallLine(Point2 Start, Point2 End, double Thickness)
{
    /// <summary>Length of the centre line, ft.</summary>
    public double Length => (End - Start).Length;
}

/// <summary>
/// The plan geometry of a column ↔ wall swap. Pure maths, so every rule here is unit tested
/// without Revit.
/// </summary>
public static class ColumnWallGeometry
{
    /// <summary>
    /// The wall that occupies exactly <paramref name="section"/>: its centre line runs along the
    /// long side through the centre, and its thickness is the short side.
    /// </summary>
    /// <remarks>A square section has no long side; the wall then runs along <see cref="PlanSection.Angle"/>.</remarks>
    public static WallLine WallFrom(PlanSection section)
    {
        var alongU = section.Width >= section.Depth;
        var axis = alongU ? section.AxisU : section.AxisV;
        var half = (alongU ? section.Width : section.Depth) / 2;
        return new WallLine(section.Centre - (axis * half), section.Centre + (axis * half), alongU ? section.Depth : section.Width);
    }

    /// <summary>The section a straight wall occupies: width along the wall, depth across it.</summary>
    /// <exception cref="ArgumentException">The wall has no length.</exception>
    public static PlanSection SectionFrom(WallLine wall)
    {
        var direction = wall.End - wall.Start;
        if (direction.Length < 1e-9)
        {
            throw new ArgumentException("The wall has no length.", nameof(wall));
        }

        var centre = (wall.Start + wall.End) * 0.5;
        return new PlanSection(centre, direction.Length, wall.Thickness, Math.Atan2(direction.Y, direction.X));
    }

    /// <summary>The section described by a fitted plan rectangle.</summary>
    public static PlanSection SectionFrom(RotatedRectangle rectangle)
    {
        var u = (rectangle.MinU + rectangle.MaxU) / 2;
        var v = (rectangle.MinV + rectangle.MaxV) / 2;
        var centre = (rectangle.AxisU * u) + (rectangle.AxisV * v);
        return new PlanSection(centre, rectangle.Width, rectangle.Depth, rectangle.Angle);
    }

    /// <summary>
    /// True when a solid of <paramref name="volume"/> fills its plan rectangle of
    /// <paramref name="sectionArea"/> over <paramref name="height"/> to within
    /// <paramref name="tolerance"/> (relative). L, T, round and tapered sections do not.
    /// </summary>
    public static bool IsRectangularPrism(double volume, double sectionArea, double height, double tolerance)
    {
        var box = sectionArea * height;
        return box > 1e-12 && Math.Abs(volume - box) <= tolerance * box;
    }

    /// <summary>
    /// How far apart two sections are: the distance between centres and the larger of the two
    /// side-length differences, comparing long side with long side.
    /// </summary>
    public static (double CentreGap, double SizeGap) Compare(PlanSection expected, PlanSection actual) =>
        ((actual.Centre - expected.Centre).Length,
         Math.Max(Math.Abs(actual.LongSide - expected.LongSide), Math.Abs(actual.ShortSide - expected.ShortSide)));

    /// <summary>
    /// True when <paramref name="actual"/>'s long side runs across <paramref name="expected"/>'s
    /// long side, so the element needs a quarter turn. Squares never do.
    /// </summary>
    public static bool IsQuarterTurned(PlanSection expected, PlanSection actual, double tolerance)
    {
        if (Math.Abs(expected.LongSide - expected.ShortSide) <= tolerance)
        {
            return false;
        }

        var expectedLong = expected.Width >= expected.Depth ? expected.AxisU : expected.AxisV;
        var actualLong = actual.Width >= actual.Depth ? actual.AxisU : actual.AxisV;
        return Math.Abs(expectedLong.Dot(actualLong)) < Math.Sqrt(0.5);
    }
}
