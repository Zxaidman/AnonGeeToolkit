using System.IO;
using AnonGee.Core.Bridge;

namespace AnonGee.Core.Tests.Bridge;

/// <summary>Where the bridge lives, what Bridge Check concludes, and the command registry.</summary>
public sealed class BridgeHomeAndDiagnosisTests
{
    private static Func<string, string?> Env(params (string Name, string Value)[] values) =>
        name => values.FirstOrDefault(v => v.Name == name).Value;

    [Fact]
    public void The_environment_variable_wins()
    {
        Assert.Equal("X:/b", BridgePaths.Home(Env(("ANONGEE_BRIDGE_HOME", "X:/b"), ("LOCALAPPDATA", "L"))));
    }

    [Fact]
    public void Local_app_data_comes_before_roaming_and_home()
    {
        Assert.StartsWith("L", BridgePaths.Home(Env(("LOCALAPPDATA", "L"), ("APPDATA", "R"))), StringComparison.Ordinal);
        Assert.StartsWith("R", BridgePaths.Home(Env(("APPDATA", "R"))), StringComparison.Ordinal);
        Assert.StartsWith("H", BridgePaths.Home(Env(), "H"), StringComparison.Ordinal);
        Assert.EndsWith("bridge", BridgePaths.Home(Env(), "H"), StringComparison.Ordinal);
    }

    [Fact]
    public void The_urls_are_the_ones_the_macro_calls()
    {
        Assert.Equal("http://localhost:48884/anongee/ping", BridgeContract.Url(BridgeContract.RoutePing));
        Assert.Equal("http://localhost:48885/anongee/", BridgeContract.Prefix(48885));
        Assert.Equal(Path.Combine("r", "outbox"), BridgePaths.Outbox("r"));
    }

    [Fact]
    public void Nothing_listening_is_said_plainly()
    {
        var verdict = BridgeDiagnosis.Judge(new BridgeProbe(false, null, "not started", false, false, null, string.Empty));
        Assert.False(verdict.Healthy);
        Assert.Equal("NOTHING IS LISTENING on localhost:48884", verdict.Headline);
    }

    [Fact]
    public void A_port_that_does_not_ping_is_someone_else()
    {
        var verdict = BridgeDiagnosis.Judge(new BridgeProbe(true, 48884, "listening", true, false, null, string.Empty));
        Assert.False(verdict.Healthy);
        Assert.Contains("does not answer", verdict.Headline, StringComparison.Ordinal);
    }

    [Fact]
    public void A_busy_revit_is_told_apart_from_a_dead_bridge()
    {
        var verdict = BridgeDiagnosis.Judge(new BridgeProbe(true, 48884, "listening", true, true, false, string.Empty));
        Assert.False(verdict.Healthy);
        Assert.Contains("Revit did not answer", verdict.Headline, StringComparison.Ordinal);
    }

    [Fact]
    public void A_healthy_bridge_still_reminds_about_the_listener()
    {
        var verdict = BridgeDiagnosis.Judge(new BridgeProbe(true, 48884, "listening", true, true, true, string.Empty));
        Assert.True(verdict.Healthy);
        Assert.Contains(verdict.Advice, a => a.Contains("Bridge Listener", StringComparison.Ordinal));
    }

    [Fact]
    public void The_pyrevit_startup_record_is_read_and_a_bad_one_is_not_fatal()
    {
        var (loaded, engine, registered, _) = BridgeDiagnosis.StartupRecord("""{"loaded":"2026-01-01","engine":{"implementation":"IronPython"},"registered":true}""");
        Assert.Equal("2026-01-01", loaded);
        Assert.Equal("IronPython", engine);
        Assert.True(registered);
        Assert.Contains("not valid JSON", BridgeDiagnosis.StartupRecord("{nope").Note, StringComparison.Ordinal);
        Assert.Equal(string.Empty, BridgeDiagnosis.StartupRecord(null).Loaded);
    }

    [Fact]
    public void Ping_is_ok_only_when_it_says_so()
    {
        Assert.True(BridgeDiagnosis.PingOk("""{"ok":true}"""));
        Assert.False(BridgeDiagnosis.PingOk("""{"ok":false}"""));
        Assert.False(BridgeDiagnosis.PingOk("<html>"));
        Assert.False(BridgeDiagnosis.PingOk(null));
    }

    [Fact]
    public void The_registry_knows_every_command_the_workbook_sends()
    {
        var known = BridgeRegistry.Known();
        foreach (var name in new[] { "bridge.echo", "naming.refresh", "levels.sync", "grids.sync", "columns.sync", "beams.sync", "slabs.sync", "footings.sync", "stairs.sync" })
        {
            Assert.Contains(name, known);
            Assert.NotNull(BridgeRegistry.Get(name));
        }

        Assert.Null(BridgeRegistry.Get("nonsense"));
    }

    [Fact]
    public void Schedule_label_candidates_split_without_repeats()
    {
        Assert.Equal(["S_ScheduleMark", "ID", "Comments"], ScheduleLabels.Split("S_ScheduleMark, ID; Comments, ID"));
        Assert.Equal("PB", ScheduleLabels.Prefix("pb-230x450"));
    }
}
