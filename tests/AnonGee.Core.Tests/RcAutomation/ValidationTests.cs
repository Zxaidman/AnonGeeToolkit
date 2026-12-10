using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using static AnonGee.Core.Tests.RcAutomation.RcTestData;

namespace AnonGee.Core.Tests.RcAutomation;

/// <summary>Ported from tests/test_rc_automation.py: validation baseline, type, rebar and column rules, issue reporting.</summary>
public sealed class ValidationTests
{
    private const string FootingTypesHeader = "UNITS,mm\nTypeMark,Length,Width,Thickness,CoverTop,CoverBottom,CoverSide\n";
    private const string FootingRebarHeader = "TypeMark,Layer,Direction,Diameter,Count,Spacing,ShapeCode\n";
    private const string ColumnRebarHeader = "TypeMark,BarRole,Diameter,Count,Spacing,ShapeCode\n";
    private const string ColumnRebarZoneHeader = "TypeMark,BarRole,Diameter,Count,Spacing,ShapeCode,SpacingEnd,ConfinementLength\n";

    public static TheoryData<string, string, string> ErrorCases => new()
    {
        { "FOOTING_TYPES", FootingTypesHeader + "F1,3000,3000,900,50,75,50\nF1,2400,2400,750,50,75,50", "already defined" },
        { "FOOTING_TYPES", FootingTypesHeader + "F1,3000,3000,100,50,75,50", "no room for bars" },
        { "FOOTING_REBAR", FootingRebarHeader + "F1,B1,X,13,15,200,21", "not a BS 8666:2020 bar size" },
        { "FOOTING_REBAR", FootingRebarHeader + "F1,B1,X,20,15,16,21", "overlap" },
        { "FOOTING_REBAR", FootingRebarHeader + "F1,B1,X,16,,,21", "nothing to lay out" },
        { "FOOTING_REBAR", FootingRebarHeader + "F1,B1,X,16,15,200,21\nF1,B1,X,20,12,250,21", "already described" },
        { "FOOTING_REBAR", FootingRebarHeader + "F1,B1,X,16,15,200,51", "closed link" },
        { "FOOTING_REBAR", FootingRebarHeader + "F9,B1,X,16,15,200,21", "No footing type" },
        { "COLUMN_REBAR", ColumnRebarHeader + "C1,Main,20,8,,00\nC1,Tie,10,,200,00", "must be a closed link" },
        { "COLUMN_REBAR", ColumnRebarHeader + "C1,Main,20,8,,00\nC1,Tie,10,,,51", "Spacing is required" },
        { "COLUMN_REBAR", ColumnRebarHeader + "C1,Main,20,,200,00\nC1,Tie,10,,200,51", "Count is required" },
        { "COLUMN_REBAR", ColumnRebarZoneHeader + "C1,Main,20,8,,00,,\nC1,Tie,10,,200,51,100,", "no zone for it to apply to" },
        { "COLUMN_REBAR", ColumnRebarHeader + "C1,Main,20,8,,00\nC1,Tie,10,,200,51\nC1,Tie,10,,150,51", "already described" },
    };

    [Theory]
    [MemberData(nameof(ErrorCases))]
    public void A_broken_rule_is_an_error_naming_it(string sheet, string csv, string fragment)
    {
        var (_, issues) = Validate(RcMode.CreateAll, (sheet, csv));
        Assert.True(Errors(issues).Any(i => i.Message.Contains(fragment, StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void The_minimal_workbook_is_clean()
    {
        var (_, issues) = Validate();
        Assert.True(Errors(issues).Count == 0, Messages(issues));
    }

    [Fact]
    public void The_sample_workbook_is_clean()
    {
        var (data, parse) = ScheduleReader.ParseGrids(FixtureGrids());
        var issues = parse.Concat(ScheduleValidator.Validate(data)).ToList();
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.Equal(3, data.FootingTypes.Count);
        Assert.Equal(3, data.ColumnTypes.Count);
    }

    [Fact]
    public void Sample_column_carries_two_main_bar_groups()
    {
        var (data, _) = ScheduleReader.ParseGrids(FixtureGrids());
        Assert.Equal([16.0, 20.0], data.ColumnRebarFor("C1").Where(r => r.IsMain).Select(r => r.DiameterMm!.Value).Order());
    }

    [Fact]
    public void Empty_workbook_is_an_error() => Assert.NotEmpty(Errors(ScheduleValidator.Validate(new WorkbookData())));

    [Fact]
    public void Duplicate_rows_survive_parsing()
    {
        var (data, _) = ScheduleReader.ParseGrids(MinimalGrids(("FOOTING_TYPES", FootingTypesHeader + "F1,3000,3000,900,50,75,50\nF1,2400,2400,750,50,75,50")));
        Assert.Equal(2, data.FootingTypes.Count);
        Assert.Single(data.FootingTypeByMark);
        Assert.Equal(3000.0, data.FootingType("F1")!.LengthMm);
    }

    [Fact]
    public void Metres_typed_as_millimetres_are_flagged()
    {
        var (_, issues) = Validate(RcMode.CreateAll, ("FOOTING_TYPES", FootingTypesHeader + "F1,3,3,0.9,50,75,50"));
        Assert.True(Errors(issues).Count + Warnings(issues).Count > 0, Messages(issues));
        Assert.Contains("units", Messages(issues).ToLowerInvariant(), StringComparison.Ordinal);
    }

    [Fact]
    public void Column_cover_wider_than_the_section()
    {
        var (_, issues) = Validate(RcMode.CreateAll, ("COLUMN_TYPES", "TypeMark,Width,Depth,Cover\nC1,400,60,40"));
        Assert.NotEmpty(Errors(issues));
    }

    [Fact]
    public void Unknown_layer_and_direction_are_rejected()
    {
        var (_, issues) = Validate(RcMode.CreateAll, ("FOOTING_REBAR", FootingRebarHeader + "F1,MIDDLE,Z,16,15,200,21"));
        var text = Messages(Errors(issues));
        Assert.Contains("Layer", text, StringComparison.Ordinal);
        Assert.Contains("Direction", text, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("FOOTING_REBAR", FootingRebarHeader + "F1,B1,X,16,15,200,41", "cannot build its geometry")]
    [InlineData("FOOTING_REBAR", FootingRebarHeader + "F1,T1,X,16,15,200,00", "no bottom reinforcement")]
    [InlineData("COLUMN_REBAR", ColumnRebarZoneHeader + "C1,Main,20,8,,00,,\nC1,Tie,10,,150,51,250,600", "tighter, not looser")]
    [InlineData("COLUMN_REBAR", ColumnRebarHeader + "C1,Main,20,8,,00", "no ties")]
    public void A_doubtful_row_warns(string sheet, string csv, string fragment)
    {
        var (_, issues) = Validate(RcMode.CreateAll, (sheet, csv));
        Assert.True(Warnings(issues).Any(i => i.Message.Contains(fragment, StringComparison.Ordinal)), Messages(issues));
    }

    [Theory]
    [InlineData("FOOTING_REBAR", FootingRebarHeader + "F1,B1,X,16,15,200,41")]
    [InlineData("FOOTING_REBAR", FootingRebarHeader + "F1,T1,X,16,15,200,00")]
    [InlineData("COLUMN_REBAR", ColumnRebarHeader + "C1,Main,20,8,,00")]
    public void A_warning_does_not_block(string sheet, string csv)
    {
        var (_, issues) = Validate(RcMode.CreateAll, (sheet, csv));
        Assert.True(Errors(issues).Count == 0, Messages(issues));
    }

    [Fact]
    public void A_cage_wider_than_its_column_is_rejected()
    {
        var (_, issues) = Validate(RcMode.CreateAll,
            ("COLUMN_TYPES", "TypeMark,Width,Depth,Cover\nC1,150,600,40"),
            ("COLUMN_REBAR", ColumnRebarHeader + "C1,Main,32,8,,00\nC1,Tie,10,,200,51"));
        Assert.True(Errors(issues).Any(i => i.Message.Contains("cage does not fit", StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void An_issue_names_the_cell() =>
        Assert.Equal("FOOTING_REBAR row 7 · Diameter — 13 mm is not a bar size",
            ScheduleIssue.Error("13 mm is not a bar size", "FOOTING_REBAR", 7, "Diameter").ToString());

    [Fact]
    public void Errors_sort_before_warnings_before_info()
    {
        var sorted = ScheduleIssues.Sort([ScheduleIssue.Info("counts"), ScheduleIssue.Warning("odd"), ScheduleIssue.Error("broken")]);
        Assert.Equal([IssueSeverity.Error, IssueSeverity.Warning, IssueSeverity.Info], sorted.Select(i => i.Severity));
    }

    [Fact]
    public void Counts_cover_every_severity()
    {
        var counts = ScheduleIssues.CountBySeverity([ScheduleIssue.Error("x")]);
        Assert.Equal(1, counts[IssueSeverity.Error]);
        Assert.Equal(0, counts[IssueSeverity.Warning]);
        Assert.Equal(0, counts[IssueSeverity.Info]);
    }

    [Fact]
    public void Validation_reports_what_it_read()
    {
        var (_, issues) = Validate();
        Assert.True(issues.Any(i => i.Severity == IssueSeverity.Info && i.Message.Contains("footing types", StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void Supported_codes_are_a_subset_of_known_ones()
    {
        Assert.Subset(RcStandards.KnownShapeCodes.ToHashSet(), RcStandards.SupportedShapeCodes.ToHashSet());
        Assert.Subset(RcStandards.SupportedShapeCodes.ToHashSet(), RcStandards.LinkShapeCodes.ToHashSet());
    }

    [Fact]
    public void Every_supported_code_has_a_description()
    {
        foreach (var code in RcStandards.SupportedShapeCodes)
        {
            Assert.False(string.IsNullOrEmpty(RcStandards.DescribeShape(code)));
        }
    }
}
