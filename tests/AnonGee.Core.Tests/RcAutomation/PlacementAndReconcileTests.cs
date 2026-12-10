using AnonGee.Core.Geometry2D;
using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using static AnonGee.Core.Tests.RcAutomation.RcTestData;

namespace AnonGee.Core.Tests.RcAutomation;

/// <summary>Ported from tests/test_rc_automation.py: outline parsing, placement validation, reconciliation, geometry deferral.</summary>
public sealed class PlacementAndReconcileTests
{
    private const string PlacementHeader = "Mark,TypeMark,GridX,GridY,X,Y,Level\n";

    [Fact]
    public void A_polygon_reads()
    {
        var (points, error) = ScheduleReader.ParseOutline("0,0; 4500,0; 4500,3000; 2250,4200; 0,3000");
        Assert.Null(error);
        Assert.Equal(5, points!.Count);
        Assert.Equal(new Point2(0, 0), points[0]);
        Assert.Equal(new Point2(2250, 4200), points[3]);
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public void A_blank_outline_is_not_an_error(string? text)
    {
        var (points, error) = ScheduleReader.ParseOutline(text);
        Assert.Null(points);
        Assert.Null(error);
    }

    [Fact]
    public void A_repeated_closing_point_is_dropped()
    {
        var (points, error) = ScheduleReader.ParseOutline("0,0; 3000,0; 3000,2000; 0,2000; 0,0");
        Assert.Null(error);
        Assert.Equal(4, points!.Count);
    }

    [Theory]
    [InlineData("0,0; 3000,0", "at least 3")]
    [InlineData("0,0; 3000; 3000,2000", "3000")]
    [InlineData("0,0; a,b; 3000,2000", "numbers")]
    public void A_bad_outline_says_what_is_wrong(string text, string fragment) =>
        Assert.Contains(fragment, ScheduleReader.ParseOutline(text).Error, StringComparison.Ordinal);

    [Fact]
    public void The_sample_workbook_places_cleanly()
    {
        var (data, parse) = ScheduleReader.ParseGrids(FixtureGrids());
        var issues = parse.Concat(ScheduleValidator.Validate(data)).ToList();
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.Equal(6, data.FootingPlacements.Count);
        Assert.Equal(5, data.ColumnPlacements.Count);
    }

    [Fact]
    public void The_sample_carries_a_non_rectangular_pad()
    {
        var (data, _) = ScheduleReader.ParseGrids(FixtureGrids());
        var shaped = data.FootingPlacements.Where(p => p.HasOutline).ToList();
        Assert.Single(shaped);
        Assert.Equal(5, shaped[0].Outline!.Count);
    }

    [Fact]
    public void Grid_references_and_coordinates_both_locate_a_row()
    {
        var (data, _) = ScheduleReader.ParseGrids(FixtureGrids());
        var byMark = data.FootingPlacements.ToDictionary(p => p.Mark);
        Assert.True(byMark["F1-A1"].HasGridReference);
        Assert.Equal("A-1", byMark["F1-A1"].LocationDescription());
        Assert.True(byMark["F3-P1"].HasCoordinates);
        Assert.All(data.FootingPlacements, p => Assert.True(p.IsLocatable));
    }

    public static TheoryData<string, string, string> PlacementErrors => new()
    {
        { "FOOTING_PLACEMENT", PlacementHeader + "F1-A1,F1,,,,,Foundation", "No position" },
        { "FOOTING_PLACEMENT", PlacementHeader + "F1-A1,F1,A,,,,Foundation", "Only one grid reference" },
        { "FOOTING_PLACEMENT", PlacementHeader + "F1-A1,F1,,,12500,,Foundation", "Only one coordinate" },
        { "FOOTING_PLACEMENT", "Mark,TypeMark,X,Y,Level\nF9-A1,F9,0,0,Foundation", "No footing type" },
        { "FOOTING_PLACEMENT", "Mark,TypeMark,X,Y,Level\nF1-A1,F1,0,0,Foundation\nF1-A1,F1,3000,0,Foundation", "already placed" },
        { "COLUMN_PLACEMENT", "Mark,TypeMark,X,Y,BaseLevel,TopLevel\nC1-A1,C1,0,0,Level 1,Level 1", "no height" },
        { "FOOTING_PLACEMENT", "Mark,TypeMark,X,Y,Level,Outline\nF1-A1,F1,0,0,Foundation,\"0,0; 1000,0; 2000,0\"", "no area" },
    };

    [Theory]
    [MemberData(nameof(PlacementErrors))]
    public void A_bad_placement_is_an_error(string sheet, string csv, string fragment)
    {
        var (_, issues) = Validate(RcMode.CreateAll, (sheet, csv));
        Assert.True(Errors(issues).Any(i => i.Message.Contains(fragment, StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void A_type_that_is_never_placed_warns()
    {
        var (_, issues) = Validate(RcMode.CreateAll,
            ("FOOTING_TYPES", "UNITS,mm\nTypeMark,Length,Width,Thickness,CoverTop,CoverBottom,CoverSide\nF1,3000,3000,900,50,75,50\nF2,2400,2400,750,50,75,50"),
            ("FOOTING_REBAR", "TypeMark,Layer,Direction,Diameter,Count,Spacing,ShapeCode\nF1,B1,X,16,15,200,21\nF2,B1,X,16,12,200,21"));
        Assert.True(Errors(issues).Count == 0, Messages(issues));
        Assert.True(Warnings(issues).Any(i => i.Message.Contains("never placed", StringComparison.Ordinal)), Messages(issues));
    }

    [Fact]
    public void Placement_is_not_checked_when_nothing_is_created()
    {
        var (_, issues) = Validate(RcMode.RebarOnly, ("FOOTING_PLACEMENT", PlacementHeader + "F1-A1,F1,,,,,"));
        Assert.True(Errors(issues).Count == 0, Messages(issues));
    }

    private static Dictionary<string, double?> Values(params (string Field, double? Value)[] pairs) =>
        pairs.ToDictionary(p => p.Field, p => p.Value, StringComparer.Ordinal);

    private static Reconciliation Compare(Dictionary<string, double?> excel, Dictionary<string, double?> model) =>
        Reconcile.Compare("F1-A1", "Footing", excel, model);

    [Fact]
    public void Agreement_produces_no_conflicts()
    {
        var result = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3000.0)));
        Assert.True(result.Agrees);
        Assert.Empty(result.Conflicts);
    }

    [Fact]
    public void A_difference_is_found_and_described()
    {
        var result = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0)));
        Assert.Equal(1, result.FieldCount);
        Assert.Equal("Length: 3000 in the schedule, 3200 in the model", result.Conflicts[0].Describe());
    }

    [Fact]
    public void Excel_wins_by_default_and_the_user_can_choose_the_model()
    {
        var result = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0)));
        Assert.Equal(ReconcileSource.Excel, result.Source);
        Assert.Equal(3000.0, result.Resolved("length_mm"));
        Assert.False(result.IsUserChoice);
        result.Choose(ReconcileSource.Model);
        Assert.Equal(3200.0, result.Resolved("length_mm"));
        Assert.True(result.IsUserChoice);
    }

    [Fact]
    public void A_default_is_distinguishable_from_a_decision()
    {
        var chosen = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0))).Choose(ReconcileSource.Excel);
        var untouched = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0)));
        Assert.Equal(chosen.Source, untouched.Source);
        Assert.True(chosen.IsUserChoice);
        Assert.False(untouched.IsUserChoice);
    }

    [Fact]
    public void Rounding_noise_is_not_a_conflict() =>
        Assert.True(Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3000.4))).Agrees);

    [Fact]
    public void Bar_counts_are_exact() =>
        Assert.Equal(1, Reconcile.Compare("F1 B1", "Rebar", Values(("count", 15)), Values(("count", 14))).FieldCount);

    [Fact]
    public void A_field_the_model_cannot_report_is_not_a_conflict()
    {
        var result = Compare(Values(("length_mm", 3000.0)), Values());
        Assert.True(result.Agrees);
        Assert.Equal(3000.0, result.Resolved("length_mm"));
    }

    [Fact]
    public void Choosing_the_model_still_falls_back_to_the_schedule()
    {
        var result = Compare(Values(("length_mm", 3000.0), ("width_mm", 3000.0)), Values(("length_mm", 3200.0))).Choose(ReconcileSource.Model);
        Assert.Equal(3200.0, result.Resolved("length_mm"));
        Assert.Equal(3000.0, result.Resolved("width_mm"));
    }

    [Fact]
    public void A_field_the_schedule_omits_is_not_compared() =>
        Assert.Equal(["length_mm"], Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3000.0), ("thickness_mm", 900.0))).Differences.Select(d => d.Field));

    [Fact]
    public void Footings_columns_and_rebar_reconcile_from_workbook_objects()
    {
        var (data, _) = ScheduleReader.ParseGrids(FixtureGrids());
        var footing = data.FootingPlacements[0];
        var footingResult = Reconcile.CompareFooting(footing, data.FootingType(footing.TypeMark), Values(("length_mm", 3200.0), ("width_mm", 3000.0), ("thickness_mm", 900.0)));
        Assert.Equal("F1-A1", footingResult.Key);
        Assert.Equal(["Length"], footingResult.Conflicts.Select(d => d.Label));

        var column = data.ColumnPlacements[0];
        var columnResult = Reconcile.CompareColumn(column, data.ColumnType(column.TypeMark), Values(("width_mm", 300.0), ("depth_mm", 600.0), ("cover_mm", 30.0)));
        Assert.Equal(["Cover"], columnResult.Conflicts.Select(d => d.Label));

        var rebarResult = Reconcile.CompareRebar(data.FootingRebar[0], Values(("diameter_mm", 16.0), ("spacing_mm", 250.0), ("count", 15)));
        Assert.Equal("F1 B1", rebarResult.Key);
        Assert.Equal(["Spacing"], rebarResult.Conflicts.Select(d => d.Label));
    }

    [Fact]
    public void Summary_counts_sides_and_decisions()
    {
        var agreeing = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3000.0)));
        var defaulted = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0)));
        var chosen = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0))).Choose(ReconcileSource.Model);
        var summary = Reconcile.Summarise([agreeing, defaulted, chosen]);
        Assert.Equal(3, summary.Compared);
        Assert.Equal(1, summary.Matching);
        Assert.Equal(2, summary.Differing);
        Assert.Equal(1, summary.UsingExcel);
        Assert.Equal(1, summary.UsingModel);
        Assert.Equal(1, summary.UserDecided);
    }

    [Fact]
    public void Differences_are_reported_as_info_not_warnings()
    {
        var found = Reconcile.IssuesFor([Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0)))]);
        Assert.Single(found);
        Assert.Equal(IssueSeverity.Info, found[0].Severity);
        Assert.Contains("using the excel", found[0].Message.ToLowerInvariant(), StringComparison.Ordinal);
    }

    private static Reconciliation Geometric() => Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3200.0)));

    private static Reconciliation Parametric() => Compare(Values(("cover_top_mm", 50.0)), Values(("cover_top_mm", 40.0)));

    [Fact]
    public void Geometry_changes_are_deferred_and_reported_only()
    {
        Assert.True(Reconcile.GeometryChangesAreDeferred);
        Assert.True(Geometric().Conflicts[0].IsGeometric);
        Assert.Empty(Geometric().ActionableConflicts);
        Assert.Equal(ReconcileStrategy.ReportOnly, Reconcile.StrategyFor(true));
        Assert.Equal(ReconcileStrategy.ReportOnly, Reconcile.StrategyFor(false));
        Assert.True(Geometric().IsReportOnly);
    }

    [Fact]
    public void A_cover_difference_is_not_geometric()
    {
        var result = Parametric();
        Assert.False(result.Conflicts[0].IsGeometric);
        Assert.Single(result.ActionableConflicts);
        Assert.False(result.IsReportOnly);
    }

    [Fact]
    public void The_report_never_implies_a_change_that_did_not_happen()
    {
        var text = Geometric().Describe();
        Assert.Contains("Reported only", text, StringComparison.Ordinal);
        Assert.Contains("length", text, StringComparison.Ordinal);
    }

    [Fact]
    public void An_agreeing_row_has_no_strategy()
    {
        var agreeing = Compare(Values(("length_mm", 3000.0)), Values(("length_mm", 3000.0)));
        Assert.Null(agreeing.Strategy());
        Assert.False(agreeing.IsReportOnly);
    }

    [Fact]
    public void Every_strategy_has_a_label()
    {
        foreach (var strategy in Enum.GetValues<ReconcileStrategy>())
        {
            Assert.False(string.IsNullOrEmpty(Reconcile.StrategyLabel(strategy)));
        }
    }

    [Fact]
    public void Summary_counts_what_was_only_reported()
    {
        var summary = Reconcile.Summarise([Geometric(), Parametric()]);
        Assert.Equal(2, summary.Differing);
        Assert.Equal(1, summary.ReportOnly);
    }
}
