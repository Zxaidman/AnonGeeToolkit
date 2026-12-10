using System.Globalization;
using System.Text;

namespace AnonGee.Core.Results;

/// <summary>
/// What a tool did, in a shape every result dialog can show: a headline, counted
/// outcomes, free-form detail lines and the individual failures.
/// </summary>
/// <remarks>
/// Built up while a tool runs (not thread-safe: tools build it on one thread), then
/// handed to the dialog service. <see cref="ToText"/> gives the same content as plain
/// text for the log and for copying to the clipboard.
/// </remarks>
public sealed class RunReport
{
    private readonly List<(string Label, string Value)> _facts = [];
    private readonly List<string> _details = [];
    private readonly List<string> _failures = [];

    /// <summary>Creates an empty report.</summary>
    /// <param name="title">Tool name, used as the dialog title.</param>
    public RunReport(string title)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        Title = title;
    }

    /// <summary>Dialog title (the tool name).</summary>
    public string Title { get; }

    /// <summary>One-sentence outcome, for example "Unjoined 42 of 45 pairs.".</summary>
    public string Headline { get; set; } = string.Empty;

    /// <summary>How the run ended, which decides the dialog's accent colour.</summary>
    public RunOutcome Outcome { get; set; } = RunOutcome.Success;

    /// <summary>Label/value pairs shown as a small table ("Categories", "3").</summary>
    public IReadOnlyList<(string Label, string Value)> Facts => _facts;

    /// <summary>Extra lines shown under the table.</summary>
    public IReadOnlyList<string> Details => _details;

    /// <summary>Every failure recorded (the dialog may show only the first few).</summary>
    public IReadOnlyList<string> Failures => _failures;

    /// <summary>Adds a fact row.</summary>
    public RunReport Fact(string label, string value)
    {
        _facts.Add((label, value));
        return this;
    }

    /// <summary>Adds a numeric fact row, formatted with thousands separators.</summary>
    public RunReport Fact(string label, int value) => Fact(label, value.ToString("N0", CultureInfo.CurrentCulture));

    /// <summary>Adds a fact row with an elapsed time in seconds.</summary>
    public RunReport Fact(string label, TimeSpan elapsed) =>
        Fact(label, elapsed.TotalSeconds.ToString("0.0 's'", CultureInfo.CurrentCulture));

    /// <summary>Adds a detail line.</summary>
    public RunReport Detail(string line)
    {
        _details.Add(line);
        return this;
    }

    /// <summary>Records a failure. A report with failures is at least <see cref="RunOutcome.Partial"/>.</summary>
    public RunReport Failure(string line)
    {
        _failures.Add(line);
        if (Outcome == RunOutcome.Success)
        {
            Outcome = RunOutcome.Partial;
        }

        return this;
    }

    /// <summary>Plain-text form: headline, facts, details, then up to <paramref name="maxFailures"/> failures.</summary>
    public string ToText(int maxFailures = 50)
    {
        var text = new StringBuilder();
        if (Headline.Length > 0)
        {
            text.AppendLine(Headline);
        }

        if (_facts.Count > 0)
        {
            text.AppendLine();
            var width = _facts.Max(f => f.Label.Length);
            foreach (var (label, value) in _facts)
            {
                text.Append("  ").Append(label.PadRight(width)).Append("  ").AppendLine(value);
            }
        }

        if (_details.Count > 0)
        {
            text.AppendLine();
            foreach (var line in _details)
            {
                text.AppendLine(line);
            }
        }

        if (_failures.Count > 0)
        {
            text.AppendLine().Append("Failures (").Append(_failures.Count.ToString(CultureInfo.CurrentCulture)).AppendLine("):");
            foreach (var line in _failures.Take(maxFailures))
            {
                text.Append("  • ").AppendLine(line);
            }

            if (_failures.Count > maxFailures)
            {
                text.Append("  … and ").Append((_failures.Count - maxFailures).ToString(CultureInfo.CurrentCulture)).AppendLine(" more.");
            }
        }

        return text.ToString().TrimEnd();
    }
}

/// <summary>How a run ended.</summary>
public enum RunOutcome
{
    /// <summary>Everything asked for was done.</summary>
    Success,

    /// <summary>Some items were done and some failed or were skipped.</summary>
    Partial,

    /// <summary>Nothing was done.</summary>
    Failed,

    /// <summary>There was nothing to do, which is not an error ("no joins found").</summary>
    NothingToDo,
}
