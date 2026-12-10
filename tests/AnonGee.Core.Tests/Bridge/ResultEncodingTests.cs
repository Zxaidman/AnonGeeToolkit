using System.Text.Json.Nodes;
using AnonGee.Core.Bridge;

namespace AnonGee.Core.Tests.Bridge;

/// <summary>Ported from tests/test_bridge.py ResultEncodingTests and AsciiAcrossTheBridgeTests.</summary>
public sealed class ResultEncodingTests
{
    private static readonly JsonObject Job = new() { ["jobId"] = "j", ["command"] = "c" };

    private static BridgeResult Result(string note, params BridgeFinding[] findings) =>
        new(Job, BridgeContract.StatusDone) { Note = note, Findings = findings };

    [Fact]
    public void Tabs_and_newlines_in_a_message_cannot_break_a_row()
    {
        var tsv = Result("ok", BridgeFinding.Of("Error", 4, "one\ttwo\nthree", "S")).ToTsv();
        var row = tsv.Split('\n').Single(l => l.StartsWith("Error", StringComparison.Ordinal));
        Assert.Equal(5, row.Split('\t').Length);
    }

    [Fact]
    public void The_cells_block_is_always_written()
    {
        var tsv = Result("ok").ToTsv();
        Assert.Contains("#RESULT\n", tsv, StringComparison.Ordinal);
        Assert.Contains("#FINDINGS\n", tsv, StringComparison.Ordinal);
        Assert.Contains("#CELLS\n", tsv, StringComparison.Ordinal);
    }

    [Fact]
    public void A_cell_is_four_fields()
    {
        var result = Result("ok");
        result.Cells = [new BridgeCell("COLUMNS", 5, 3, "C1")];
        var lines = result.ToTsv().Split('\n');
        Assert.Equal("COLUMNS\t5\t3\tC1", lines[Array.IndexOf(lines, "#CELLS") + 2]);
    }

    [Fact]
    public void An_em_dash_becomes_a_hyphen()
    {
        var tsv = Result("0 of 5 written — 5 did NOT happen").ToTsv();
        Assert.Contains("written - 5 did NOT happen", tsv, StringComparison.Ordinal);
        Assert.DoesNotContain("?", tsv, StringComparison.Ordinal);
    }

    [Fact]
    public void The_units_an_engineer_writes_survive()
    {
        var note = Result("pitch 30.5°, concrete 1.638 m³, 300×600").ToTsv().Split('\n').Single(l => l.StartsWith("note", StringComparison.Ordinal));
        Assert.Contains("30.5 deg", note, StringComparison.Ordinal);
        Assert.Contains("1.638 m3", note, StringComparison.Ordinal);
        Assert.Contains("300x600", note, StringComparison.Ordinal);
    }

    [Fact]
    public void Curly_quotes_do_not_become_question_marks()
    {
        Assert.DoesNotContain("?", Result("‘B-230x600’ and “this”").ToTsv(), StringComparison.Ordinal);
    }

    [Fact]
    public void The_whole_file_is_ascii_whatever_it_is_given()
    {
        var tsv = Result("你好 — 30°", BridgeFinding.Of("Error", 1, "café → tomorrow", "S")).ToTsv();
        Assert.All(tsv, c => Assert.True(c < 128));
    }

    [Fact]
    public void The_json_keeps_the_real_characters()
    {
        var json = Result("written — 30°").ToJson();
        Assert.Contains("written — 30°", json, StringComparison.Ordinal);
        Assert.Equal("done", JsonNode.Parse(json)!["status"]!.GetValue<string>());
    }

    [Fact]
    public void Values_print_as_python_prints_them()
    {
        Assert.Equal("True", BridgeResult.Flat(true));
        Assert.Equal("3", BridgeResult.Flat(3));
        Assert.Equal("1.5", BridgeResult.Flat(1.5));
        Assert.Equal(string.Empty, BridgeResult.Flat(null));
    }

    [Fact]
    public void A_rejected_job_says_why()
    {
        var result = BridgeResult.Rejected(Job, "the job names no command");
        Assert.Equal(BridgeContract.StatusRejected, result.Status);
        Assert.Contains("note\tthe job names no command", result.ToTsv(), StringComparison.Ordinal);
    }

    [Fact]
    public void A_handlers_note_wins_over_the_default()
    {
        var answer = new CommandAnswer(new Dictionary<string, object?> { ["placed"] = 2 }, [], "2 columns written");
        var result = BridgeResult.From(Job, BridgeContract.StatusDone, answer, "a", "b", "fallback");
        Assert.Equal("2 columns written", result.Note);
        Assert.Contains("placed\t2", result.ToTsv(), StringComparison.Ordinal);
    }
}
