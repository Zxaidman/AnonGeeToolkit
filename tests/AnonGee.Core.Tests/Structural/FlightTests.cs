using AnonGee.Core.Structural;

namespace AnonGee.Core.Tests.Structural;

/// <summary>Ported from FlightArithmeticTests in tests/test_stairs.py.</summary>
public sealed class FlightTests
{
    /// <summary>The sample's stair: 1200 wide, 150 waist, 280 tread, 165 nominal riser.</summary>
    private static readonly StairTypeSizes Sizes = new(1200, 150, 280, 165);

    private static Flight Solve(double rise) => Flight.Solve(rise, Sizes).Flight!;

    [Fact]
    public void A_storey_divides_into_whole_risers()
    {
        var flight = Solve(3300);
        Assert.Equal(20, flight.Risers);
        Assert.Equal(165.0, flight.RiserMm, 6);
    }

    [Theory]
    [InlineData(3300.0)]
    [InlineData(3320.0)]
    [InlineData(2850.0)]
    [InlineData(4200.0)]
    [InlineData(3175.0)]
    public void The_flight_lands_exactly_on_the_floor(double rise)
    {
        var flight = Solve(rise);
        Assert.Equal(rise, flight.Risers * flight.RiserMm, 6);
    }

    [Fact]
    public void An_awkward_storey_changes_the_riser_not_the_count()
    {
        var (flight, issues) = Flight.Solve(3320, Sizes, mark: "S1");
        Assert.Equal(20, flight!.Risers);
        Assert.Equal(166.0, flight.RiserMm, 6);
        Assert.Contains(issues, i => i.Message.Contains("has to land exactly on the floor", StringComparison.Ordinal));
    }

    [Fact]
    public void A_riser_that_matches_the_nominal_says_nothing() =>
        Assert.DoesNotContain(Flight.Solve(3300, Sizes, mark: "S1").Issues, i => i.Message.Contains("land exactly", StringComparison.Ordinal));

    [Fact]
    public void There_is_one_fewer_tread_than_riser()
    {
        var flight = Solve(3300);
        Assert.Equal(flight.Risers - 1, flight.Treads);
        Assert.Equal(19 * 280.0, flight.RunMm, 6);
        Assert.Equal(3300.0 - flight.RiserMm, flight.WaistTopRiseMm, 6);
    }

    [Fact]
    public void The_corners_climb_one_riser_per_tread()
    {
        var flight = Solve(3300);
        var corners = flight.CornersMm();
        Assert.Equal(flight.Risers, corners.Count);
        Assert.Equal((0.0, 0.0), corners[0]);
        for (var i = 1; i < corners.Count; i++)
        {
            Assert.Equal(flight.TreadMm, corners[i].Along - corners[i - 1].Along, 6);
            Assert.Equal(flight.RiserMm, corners[i].Up - corners[i - 1].Up, 6);
        }
    }

    [Fact]
    public void Volumes_are_a_triangle_per_step_plus_the_waist_along_the_slope()
    {
        var flight = Solve(3300);
        var box = flight.TreadMm * flight.RiserMm * flight.WidthMm * flight.Treads / 1.0e9;
        Assert.Equal(box / 2, flight.StepVolumeM3, 9);
        Assert.True(flight.WaistVolumeM3 > flight.RunMm * flight.WaistMm * flight.WidthMm / 1.0e9);
        Assert.Equal(flight.SlopeLengthMm * flight.WaistMm * flight.WidthMm / 1.0e9, flight.WaistVolumeM3, 9);
        Assert.Equal(flight.WaistVolumeM3 + flight.StepVolumeM3, flight.VolumeM3, 9);
        Assert.InRange(flight.PitchDegrees, 25.0, 40.0);
    }

    public static TheoryData<StairTypeSizes> MissingSizes => new()
    {
        Sizes with { WidthMm = null },
        Sizes with { WaistMm = null },
        Sizes with { TreadMm = null },
        Sizes with { RiserMm = null },
    };

    [Theory]
    [MemberData(nameof(MissingSizes))]
    public void A_missing_size_is_named(StairTypeSizes sizes)
    {
        var (flight, issues) = Flight.Solve(3300, sizes, mark: "S1");
        Assert.Null(flight);
        Assert.NotEmpty(issues);
    }

    [Theory]
    [InlineData(0.0, "same height")]
    [InlineData(-3300.0, "")]
    [InlineData(30000.0, "landing")]
    public void An_impossible_rise_is_refused(double rise, string fragment)
    {
        var (flight, issues) = Flight.Solve(rise, Sizes, mark: "S1");
        Assert.Null(flight);
        Assert.Contains(fragment, issues[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Overshooting_the_bay_is_reported_and_still_built()
    {
        var (flight, issues) = Flight.Solve(3300, Sizes, mark: "S1", availableMm: 4000);
        Assert.NotNull(flight);
        Assert.Contains(issues, i => i.Message.Contains("overshoots", StringComparison.Ordinal));
        Assert.DoesNotContain(Flight.Solve(3300, Sizes, mark: "S1", availableMm: 6000).Issues, i => i.Message.Contains("overshoot", StringComparison.Ordinal));
    }
}
