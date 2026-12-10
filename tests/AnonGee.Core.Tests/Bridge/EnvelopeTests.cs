using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;

namespace AnonGee.Core.Tests.Bridge;

/// <summary>Ported from tests/test_bridge.py EnvelopeTests: what a job must carry, and what it defaults to.</summary>
public sealed class EnvelopeTests
{
    [Fact]
    public void A_new_job_is_usable()
    {
        var job = BridgeEnvelope.NewJob("columns.sync", "W.xlsm", "COLUMNS", id: BridgeEnvelope.JobId("20260822-140311", 7));
        Assert.Empty(BridgeEnvelope.Problems(job));
        Assert.Equal("20260822-140311-0007", BridgeEnvelope.Text(job, "jobId"));
    }

    [Fact]
    public void Dry_run_is_the_default()
    {
        var job = BridgeEnvelope.NewJob("columns.sync", id: "j");
        Assert.True(BridgeEnvelope.OptionIsTrue(job, "dryRun"));
        Assert.True(BridgeEnvelope.OptionIsTrue(new JsonObject { ["jobId"] = "j" }, "dryRun"));
    }

    [Fact]
    public void A_workbook_can_switch_dry_run_off()
    {
        var job = BridgeEnvelope.NewJob("columns.sync", id: "j", options: new Dictionary<string, object?> { ["dryRun"] = false });
        Assert.False(BridgeEnvelope.OptionIsTrue(job, "dryRun"));
    }

    [Fact]
    public void Every_problem_is_a_sentence()
    {
        var problems = BridgeEnvelope.Problems(new JsonObject { ["options"] = 3 });
        Assert.Equal(4, problems.Count);
        Assert.Contains(problems, p => p.Contains("envelope version", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("no command", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("no id", StringComparison.Ordinal));
        Assert.Contains(problems, p => p.Contains("options", StringComparison.Ordinal));
    }

    [Fact]
    public void A_minor_version_difference_is_accepted_and_a_major_one_is_not()
    {
        var job = BridgeEnvelope.NewJob("echo", id: "j");
        job["envelope"] = "1.7";
        Assert.Empty(BridgeEnvelope.Problems(job));
        job["envelope"] = "2.0";
        Assert.Single(BridgeEnvelope.Problems(job));
    }

    [Fact]
    public void Something_that_is_not_an_object_is_refused()
    {
        Assert.Equal(["the job is not an object"], BridgeEnvelope.Problems(new JsonArray()));
    }

    [Fact]
    public void Truthiness_follows_python()
    {
        Assert.False(BridgeEnvelope.Truthy(null));
        Assert.False(BridgeEnvelope.Truthy(JsonValue.Create(0)));
        Assert.False(BridgeEnvelope.Truthy(JsonValue.Create(string.Empty)));
        Assert.False(BridgeEnvelope.Truthy(new JsonObject()));
        Assert.True(BridgeEnvelope.Truthy(JsonValue.Create("no")));
        Assert.True(BridgeEnvelope.Truthy(JsonValue.Create(2.5)));
    }

    [Fact]
    public void Plain_values_come_back_as_python_would_hold_them()
    {
        Assert.Equal(true, BridgeEnvelope.Plain(JsonValue.Create(true)));
        Assert.Equal("x", BridgeEnvelope.Plain(JsonValue.Create("x")));
        Assert.Equal(3L, BridgeEnvelope.Plain(JsonNode.Parse("3")));
        Assert.Equal(1.5, BridgeEnvelope.Plain(JsonNode.Parse("1.5")));
        Assert.Equal("[1]", BridgeEnvelope.Plain(JsonNode.Parse("[1]")));
        Assert.Null(BridgeEnvelope.Plain(null));
    }

    [Fact]
    public void Text_prints_numbers_as_json_does()
    {
        var job = new JsonObject { ["jobId"] = 12 };
        Assert.Equal("12", BridgeEnvelope.Text(job, "jobId"));
        Assert.Equal(string.Empty, BridgeEnvelope.Text(job, "missing"));
    }
}
