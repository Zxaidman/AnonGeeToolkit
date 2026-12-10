using AnonGee.Core.RcAutomation;
using AnonGee.Core.Structural;
using static AnonGee.Core.Tests.RcAutomation.RcTestData;

namespace AnonGee.Core.Tests.RcAutomation;

/// <summary>
/// Ported from ReportingTests in tests/test_rc_automation_ui.py. The Python tests read the
/// script's source; here the same promises are checked against <see cref="RcRunText"/>.
/// </summary>
public sealed class RcRunTextTests
{
    private static RcRunResult Result(IReadOnlyList<string>? errors = null) =>
        new(false, 0, 2, 4, 30, 6, ["handle not found"], [], errors ?? [], [], []);

    [Fact]
    public void Which_modes_can_build_is_decided_in_one_place()
    {
        Assert.True(RcRunText.CanBuild(RcMode.CreateAll));
        Assert.True(RcRunText.CanBuild(RcMode.RebarOnly));
        Assert.False(RcRunText.CanBuild(RcMode.Reconcile));
    }

    [Fact]
    public void The_mode_is_flagged_when_the_workbook_loads()
    {
        var (data, issues) = ScheduleReader.ParseGrids(FixtureGrids());
        var (text, isError) = RcRunText.DescribeWorkbook(data, issues, RcMode.Reconcile);
        Assert.True(isError);
        Assert.Contains(RcRunText.ModeNotBuilt(RcMode.Reconcile), text, StringComparison.Ordinal);
    }

    [Fact]
    public void The_probe_states_its_conclusion()
    {
        Assert.Contains("nothing to reinforce", RcRunText.Verdict(0, 0, 0, RcMode.RebarOnly), StringComparison.Ordinal);
        Assert.Contains("flagged structural", RcRunText.Verdict(3, 0, 0, RcMode.RebarOnly), StringComparison.Ordinal);
        Assert.Equal(string.Empty, RcRunText.Verdict(3, 0, 3, RcMode.RebarOnly));
    }

    [Fact]
    public void The_probe_resolves_levels_the_way_the_run_will()
    {
        var (data, _) = ScheduleReader.ParseGrids(FixtureGrids());
        var lines = RcRunText.MissingLevelLines(["00 FOUNDATION LVL.", "01 GROUND LVL.", "02 1ST FLOOR LVL.", "Level 1", "Level 2"], data);
        Assert.Contains(lines, l => l.Contains("Foundation → 00 FOUNDATION LVL.", StringComparison.Ordinal));
        Assert.DoesNotContain(lines, l => l.Contains("Could not be matched", StringComparison.Ordinal) && l.Contains("Foundation", StringComparison.Ordinal));
    }

    [Fact]
    public void The_report_carries_what_the_panel_showed()
    {
        var result = Result(["F1-A1: the host was deleted"]);
        var report = RcRunText.Report("C:/jobs/sample.xlsx", RcMode.RebarOnly, [], result, null, null, true);
        foreach (var line in RcRunText.ResultLines(result).Where(l => l.Length > 0))
        {
            Assert.Contains(line, report, StringComparison.Ordinal);
        }

        Assert.Contains("F1-A1: the host was deleted", report, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(true, "Ctrl+Z")]
    [InlineData(false, "Nothing in the model was changed")]
    public void The_report_does_not_call_itself_read_only(bool created, string closing)
    {
        var report = RcRunText.Report("sample.xlsx", RcMode.RebarOnly, [ScheduleIssue.Info("a note")], null, null, null, created);
        Assert.DoesNotContain("read-only", report.ToLowerInvariant(), StringComparison.Ordinal);
        Assert.Contains(RcRunText.Version, report, StringComparison.Ordinal);
        Assert.Contains(closing, report, StringComparison.Ordinal);
    }

    [Fact]
    public void A_report_for_a_mode_that_cannot_build_says_so() =>
        Assert.Contains(RcRunText.ModeNotBuilt(RcMode.Reconcile), RcRunText.Report("x.xlsx", RcMode.Reconcile, [], null, null, null, false), StringComparison.Ordinal);

    [Theory]
    [InlineData("C:/jobs/sample_schedule.xlsx", "sample_schedule_rc_report.txt")]
    [InlineData("", "workbook_rc_report.txt")]
    [InlineData(null, "workbook_rc_report.txt")]
    public void The_report_sits_beside_the_workbook(string? path, string expected) => Assert.Equal(expected, RcRunText.ReportFileName(path));

    [Fact]
    public void Repeated_lines_collapse_in_first_seen_order() =>
        Assert.Equal(["2x b", "a"], RcRunText.Collapse(["b", "a", "b"]));

    [Fact]
    public void The_grid_lists_what_needs_attention_first() =>
        Assert.Equal([HostStatus.Invalid, HostStatus.HasRebar, HostStatus.Skip, HostStatus.Create, HostStatus.Exists], HostStatus.PanelOrder.OrderBy(HostStatus.GridRank));
}
