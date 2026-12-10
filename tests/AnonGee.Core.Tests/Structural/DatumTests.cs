using AnonGee.Core.Geometry2D;
using Segment2 = AnonGee.Core.Structural.Segment2;
using AnonGee.Core.Structural;

namespace AnonGee.Core.Tests.Structural;

/// <summary>Ported from tests/test_datum.py: levels.sync and grids.sync, decided without Revit.</summary>
public sealed class DatumTests
{
    private static List<IReadOnlyList<string>> Rows(params string?[][] rows) =>
        rows.Select(r => (IReadOnlyList<string>)r.Select(c => c ?? string.Empty).ToList()).ToList();

    /// <summary>A LEVELS grid with a title block above it, the way a real one grows.</summary>
    private static List<IReadOnlyList<string>> LevelSheet(params string?[][] rows) =>
        [.. Rows(["AnonGee Bridge", "", ""], ["", "", ""], ["Name", "Elevation", "LevelType", "Story", "Comments"]), .. Rows(rows)];

    private static List<ExistingLevel> Model(params (string Name, double Mm)[] levels) =>
        levels.Select((l, i) => new ExistingLevel(l.Name, i + 1, l.Mm)).ToList();

    private static (IReadOnlyList<LevelPlan> Plans, IReadOnlyList<ScheduleIssue> Issues) PlanLevels(string[][] rows, List<ExistingLevel> existing) =>
        Datum.PlanLevels(Datum.ParseLevels(LevelSheet(rows)).Rows, existing);

    [Fact]
    public void The_header_is_found_rather_than_assumed()
    {
        var (rows, issues) = Datum.ParseLevels(LevelSheet(["01 GROUND LVL.", "0"]));
        Assert.Equal(["01 GROUND LVL."], rows.Select(r => r.Name));
        Assert.Equal(4, rows[0].Row);
        Assert.Empty(issues);
    }

    [Fact]
    public void A_missing_header_is_an_error_naming_what_it_wanted()
    {
        var (_, issues) = Datum.ParseLevels(Rows(["a", "b"], ["1", "2"]));
        Assert.Contains("Name", issues[0].Message, StringComparison.Ordinal);
        Assert.Contains("Elevation", issues[0].Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_heading_with_a_unit_on_it_still_matches()
    {
        var (rows, _) = Datum.ParseLevels(Rows(["LEVEL NAME", "RL (mm)", "Storey"], ["01 GROUND LVL.", "0", "yes"]));
        Assert.Equal("01 GROUND LVL.", rows[0].Name);
        Assert.Equal(0.0, rows[0].ElevationMm);
    }

    [Fact]
    public void A_column_called_level_is_a_name_and_not_a_height()
    {
        var (rows, _) = Datum.ParseLevels(Rows(["Level", "Elevation"], ["01 GROUND LVL.", "0"]));
        Assert.Equal("01 GROUND LVL.", rows[0].Name);
        Assert.Equal(0.0, rows[0].ElevationMm);
    }

    [Fact]
    public void An_elevation_with_a_unit_on_it_still_reads() =>
        Assert.Equal(3300.0, Datum.ParseLevels(LevelSheet(["L1", "3,300 mm"])).Rows[0].ElevationMm);

    [Fact]
    public void An_unreadable_elevation_names_its_cell()
    {
        var (_, issues) = Datum.ParseLevels(LevelSheet(["L1", "about waist height"]));
        Assert.Equal(IssueSeverity.Error, issues[0].Severity);
        Assert.Equal(4, issues[0].Row);
        Assert.Equal("Elevation", issues[0].Column);
    }

    [Fact]
    public void A_blank_row_is_not_an_error()
    {
        var (rows, issues) = Datum.ParseLevels(LevelSheet(["01 GROUND LVL.", "0"], ["", ""], ["", ""]));
        Assert.Single(rows);
        Assert.Empty(issues);
    }

    [Fact]
    public void Silence_about_story_is_not_a_no() =>
        Assert.Null(Datum.ParseLevels(LevelSheet(["L1", "0", "", "", ""])).Rows[0].Story);

    [Fact]
    public void A_level_the_model_lacks_is_created() =>
        Assert.Equal(PlanAction.Create, PlanLevels([["02 1ST FLOOR LVL.", "3300"]], Model()).Plans[0].Action);

    [Theory]
    [InlineData("01 GROUND LVL.", 0)]
    [InlineData("01 GROUND LVL.", 0.2)]
    [InlineData("01 ground lvl.", 0)]
    public void A_level_that_agrees_is_left_alone(string sheetName, double modelMm)
    {
        var plan = PlanLevels([[sheetName, "0"]], Model(("01 GROUND LVL.", modelMm))).Plans[0];
        Assert.Equal(PlanAction.Matches, plan.Action);
        Assert.False(plan.WillWrite);
    }

    [Fact]
    public void A_real_difference_is_a_modification_that_says_both_numbers()
    {
        var plan = PlanLevels([["01 GROUND LVL.", "0"]], Model(("01 GROUND LVL.", 100))).Plans[0];
        Assert.Equal(PlanAction.Modify, plan.Action);
        Assert.Contains("100", plan.Reason, StringComparison.Ordinal);
    }

    [Fact]
    public void A_level_the_sheet_omits_is_reported_and_never_touched()
    {
        var (plans, issues) = PlanLevels([["01 GROUND LVL.", "0"]], Model(("01 GROUND LVL.", 0), ("Site", -2000)));
        Assert.Single(plans);
        var left = Assert.Single(issues, i => i.Message.Contains("left alone", StringComparison.Ordinal));
        Assert.Contains("Site", left.Message, StringComparison.Ordinal);
        Assert.Equal(IssueSeverity.Info, left.Severity);
    }

    [Fact]
    public void A_second_level_is_never_created_at_an_occupied_elevation()
    {
        var (plans, issues) = PlanLevels([["01 GROUND LVL.", "0"]], Model(("Level 1", 0)));
        Assert.Equal(PlanAction.Blocked, plans[0].Action);
        Assert.Contains("Level 1", plans[0].Reason, StringComparison.Ordinal);
        Assert.Contains("rename", issues.First(i => i.IsError).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_duplicate_in_the_sheet_is_refused_with_the_first_row_number()
    {
        var (plans, issues) = PlanLevels([["L1", "0"], ["L1", "3300"]], Model());
        Assert.Equal(PlanAction.Invalid, plans[1].Action);
        Assert.Contains("row 4", plans[1].Reason, StringComparison.Ordinal);
        Assert.Equal("Name", issues[0].Column);
    }

    [Fact]
    public void A_row_with_no_elevation_plans_nothing()
    {
        var plan = PlanLevels([["L1", "nonsense"]], Model()).Plans[0];
        Assert.Equal(PlanAction.Invalid, plan.Action);
        Assert.False(plan.WillWrite);
    }

    [Fact]
    public void Running_it_twice_changes_nothing_the_second_time()
    {
        string[][] rows = [["00 FOUNDATION LVL.", "-1500"], ["01 GROUND LVL.", "0"], ["02 1ST FLOOR LVL.", "3300"]];
        Assert.Equal(3, PlanCounts.Of(PlanLevels(rows, Model()).Plans.Select(p => p.Action)).Created);
        var second = PlanLevels(rows, Model(("00 FOUNDATION LVL.", -1500), ("01 GROUND LVL.", 0), ("02 1ST FLOOR LVL.", 3300))).Plans;
        var counts = PlanCounts.Of(second.Select(p => p.Action));
        Assert.Equal(3, counts.Matched);
        Assert.Equal(0, counts.Created + counts.Modified);
        Assert.DoesNotContain(second, p => p.WillWrite);
    }

    [Fact]
    public void Changing_one_elevation_moves_exactly_one_level()
    {
        string[][] rows = [["00 FOUNDATION LVL.", "-1500"], ["01 GROUND LVL.", "0"], ["02 1ST FLOOR LVL.", "3600"]];
        var plans = PlanLevels(rows, Model(("00 FOUNDATION LVL.", -1500), ("01 GROUND LVL.", 0), ("02 1ST FLOOR LVL.", 3300))).Plans;
        var counts = PlanCounts.Of(plans.Select(p => p.Action));
        Assert.Equal(1, counts.Modified);
        Assert.Equal(2, counts.Matched);
        Assert.Equal("02 1ST FLOOR LVL.", plans.Single(p => p.Action == PlanAction.Modify).Row.Name);
    }

    private static List<IReadOnlyList<string>> GridSheet(params string?[][] rows) =>
        [.. Rows(["Name", "X1", "Y1", "X2", "Y2", "Angle", "Length", "BubbleStart", "BubbleEnd", "Comments"]),
         .. Rows(rows.Select(r => r.Concat(Enumerable.Repeat<string?>(null, 10 - r.Length)).ToArray()).ToArray())];

    private static (Segment2? Line, string Note) Line(params string?[] row)
    {
        var rows = Datum.ParseGrids(GridSheet(row)).Rows;
        return Datum.GridLine(rows[0], Datum.DefaultLength(rows));
    }

    [Theory]
    [InlineData("0", 10000, 0)]
    [InlineData("90", 0, 10000)]
    [InlineData("30", 8660.254037844386, 5000)]
    public void An_angle_lands_where_the_trigonometry_says(string angle, double x, double y)
    {
        var (line, note) = Line("S", "0", "0", null, null, angle, "10000");
        Assert.Equal(string.Empty, note);
        Assert.Equal(x, line!.Value.End.X, 6);
        Assert.Equal(y, line.Value.End.Y, 6);
    }

    [Fact]
    public void Both_ends_win_over_an_angle_that_disagrees()
    {
        var (line, note) = Line("X", "0", "0", "10000", "0", "45");
        Assert.Equal(0.0, line!.Value.End.Y, 6);
        Assert.Contains("45", note, StringComparison.Ordinal);
        Assert.Contains("points win", note, StringComparison.Ordinal);
    }

    [Fact]
    public void An_angle_that_agrees_says_nothing() => Assert.Equal(string.Empty, Line("X", "0", "0", "10000", "0", "0").Note);

    [Fact]
    public void A_row_with_neither_an_end_nor_an_angle_is_not_a_grid()
    {
        var (line, note) = Line("X", "0", "0");
        Assert.Null(line);
        Assert.Contains("angle", note, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData("5000", 5000)]
    [InlineData(null, 30000)]
    public void A_row_takes_its_own_length_or_borrows_the_sheets_extent(string? length, double expected)
    {
        var rows = Datum.ParseGrids(GridSheet(["A", "0", "0", "0", "30000"], ["S", "0", "0", null, null, "0", length])).Rows;
        Assert.Equal(expected, Datum.GridLine(rows[1], Datum.DefaultLength(rows)).Line!.Value.End.X, 6);
    }

    private static Segment2 Seg(double x1, double y1, double x2, double y2) => new(new Point2(x1, y1), new Point2(x2, y2));

    private static (IReadOnlyList<GridPlan> Plans, IReadOnlyList<ScheduleIssue> Issues) PlanGrids(string[][] rows, params (string Name, Segment2 Line)[] existing) =>
        Datum.PlanGrids(Datum.ParseGrids(GridSheet(rows)).Rows, existing.Select((g, i) => new ExistingGrid(g.Name, i + 1, g.Line)).ToList());

    [Fact]
    public void A_grid_the_model_lacks_is_created() =>
        Assert.Equal(PlanAction.Create, PlanGrids([["A", "0", "-2000", "0", "14000"]]).Plans[0].Action);

    [Theory]
    [InlineData(0, 0, 0, 6000)]
    [InlineData(0, 14000, 0, -2000)]
    public void The_same_line_drawn_shorter_or_backwards_is_the_same_grid(double x1, double y1, double x2, double y2) =>
        Assert.Equal(PlanAction.Matches, PlanGrids([["A", "0", "-2000", "0", "14000"]], ("A", Seg(x1, y1, x2, y2))).Plans[0].Action);

    [Fact]
    public void A_parallel_grid_somewhere_else_is_moved() =>
        Assert.Equal(PlanAction.Modify, PlanGrids([["A", "0", "-2000", "0", "14000"]], ("A", Seg(500, 0, 500, 6000))).Plans[0].Action);

    [Fact]
    public void A_grid_running_a_different_way_is_never_redrawn()
    {
        var (plans, issues) = PlanGrids([["A", "0", "0", "0", "14000"]], ("A", Seg(0, 0, 14000, 0)));
        Assert.Equal(PlanAction.Blocked, plans[0].Action);
        Assert.Contains("90", plans[0].Reason, StringComparison.Ordinal);
        Assert.Contains("dimensioned", issues.First(i => i.IsError).Message, StringComparison.Ordinal);
    }

    [Fact]
    public void A_second_grid_is_never_put_on_an_occupied_line()
    {
        var (plans, issues) = PlanGrids([["B", "0", "-2000", "0", "14000"]], ("A", Seg(0, 0, 0, 6000)));
        Assert.Equal(PlanAction.Blocked, plans[0].Action);
        Assert.Contains("A", plans[0].Reason, StringComparison.Ordinal);
        Assert.Contains(issues, i => i.Message.Contains("rename", StringComparison.Ordinal));
    }

    [Fact]
    public void A_grid_the_sheet_omits_is_left_alone()
    {
        var (_, issues) = PlanGrids([["A", "0", "0", "0", "14000"]], ("A", Seg(0, 0, 0, 14000)), ("Z", Seg(9, 9, 9, 99)));
        var left = Assert.Single(issues, i => i.Message.Contains("left alone", StringComparison.Ordinal));
        Assert.Contains("Z", left.Message, StringComparison.Ordinal);
    }
}
