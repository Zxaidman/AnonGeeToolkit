using AnonGee.Core.Levels;

namespace AnonGee.Core.Tests.Levels;

// Ported from tests/test_autolevel.py (ScannerTests, UnitInferenceTests,
// DetectionPipelineTests, ElevationInputTests).

public sealed class ElevationTextTests
{
    [Fact]
    public void Signed_metre_notation()
    {
        var got = ElevationText.ParseLine("FFL +3.500");
        Assert.NotNull(got);
        Assert.Equal(3.5, got.ElevationMm, 6); // raw magnitude until the unit is settled
        Assert.Equal("FFL", got.Name);
        Assert.True(got.HasSign);
    }

    [Theory]
    [InlineData("TOS -1.200")]
    [InlineData("TOS −1.200")]
    public void Negative_and_unicode_minus(string text)
    {
        var got = ElevationText.ParseLine(text);
        Assert.NotNull(got);
        Assert.Equal(-1.2, got.ElevationMm, 6);
    }

    [Fact]
    public void Plus_minus_zero()
    {
        var got = ElevationText.ParseLine("± 0.00");
        Assert.NotNull(got);
        Assert.Equal(0.0, got.ElevationMm);
    }

    [Fact]
    public void Comma_reads_as_a_decimal_point() =>
        Assert.Equal(3.5, ElevationText.ParseLine("FFL +3,500")!.ElevationMm, 6);

    [Theory]
    [InlineData("EL. 3.50 M", 3500.0)]
    [InlineData("LVL 3500MM", 3500.0)]
    [InlineData("LVL 350 cm", 3500.0)]
    public void Explicit_units(string text, double expected)
    {
        var got = ElevationText.ParseLine(text);
        Assert.NotNull(got);
        Assert.True(got.ExplicitUnit);
        Assert.Equal(expected, got.ElevationMm * ElevationText.UnitFactors[got.Unit!], 3);
    }

    [Fact]
    public void Feet_and_inches()
    {
        var got = ElevationText.ParseLine("TERRACE LVL +14'-6\"");
        Assert.NotNull(got);
        Assert.Equal((14 * 304.8) + (6 * 25.4), got.ElevationMm, 3);
        Assert.Equal("ftin", got.Unit); // already resolved to millimetres
    }

    [Fact]
    public void Feet_inches_with_a_fraction() =>
        Assert.Equal((12 * 304.8) + (6.5 * 25.4), ElevationText.ParseLine("LVL 12'-6 1/2\"")!.ElevationMm, 3);

    [Fact]
    public void Bare_feet() => Assert.Equal(38 * 304.8, ElevationText.ParseLine("LVL +38'")!.ElevationMm, 3);

    [Theory]
    [InlineData("C1 400x400")]
    [InlineData("B2 230X450")]
    [InlineData("M20 BOLT")]
    public void Column_marks_are_not_levels(string text) => Assert.Null(ElevationText.ParseLine(text));

    [Fact]
    public void Bare_number_needs_evidence()
    {
        Assert.Null(ElevationText.ParseLine("2400"));
        Assert.NotNull(ElevationText.ParseLine("2400", requireEvidence: false));
    }

    [Fact]
    public void The_elevation_beats_other_numbers_on_the_line() =>
        Assert.Equal(7.0, ElevationText.ParseLine("ROOM 12 FFL +7.000")!.ElevationMm, 6);

    [Fact]
    public void Mtext_codes_are_stripped() =>
        Assert.Equal(["FFL", "+3.500"], ElevationText.SplitLines("{\\fArial|b0|i0;FFL\\P+3.500}"));

    [Fact]
    public void Confidence_rewards_evidence()
    {
        var strong = ElevationText.ParseLine("SECOND FLOOR FFL +7.000")!;
        var weak = ElevationText.ParseLine("7.00")!;
        Assert.True(strong.Confidence > 70);
        Assert.True(weak.Confidence < strong.Confidence);
    }

    [Theory]
    [InlineData("3500", 3500.0)]
    [InlineData("3.5 m", 3500.0)]
    [InlineData("+3500", 3500.0)]
    [InlineData("-1200", -1200.0)]
    [InlineData("11'-6\"", (11 * 304.8) + (6 * 25.4))]
    public void Elevation_input_accepts_the_shapes_a_user_types(string text, double expected) =>
        Assert.Equal(expected, ElevationText.ParseElevationInput(text)!.Value, 3);

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("abc")]
    [InlineData(null)]
    public void Elevation_input_rejects_nonsense(string? text) => Assert.Null(ElevationText.ParseElevationInput(text));

    [Fact]
    public void Metres_are_written_the_way_drawings_write_them()
    {
        Assert.Equal("+3.500", ElevationText.FormatMetres(3500));
        Assert.Equal("-1.200", ElevationText.FormatMetres(-1200));
        Assert.Equal("±0.000", ElevationText.FormatMetres(0));
        Assert.Equal("3500", ElevationText.FormatMm(3500.2));
    }
}

public sealed class ElevationDetectorTests
{
    private static TextEntry Entry(string text, double? y = null) => new(text, "test", Y: y);

    private static List<long> Rounded(DetectionResult result) =>
        result.Candidates.Select(c => (long)Math.Round(c.ElevationMm)).ToList();

    [Fact]
    public void Metre_notation_is_read_as_metres()
    {
        var result = ElevationDetector.Detect([Entry("FFL +0.000"), Entry("FFL +3.500"), Entry("FFL +7.000"), Entry("FFL +10.500")]);
        Assert.Equal("m", result.Unit);
        Assert.Equal([0, 3500, 7000, 10500], Rounded(result));
    }

    [Fact]
    public void Millimetre_notation_is_read_as_millimetres()
    {
        var result = ElevationDetector.Detect([Entry("LVL +0"), Entry("LVL +3500"), Entry("LVL +7000"), Entry("LVL +10500")]);
        Assert.Equal("mm", result.Unit);
        Assert.Equal([0, 3500, 7000, 10500], Rounded(result));
    }

    [Fact]
    public void An_explicit_unit_settles_the_whole_set() =>
        Assert.Equal("m", ElevationDetector.Detect([Entry("LVL 0.000 M"), Entry("LVL 3.500"), Entry("LVL 7.000")]).Unit);

    [Fact]
    public void A_hand_set_unit_is_honoured()
    {
        var result = ElevationDetector.Detect([Entry("LVL +0"), Entry("LVL +3.5"), Entry("LVL +7")], new DetectionOptions(UnitHint: "m"));
        Assert.Equal("m", result.Unit);
        Assert.Equal(7000.0, result.Candidates[^1].ElevationMm, 6);
    }

    [Fact]
    public void An_imperial_drawing_reads_its_bare_numbers_as_feet()
    {
        // 12'-6" resolves to mm on its own; the bare 11.5 beside it is feet.
        var result = ElevationDetector.Detect([Entry("LVL +14'-6\""), Entry("LVL +11.5")]);
        Assert.Equal("ft", result.Unit);
        var values = result.Candidates.Select(c => Math.Round(c.ElevationMm, 1)).OrderBy(v => v).ToList();
        Assert.Equal([Math.Round(11.5 * 304.8, 1), Math.Round((14 * 304.8) + (6 * 25.4), 1)], values);
    }

    [Fact]
    public void Datum_offset_rebases_a_site_level()
    {
        var result = ElevationDetector.Detect([Entry("RL 100.000"), Entry("RL 103.500")], new DetectionOptions(DatumOffsetMm: 100000.0));
        Assert.Equal([0, 3500], Rounded(result));
    }

    [Fact]
    public void Repeated_annotations_merge_into_one_level()
    {
        var result = ElevationDetector.Detect([Entry("FFL +3.500"), Entry("FFL +3.500"), Entry("FFL +3.502")]);
        Assert.Single(result.Candidates);
        Assert.Equal(3, result.Candidates[0].Merged);
    }

    [Fact]
    public void A_named_duplicate_wins_the_name()
    {
        var result = ElevationDetector.Detect([Entry("+3.500"), Entry("SECOND FLOOR FFL +3.500")]);
        Assert.Single(result.Candidates);
        Assert.Contains("SECOND FLOOR", result.Candidates[0].Name, StringComparison.Ordinal);
    }

    [Fact]
    public void Candidates_come_back_lowest_first()
    {
        var values = ElevationDetector.Detect([Entry("FFL +7.000"), Entry("FFL +0.000"), Entry("FFL +3.500")])
            .Candidates.Select(c => c.ElevationMm).ToList();
        Assert.Equal(values.OrderBy(v => v), values);
    }

    [Fact]
    public void A_text_that_contradicts_its_position_is_flagged()
    {
        // y climbs with the written value except for the third one, which is drawn at roof
        // height but labelled as the ground floor.
        var result = ElevationDetector.Detect([
            Entry("FFL +0.000", 0.0), Entry("FFL +3.500", 35.0), Entry("FFL +0.100", 70.0), Entry("FFL +10.500", 105.0)]);
        var flagged = result.Candidates.Where(c => c.Reasons.Any(r => r.Contains("position suggests", StringComparison.Ordinal))).ToList();
        Assert.Single(flagged);
        Assert.Equal(100.0, flagged[0].ElevationMm, 1);
    }

    [Fact]
    public void Consistent_positions_flag_nothing()
    {
        var result = ElevationDetector.Detect([
            Entry("FFL +0.000", 0.0), Entry("FFL +3.500", 35.0), Entry("FFL +7.000", 70.0), Entry("FFL +10.500", 105.0)]);
        Assert.All(result.Candidates, c => Assert.DoesNotContain(c.Reasons, r => r.Contains("position suggests", StringComparison.Ordinal)));
    }

    [Fact]
    public void A_real_section_sheet()
    {
        var result = ElevationDetector.Detect([
            Entry("TERRACE LVL. +14.000"), Entry("2ND FLOOR FFL +10.500"), Entry("1ST FLOOR FFL +7.000"),
            Entry("GF FFL +3.500"), Entry("PLINTH LVL ±0.00"), Entry("C1 300x600"), Entry("SECTION A-A"), Entry("SCALE 1:100")]);
        Assert.Equal([0, 3500, 7000, 10500, 14000], Rounded(result));
    }

    [Fact]
    public void Nothing_detected_says_so()
    {
        var result = ElevationDetector.Detect([Entry("SECTION A-A")]);
        Assert.Empty(result.Candidates);
        Assert.Equal(1, result.Rejected);
        Assert.Equal("no elevation text found", result.UnitReason);
    }
}
