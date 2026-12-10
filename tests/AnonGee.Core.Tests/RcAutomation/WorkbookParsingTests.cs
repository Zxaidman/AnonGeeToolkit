using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using static AnonGee.Core.Tests.RcAutomation.RcTestData;

namespace AnonGee.Core.Tests.RcAutomation;

/// <summary>Ported from tests/test_rc_automation.py: coercion, shape codes, headers, sheets, units, layout rules.</summary>
public sealed class WorkbookParsingTests
{
    [Fact]
    public void Numbers_pass_through()
    {
        Assert.Equal((1200.0, (string?)null), ScheduleReader.CoerceNumber("1200"));
        Assert.Equal((1200.5, (string?)null), ScheduleReader.CoerceNumber("1200.5"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void Blank_is_not_an_error(string? blank) => Assert.Equal(((double?)null, (string?)null), ScheduleReader.CoerceNumber(blank));

    [Theory]
    [InlineData("1,200", 1200.0)]
    [InlineData("1200 mm", 1200.0)]
    [InlineData(" 900 ", 900.0)]
    public void Thousands_separator_and_unit_suffix(string text, double expected) => Assert.Equal(expected, ScheduleReader.CoerceNumber(text).Value);

    [Fact]
    public void Text_is_reported_not_guessed()
    {
        var (value, error) = ScheduleReader.CoerceNumber("N/A");
        Assert.Null(value);
        Assert.Contains("N/A", error, StringComparison.Ordinal);
    }

    [Fact]
    public void Booleans_are_not_numbers() => Assert.Null(ScheduleReader.CoerceNumber("TRUE").Value);

    [Fact]
    public void Whole_bar_counts_only()
    {
        Assert.Equal((12, (string?)null), ScheduleReader.CoerceCount("12"));
        Assert.Equal((12, (string?)null), ScheduleReader.CoerceCount("12.0"));
        var (value, error) = ScheduleReader.CoerceCount("12.5");
        Assert.Null(value);
        Assert.Contains("whole number", error, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("Cover Top")]
    [InlineData("cover_top")]
    [InlineData("COVERTOP")]
    [InlineData("Cover-Top")]
    public void Fold_ignores_case_spaces_and_underscores(string spelling) => Assert.Equal("covertop", ScheduleText.Fold(spelling));

    [Theory]
    [InlineData("0", "00")]
    [InlineData("0.0", "00")]
    [InlineData("00", "00")]
    [InlineData("51", "51")]
    [InlineData("51.0", "51")]
    public void Excel_numeric_shape_codes(string raw, string expected) => Assert.Equal(expected, RcStandards.NormaliseShapeCode(raw));

    [Theory]
    [InlineData("13.5")]
    [InlineData("abc")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("100")]
    [InlineData("TRUE")]
    public void Non_codes_are_rejected(string? raw) => Assert.Null(RcStandards.NormaliseShapeCode(raw));

    [Fact]
    public void Standard_diameters()
    {
        Assert.True(RcStandards.IsStandardDiameter(16));
        Assert.True(RcStandards.IsStandardDiameter(16.0));
        Assert.False(RcStandards.IsStandardDiameter(13));
        Assert.False(RcStandards.IsStandardDiameter(null));
    }

    [Fact]
    public void Header_is_found_below_a_title_block()
    {
        var (data, issues) = ScheduleReader.ParseGrids(FixtureGrids());
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.True(data.FootingTypeByMark.ContainsKey("F1"));
        Assert.Equal(6, data.FootingType("F1")!.SourceRow);
    }

    [Fact]
    public void Metadata_above_the_header_is_read()
    {
        var (data, _) = ScheduleReader.ParseGrids(FixtureGrids());
        Assert.Equal("Riverside Tower", data.Metadata.GetValueOrDefault("project"));
        Assert.Equal("mm", data.Units);
    }

    [Fact]
    public void Missing_header_is_one_error_naming_the_columns()
    {
        var (_, issues) = ScheduleReader.ParseGrids(MinimalGrids(("FOOTING_TYPES", """
            some,unrelated,spreadsheet
            1,2,3
            """)));
        var found = Errors(issues).Where(i => i.Sheet == "FOOTING_TYPES" && i.Message.Contains("header", StringComparison.Ordinal)).ToList();
        Assert.True(found.Count == 1, Messages(issues));
        Assert.Contains("TypeMark", found[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Missing_sheet_is_reported()
    {
        var grids = MinimalGrids();
        grids.Remove("COLUMN_REBAR");
        var (_, issues) = ScheduleReader.ParseGrids(grids);
        Assert.True(Errors(issues).Any(i => i.Message.Contains("COLUMN_REBAR", StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void Sheet_names_tolerate_spacing_and_case()
    {
        var grids = MinimalGrids();
        grids["footing types"] = grids["FOOTING_TYPES"];
        grids.Remove("FOOTING_TYPES");
        var (data, issues) = ScheduleReader.ParseGrids(grids);
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.True(data.FootingTypeByMark.ContainsKey("F1"));
    }

    [Fact]
    public void Missing_column_is_reported_once_not_per_row()
    {
        var (_, issues) = ScheduleReader.ParseGrids(MinimalGrids(("FOOTING_REBAR", """
            TypeMark,Layer,Direction,Count,Spacing,ShapeCode
            F1,B1,X,15,200,21
            F1,B2,Y,15,200,21
            F1,T1,X,,250,00
            """)));
        Assert.True(Errors(issues).Count(i => i.Message.Contains("Diameter", StringComparison.Ordinal)) == 1, Messages(issues));
    }

    [Fact]
    public void Original_spec_column_names_still_load()
    {
        var (data, issues) = ScheduleReader.ParseGrids(MinimalGrids(("FOOTING_REBAR", """
            FootingMark,Layer,Direction,Dia,Nos,Spacing,Shape
            F1,B1,X,16,15,200,21
            """)));
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.Equal("F1", data.FootingRebar[0].TypeMark);
        Assert.Equal(16.0, data.FootingRebar[0].DiameterMm);
        Assert.Equal(15, data.FootingRebar[0].Count);
    }

    [Fact]
    public void Blank_rows_are_skipped_and_keyless_rows_warn()
    {
        var (data, issues) = ScheduleReader.ParseGrids(MinimalGrids(("FOOTING_REBAR", """
            TypeMark,Layer,Direction,Diameter,Count,Spacing,ShapeCode
            F1,B1,X,16,15,200,21
            ,,,,,,
            ,B2,Y,16,15,200,21
            """)));
        Assert.Single(data.FootingRebar);
        Assert.True(Warnings(issues).Any(i => i.Message.Contains("no TypeMark", StringComparison.Ordinal)), Messages(issues));
    }

    [Theory]
    [InlineData(RcMode.CreateAll)]
    [InlineData(RcMode.RebarOnly)]
    [InlineData(RcMode.Reconcile)]
    public void Placement_is_read_in_every_mode(RcMode mode) =>
        Assert.Single(ScheduleReader.ParseGrids(MinimalGrids(), mode: mode).Data.FootingPlacements);

    [Theory]
    [InlineData(RcMode.RebarOnly)]
    [InlineData(RcMode.Reconcile)]
    public void Rebar_modes_do_not_demand_placement(RcMode mode)
    {
        var grids = MinimalGrids();
        grids.Remove("FOOTING_PLACEMENT");
        grids.Remove("COLUMN_PLACEMENT");
        var (_, issues) = ScheduleReader.ParseGrids(grids, mode: mode);
        Assert.True(Errors(issues).Count == 0, Messages(issues));
    }

    [Fact]
    public void Creating_structure_demands_placement()
    {
        var grids = MinimalGrids();
        grids.Remove("FOOTING_PLACEMENT");
        var (_, issues) = ScheduleReader.ParseGrids(grids, mode: RcMode.CreateAll);
        Assert.True(Errors(issues).Any(i => i.Message.Contains("FOOTING_PLACEMENT", StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void Unused_placement_is_noted_not_rejected()
    {
        var (_, issues) = ScheduleReader.ParseGrids(MinimalGrids(), mode: RcMode.RebarOnly);
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.True(issues.Any(i => i.Severity == IssueSeverity.Info && i.Message.Contains("not used in this mode", StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void Declared_millimetres()
    {
        var (data, issues) = ScheduleReader.ParseGrids(MinimalGrids());
        Assert.Equal("mm", data.Units);
        Assert.True(Errors(issues).Count == 0, Messages(issues));
    }

    [Fact]
    public void Other_units_are_refused()
    {
        var (_, issues) = ScheduleReader.ParseGrids(MinimalGrids(("FOOTING_TYPES", """
            UNITS,m
            TypeMark,Length,Width,Thickness,CoverTop,CoverBottom,CoverSide
            F1,3,3,0.9,0.05,0.075,0.05
            """)));
        Assert.True(Errors(issues).Any(i => i.Message.Contains("UNITS", StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void Undeclared_units_warn_and_assume_mm()
    {
        var (data, issues) = ScheduleReader.ParseGrids(MinimalGrids(("FOOTING_TYPES", """
            TypeMark,Length,Width,Thickness,CoverTop,CoverBottom,CoverSide
            F1,3000,3000,900,50,75,50
            """)));
        Assert.Equal("mm", data.Units);
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.True(Warnings(issues).Any(i => i.Message.Contains("UNITS", StringComparison.Ordinal)), Messages(issues));
    }

    [Theory]
    [InlineData(12, 200.0, LayoutRule.NumberWithSpacing)]
    [InlineData(12, null, LayoutRule.FixedNumber)]
    [InlineData(null, 200.0, LayoutRule.MaximumSpacing)]
    [InlineData(null, null, null)]
    public void Layout_rule_follows_what_was_supplied(int? count, double? spacing, LayoutRule? expected) =>
        Assert.Equal(expected, new FootingRebarRow { TypeMark = "F1", Layer = "B1", Direction = "X", DiameterMm = 16, Count = count, SpacingMm = spacing }.LayoutRule());

    [Theory]
    [InlineData("B1", 0)]
    [InlineData("T1", 0)]
    [InlineData("B2", 1)]
    [InlineData("T2", 1)]
    public void Layer_index_counts_from_the_face(string layer, int index) =>
        Assert.Equal(index, new FootingRebarRow { TypeMark = "F1", Layer = layer }.LayerIndex());

    [Fact]
    public void Faces_are_distinguished()
    {
        Assert.True(new FootingRebarRow { TypeMark = "F1", Layer = "B1" }.IsBottom);
        Assert.True(new FootingRebarRow { TypeMark = "F1", Layer = "T2" }.IsTop);
        Assert.False(new FootingRebarRow { TypeMark = "F1", Layer = "T1" }.IsBottom);
    }
}
