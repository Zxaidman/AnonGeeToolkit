using System.Globalization;
using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using AnonGee.Core.Structural;

namespace AnonGee.Core.Bridge;

/// <summary>One finding in a result: the same five fields a workbook issue has.</summary>
/// <param name="Severity">"Error", "Warning" or "Info".</param>
/// <param name="Sheet">The sheet, or "".</param>
/// <param name="Row">The Excel row (1-based, counting the header), or null.</param>
/// <param name="Column">The column heading, or "".</param>
/// <param name="Message">One sentence.</param>
public sealed record BridgeFinding(string Severity, string Sheet, int? Row, string Column, string Message)
{
    /// <summary>A finding for a row of the sheet a command is working on.</summary>
    public static BridgeFinding Of(string severity, int? row, string message, string sheet = "") => new(severity, sheet, row, string.Empty, message);

    /// <summary>
    /// Workbook issues as findings: the one place the two vocabularies meet. The row is the
    /// spreadsheet row the user sees, so it can be typed into Excel's Name Box.
    /// </summary>
    public static IReadOnlyList<BridgeFinding> FromIssues(IEnumerable<ScheduleIssue>? issues) =>
        (issues ?? []).Select(i => new BridgeFinding(i.SeverityText, i.Sheet ?? string.Empty, i.Row, i.Column ?? string.Empty, i.Message)).ToList();
}

/// <summary>A cell a command wants written back into the workbook (1-based row and column).</summary>
/// <param name="Sheet">The sheet.</param>
/// <param name="Row">Row number.</param>
/// <param name="Column">Column number.</param>
/// <param name="Value">The text to write.</param>
public sealed record BridgeCell(string Sheet, int Row, int Column, string Value);

/// <summary>What a command handler returns: counts, findings, one sentence, and cells (rarely).</summary>
/// <param name="Summary">Counts and facts for the panel and the log.</param>
/// <param name="Findings">What was found, row by row.</param>
/// <param name="Note">One sentence, or "".</param>
/// <param name="Cells">Cells to write back into the workbook (only <c>naming.refresh</c> has any).</param>
public sealed record CommandAnswer(
    IReadOnlyDictionary<string, object?> Summary,
    IReadOnlyList<BridgeFinding> Findings,
    string Note,
    IReadOnlyList<BridgeCell> Cells)
{
    /// <summary>An answer without cells.</summary>
    public CommandAnswer(IReadOnlyDictionary<string, object?> summary, IReadOnlyList<BridgeFinding> findings, string note)
        : this(summary, findings, note, [])
    {
    }
}

/// <summary>
/// What goes back for a job. Written twice: canonical JSON, and a flat TSV for Excel, which has
/// no JSON parser and must not be given a hand-written one.
/// </summary>
/// <remarks>Ported from <c>bridge/envelope.py</c> (<c>new_result</c>, <c>as_tsv</c>).</remarks>
public sealed class BridgeResult
{
    /// <summary>The finding columns, in the order the TSV prints them.</summary>
    public static readonly IReadOnlyList<string> FindingFields = ["severity", "sheet", "row", "column", "message"];

    /// <summary>The cell columns, in the order the TSV prints them.</summary>
    public static readonly IReadOnlyList<string> CellFields = ["sheet", "row", "column", "value"];

    /// <summary>Starts the key/value block of the TSV.</summary>
    public const string TsvResultMarker = "#RESULT";

    /// <summary>Starts the findings table of the TSV.</summary>
    public const string TsvFindingsMarker = "#FINDINGS";

    /// <summary>Starts the cells table of the TSV (always written, header and all).</summary>
    public const string TsvCellsMarker = "#CELLS";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        WriteIndented = true,
        // Paths with non-ASCII user names must reach the macro as text, not \u escapes it cannot read.
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>
    /// What a character outside ASCII becomes on the way to Excel. The TSV is ASCII because a
    /// file crossing into VBA cannot declare its encoding, and a literal "?" for an em dash
    /// made a correct sentence look like a bug. Anything not listed becomes "?".
    /// </summary>
    public static readonly IReadOnlyDictionary<char, string> Transliterate = new Dictionary<char, string>
    {
        ['—'] = "-", ['–'] = "-", ['−'] = "-",
        ['‘'] = "'", ['’'] = "'", ['“'] = "\"", ['”'] = "\"",
        ['…'] = "...", ['°'] = " deg", ['²'] = "2", ['³'] = "3",
        ['×'] = "x", [' '] = " ", ['→'] = "->", ['·'] = "-",
    };

    /// <summary>Creates a result answering <paramref name="envelope"/>.</summary>
    public BridgeResult(JsonObject? envelope, string status = BridgeContract.StatusQueued)
    {
        JobId = BridgeEnvelope.Text(envelope, "jobId");
        Command = BridgeEnvelope.Text(envelope, "command");
        Status = status;
    }

    /// <summary>The job this answers.</summary>
    public string JobId { get; init; }

    /// <summary>The command that was asked for.</summary>
    public string Command { get; init; }

    /// <summary>One of the <c>Status*</c> constants of <see cref="BridgeContract"/>.</summary>
    public string Status { get; set; }

    /// <summary>When the job started (ISO 8601, local).</summary>
    public string Started { get; set; } = string.Empty;

    /// <summary>When it finished.</summary>
    public string Finished { get; set; } = string.Empty;

    /// <summary>One sentence.</summary>
    public string Note { get; set; } = string.Empty;

    /// <summary>Counts and facts.</summary>
    public IReadOnlyDictionary<string, object?> Summary { get; set; } = new Dictionary<string, object?>();

    /// <summary>What was found.</summary>
    public IReadOnlyList<BridgeFinding> Findings { get; set; } = [];

    /// <summary>Cells to write back into the workbook.</summary>
    public IReadOnlyList<BridgeCell> Cells { get; set; } = [];

    /// <summary>A job that never started, and why: the reason is the whole answer.</summary>
    public static BridgeResult Rejected(JsonObject? envelope, string note) =>
        new(envelope, BridgeContract.StatusRejected) { Note = note };

    /// <summary>A finished or failed job from a handler's answer.</summary>
    public static BridgeResult From(JsonObject? envelope, string status, CommandAnswer? answer, string started, string finished, string note = "") =>
        new(envelope, status)
        {
            Started = started,
            Finished = finished,
            Note = answer?.Note is { Length: > 0 } said ? said : note,
            Summary = answer?.Summary ?? new Dictionary<string, object?>(),
            Findings = answer?.Findings ?? [],
            Cells = answer?.Cells ?? [],
        };

    /// <summary>Now, the way the Python side stamps a result.</summary>
    public static string Timestamp(DateTime when) => when.ToString("yyyy-MM-dd'T'HH:mm:ss.ffffff", CultureInfo.InvariantCulture);

    /// <summary>The canonical JSON form (keys sorted, two-space indent).</summary>
    public string ToJson()
    {
        var summary = new JsonObject();
        foreach (var key in Summary.Keys.Order(StringComparer.Ordinal))
        {
            summary[key] = ToNode(Summary[key]);
        }

        var findings = new JsonArray();
        foreach (var finding in Findings)
        {
            findings.Add(new JsonObject
            {
                ["column"] = finding.Column,
                ["message"] = finding.Message,
                ["row"] = finding.Row is { } row ? JsonValue.Create(row) : JsonValue.Create(string.Empty),
                ["severity"] = finding.Severity,
                ["sheet"] = finding.Sheet,
            });
        }

        var cells = new JsonArray();
        foreach (var cell in Cells)
        {
            cells.Add(new JsonObject { ["column"] = cell.Column, ["row"] = cell.Row, ["sheet"] = cell.Sheet, ["value"] = cell.Value });
        }

        var root = new JsonObject
        {
            ["cells"] = cells,
            ["command"] = Command,
            ["envelope"] = BridgeContract.EnvelopeVersion,
            ["findings"] = findings,
            ["finished"] = Finished,
            ["jobId"] = JobId,
            ["note"] = Note,
            ["started"] = Started,
            ["status"] = Status,
            ["summary"] = summary,
        };
        return root.ToJsonString(JsonOptions);
    }

    /// <summary>
    /// The result as tab-separated lines for a macro: key/value first, then the findings table,
    /// then the cells table. Tabs rather than commas, because a message contains commas
    /// roughly always and tabs roughly never.
    /// </summary>
    public string ToTsv()
    {
        var lines = new List<string> { TsvResultMarker };
        foreach (var (key, value) in new[] { ("jobId", JobId), ("command", Command), ("status", Status), ("started", Started), ("finished", Finished), ("note", Note) })
        {
            lines.Add($"{key}\t{Flat(value)}");
        }

        foreach (var key in Summary.Keys.Order(StringComparer.Ordinal))
        {
            lines.Add($"{key}\t{Flat(Summary[key])}");
        }

        lines.Add(TsvFindingsMarker);
        lines.Add(string.Join('\t', FindingFields.Select(Title)));
        foreach (var finding in Findings)
        {
            lines.Add(string.Join('\t', Flat(finding.Severity), Flat(finding.Sheet), Flat(finding.Row), Flat(finding.Column), Flat(finding.Message)));
        }

        // Written unconditionally: a block that appears only sometimes is one a macro forgets.
        lines.Add(TsvCellsMarker);
        lines.Add(string.Join('\t', CellFields.Select(Title)));
        foreach (var cell in Cells)
        {
            lines.Add(string.Join('\t', Flat(cell.Sheet), Flat(cell.Row), Flat(cell.Column), Flat(cell.Value)));
        }

        return string.Join('\n', lines) + "\n";
    }

    /// <summary>
    /// One cell's worth of text: no tabs, no newlines, and nothing Excel cannot be handed as
    /// plain ASCII. Values print the way Python's <c>format</c> prints them (True, 3, 1.5).
    /// </summary>
    public static string Flat(object? value)
    {
        var text = value switch
        {
            null => string.Empty,
            bool flag => flag ? "True" : "False",
            double number => PythonFloat(number),
            float number => PythonFloat(number),
            IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
            _ => value.ToString() ?? string.Empty,
        };
        var builder = new StringBuilder(text.Length);
        foreach (var ch in text)
        {
            if (ch is '\t' or '\r' or '\n')
            {
                builder.Append(' ');
            }
            else if (Transliterate.TryGetValue(ch, out var plain))
            {
                builder.Append(plain);
            }
            else
            {
                builder.Append(ch < 128 ? ch : '?');
            }
        }

        return builder.ToString();
    }

    /// <summary>A float as Python prints it: "1200.0", "0.5".</summary>
    public static string PythonFloat(double value)
    {
        var text = value.ToString("R", CultureInfo.InvariantCulture);
        return text.Contains('.', StringComparison.Ordinal) || text.Contains('E', StringComparison.Ordinal) || double.IsNaN(value) || double.IsInfinity(value) ? text : text + ".0";
    }

    private static string Title(string field) => char.ToUpperInvariant(field[0]) + field[1..];

    /// <summary>A plain value as a JSON node that serialises without a type resolver (never <c>JsonValue.Create(object)</c>).</summary>
    internal static JsonNode? ToNode(object? value) => value switch
    {
        null => null,
        JsonNode node => node.DeepClone(),
        bool flag => JsonValue.Create(flag),
        int number => JsonValue.Create(number),
        long number => JsonValue.Create(number),
        double number => JsonValue.Create(number),
        _ => JsonValue.Create(Convert.ToString(value, CultureInfo.InvariantCulture)),
    };
}
