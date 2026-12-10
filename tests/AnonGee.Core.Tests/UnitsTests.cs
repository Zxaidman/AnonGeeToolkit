using AnonGee.Core.Units;

namespace AnonGee.Core.Tests;

public sealed class UnitsTests
{
    [Theory]
    [InlineData("1200", 1200.0)]
    [InlineData("1200 mm", 1200.0)]
    [InlineData("1,200.5", 1200.5)]
    [InlineData("12cm", 120.0)]
    [InlineData("1.5 m", 1500.0)]
    [InlineData("1 ft", 304.8)]
    public void Parses_lengths_to_millimetres(string text, double expected) =>
        Assert.Equal(expected, Length.ParseMillimetres(text)!.Value, 6);

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("abc")]
    [InlineData("12 km")]
    public void Rejects_non_lengths(string? text) => Assert.Null(Length.ParseMillimetres(text));

    [Fact]
    public void Feet_and_millimetres_round_trip() =>
        Assert.Equal(1234.5, Length.FeetToMm(Length.MmToFeet(1234.5)), 9);

    [Theory]
    [InlineData(1234.4, 5, 1235)]
    [InlineData(1232.4, 5, 1230)]
    [InlineData(12.5, 5, 15)]
    [InlineData(7, 0, 7)]
    public void Rounds_to_step(double value, double step, double expected) =>
        Assert.Equal(expected, Length.RoundTo(value, step), 9);

    [Theory]
    [InlineData(-90, 270)]
    [InlineData(720, 0)]
    [InlineData(45, 45)]
    public void Normalises_degrees(double degrees, double expected) =>
        Assert.Equal(expected, Angle.NormalizeDegrees(degrees), 9);
}
