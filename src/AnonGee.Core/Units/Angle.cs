namespace AnonGee.Core.Units;

/// <summary>Angle conversions. Revit works in radians.</summary>
public static class Angle
{
    /// <summary>Degrees to radians.</summary>
    public static double DegreesToRadians(double degrees) => degrees * Math.PI / 180.0;

    /// <summary>Radians to degrees.</summary>
    public static double RadiansToDegrees(double radians) => radians * 180.0 / Math.PI;

    /// <summary>Normalises an angle in degrees to [0, 360).</summary>
    public static double NormalizeDegrees(double degrees)
    {
        var result = degrees % 360.0;
        return result < 0 ? result + 360.0 : result;
    }
}
