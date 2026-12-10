using System.Globalization;
using System.Text;

namespace AnonGee.Core.Structural;

/// <summary>One NAMING pattern key: what it may use, its default, what it names.</summary>
/// <param name="Fields">The fields the pattern may use.</param>
/// <param name="Default">The default pattern.</param>
/// <param name="Names">What it names, for a reader.</param>
public sealed record NamingPattern(IReadOnlyList<string> Fields, string Default, string Names);

/// <summary>
/// Type names as patterns written in the workbook's NAMING sheet (<c>{b} X {h}</c>) rather
/// than in code. Pure. A bad pattern never stops a run: it is reported and the default used.
/// Ported from <c>rc_automation/naming_sheet.py</c>; patterns use Python's
/// <c>str.format</c> syntax with named fields (<c>{b}</c>, <c>{b:.0f}</c>, <c>{{</c>).
/// </summary>
public static class NamingPatterns
{
    /// <summary>Sheet name.</summary>
    public const string Sheet = "NAMING";

    /// <summary>The fields every mark pattern may use.</summary>
    public static readonly IReadOnlyList<string> MarkFields = ["prefix", "n", "level", "grid"];

    /// <summary>Every key the sheet understands.</summary>
    public static readonly IReadOnlyDictionary<string, NamingPattern> Patterns = new Dictionary<string, NamingPattern>(StringComparer.Ordinal)
    {
        ["column"] = new(["b", "h"], "{b} X {h}", "a rectangular column type"),
        ["beam"] = new(["b", "h"], "{b} X {h}", "a rectangular beam type"),
        ["footing"] = new(["l", "w", "t"], "{l} x {w} x {t}mm", "a pad footing type"),
        ["slab"] = new(["t"], "{t}mm thk", "a floor or foundation slab type"),
        ["stair"] = new(["w", "t"], "{w} X {t}", "a stair waist and its landing"),
        ["column_mark"] = new(MarkFields, "{prefix}{n}", "a column's schedule mark"),
        ["footing_mark"] = new(MarkFields, "{prefix}{n}", "a footing's schedule mark"),
        ["beam_mark"] = new(MarkFields, "{prefix}{n}", "a beam's schedule mark"),
    };

    /// <summary>Which keys a command reads. All of them.</summary>
    public static readonly IReadOnlyList<string> Wired = ["column", "beam", "footing", "slab", "stair", "column_mark", "beam_mark", "footing_mark"];

    private static readonly HashSet<string> TextFields = new(StringComparer.Ordinal) { "level", "grid", "name", "label", "prefix" };

    private static readonly Dictionary<string, object> Sample = new(StringComparer.Ordinal)
    {
        ["b"] = 300, ["h"] = 600, ["l"] = 2400, ["w"] = 2400, ["t"] = 150, ["n"] = 1,
        ["level"] = "01", ["grid"] = "1", ["prefix"] = "B",
    };

    private static readonly Dictionary<string, Dictionary<string, object>> SampleByKey = new(StringComparer.Ordinal)
    {
        ["stair"] = new(StringComparer.Ordinal) { ["w"] = 1200, ["t"] = 150 },
        ["column_mark"] = new(StringComparer.Ordinal) { ["prefix"] = "C" },
        ["footing_mark"] = new(StringComparer.Ordinal) { ["prefix"] = "F" },
        ["beam_mark"] = new(StringComparer.Ordinal) { ["prefix"] = "PB" },
    };

    /// <summary>The convention with nothing overridden.</summary>
    public static Dictionary<string, string> Defaults() =>
        Patterns.ToDictionary(p => p.Key, p => p.Value.Default, StringComparer.Ordinal);

    /// <summary>
    /// Reads a NAMING sheet. Absent, empty or headerless gives the defaults and says nothing.
    /// </summary>
    public static (IReadOnlyDictionary<string, string> Patterns, IReadOnlyList<ScheduleIssue> Issues) Parse(
        IReadOnlyList<IReadOnlyList<string>>? grid, string sheet = Sheet)
    {
        var found = Defaults();
        var issues = new List<ScheduleIssue>();
        var rows = grid ?? [];
        if (rows.Count == 0)
        {
            return (found, issues);
        }

        int? headerAt = null;
        int? keyAt = null;
        int? patternAt = null;
        for (var index = 0; index < rows.Count; index++)
        {
            for (var column = 0; column < rows[index].Count; column++)
            {
                var cell = ScheduleText.Fold(rows[index][column]);
                if (cell is "element" or "key" or "what")
                {
                    keyAt = column;
                }
                else if (cell is "pattern" or "template" or "format" or "name")
                {
                    patternAt = column;
                }
            }

            if (keyAt is not null && patternAt is not null)
            {
                headerAt = index;
                break;
            }
        }

        if (headerAt is null)
        {
            return (found, issues);
        }

        var byFolded = Patterns.Keys.ToDictionary(ScheduleText.Fold, k => k, StringComparer.Ordinal);
        for (var offset = 0; offset < rows.Count - headerAt.Value - 1; offset++)
        {
            var raw = rows[headerAt.Value + 1 + offset];
            var rowNumber = headerAt.Value + offset + 2;
            var rawKey = SheetValues.Cell(raw, keyAt!.Value) ?? string.Empty;
            var cell = ScheduleText.Fold(rawKey);
            var pattern = (SheetValues.Cell(raw, patternAt!.Value) ?? string.Empty).Trim();
            if (cell.Length == 0 || pattern.Length == 0)
            {
                continue;
            }

            if (!byFolded.TryGetValue(cell, out var key))
            {
                issues.Add(ScheduleIssue.Warning(
                    $"'{rawKey}' is not a name this understands. It knows: {string.Join(", ", Patterns.Keys.OrderBy(k => k, StringComparer.Ordinal))}.",
                    sheet, rowNumber, "Element"));
                continue;
            }

            var problem = Check(key, pattern);
            if (problem is not null)
            {
                issues.Add(ScheduleIssue.Warning(
                    $"{key}: {problem}. Using '{Patterns[key].Default}' instead — a naming preference should not stop a run.",
                    sheet, rowNumber, "Pattern"));
                continue;
            }

            found[key] = pattern;
            if (!Wired.Contains(key) && pattern != Patterns[key].Default)
            {
                issues.Add(ScheduleIssue.Info(
                    $"{key} is recorded but nothing reads it yet — a placement sheet carries its own Mark column and that is what is written. The pattern is kept and will apply when marks are generated rather than typed.",
                    sheet, rowNumber, "Pattern"));
            }
        }

        return (found, issues);
    }

    /// <summary>Null when <paramref name="pattern"/> is usable for <paramref name="key"/>, else why not.</summary>
    public static string? Check(string key, string pattern)
    {
        if (!Patterns.TryGetValue(key, out var spec))
        {
            return "not a name this understands";
        }

        var sample = spec.Fields.ToDictionary<string, string, object?>(f => f, f => TextFields.Contains(f) ? f : 100, StringComparer.Ordinal);
        var (text, error) = Format(pattern, sample);
        if (error is not null)
        {
            return $"{error} — this one takes {string.Join(", ", spec.Fields.Select(f => "{" + f + "}"))}";
        }

        return text!.Trim().Length == 0 ? "gives an empty name" : null;
    }

    /// <summary>
    /// The name <paramref name="key"/> gives for these values, falling back to the default
    /// pattern rather than throwing. Whole doubles print as integers (600.0 reads 600).
    /// </summary>
    public static string Render(IReadOnlyDictionary<string, string>? patterns, string key, IReadOnlyDictionary<string, object?> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        var fallback = Patterns[key].Default;
        var pattern = patterns is not null && patterns.TryGetValue(key, out var p) && !string.IsNullOrEmpty(p) ? p : fallback;
        var shown = values.ToDictionary(v => v.Key, v => v.Value is double d && Math.Abs(d - Math.Round(d)) < 1e-6 ? (object?)(long)Math.Round(d) : v.Value, StringComparer.Ordinal);
        foreach (var candidate in new[] { pattern, fallback })
        {
            var (text, error) = Format(candidate, shown);
            if (error is null && text!.Trim().Length > 0)
            {
                return text.Trim();
            }
        }

        return string.Empty;
    }

    /// <summary>What a pattern produces for a sample, so a sheet can show it.</summary>
    public static string Example(IReadOnlyDictionary<string, string>? patterns, string key)
    {
        var special = SampleByKey.GetValueOrDefault(key);
        var sample = Patterns[key].Fields.ToDictionary(
            f => f,
            f => special is not null && special.TryGetValue(f, out var s) ? s : Sample.GetValueOrDefault(f, 100),
            StringComparer.Ordinal);
        return Render(patterns, key, sample!);
    }

    /// <summary>
    /// Python <c>str.format</c> with named fields only: <c>{name}</c>, <c>{name:spec}</c>,
    /// <c>{{</c> and <c>}}</c>. Returns the text, or the error Python would have raised.
    /// </summary>
    internal static (string? Text, string? Error) Format(string pattern, IReadOnlyDictionary<string, object?> values)
    {
        var output = new StringBuilder();
        for (var i = 0; i < pattern.Length; i++)
        {
            var ch = pattern[i];
            if (ch == '{')
            {
                if (i + 1 < pattern.Length && pattern[i + 1] == '{')
                {
                    output.Append('{');
                    i++;
                    continue;
                }

                var close = pattern.IndexOf('}', i + 1);
                if (close < 0)
                {
                    return (null, "expected '}' before end of string");
                }

                var field = pattern[(i + 1)..close];
                var spec = string.Empty;
                var colon = field.IndexOf(':', StringComparison.Ordinal);
                if (colon >= 0)
                {
                    spec = field[(colon + 1)..];
                    field = field[..colon];
                }

                var bang = field.IndexOf('!', StringComparison.Ordinal);
                if (bang >= 0)
                {
                    field = field[..bang];
                }

                if (field.Length == 0 || field.All(char.IsDigit))
                {
                    return (null, $"Replacement index {(field.Length == 0 ? "0" : field)} out of range for positional args tuple");
                }

                if (!values.TryGetValue(field, out var value))
                {
                    return (null, $"'{field}'");
                }

                var (formatted, error) = FormatValue(value, spec);
                if (error is not null)
                {
                    return (null, error);
                }

                output.Append(formatted);
                i = close;
                continue;
            }

            if (ch == '}')
            {
                if (i + 1 < pattern.Length && pattern[i + 1] == '}')
                {
                    output.Append('}');
                    i++;
                    continue;
                }

                return (null, "Single '}' encountered in format string");
            }

            output.Append(ch);
        }

        return (output.ToString(), null);
    }

    private static (string? Text, string? Error) FormatValue(object? value, string spec)
    {
        var number = value switch
        {
            int i => (double?)i,
            long l => l,
            double d => d,
            float f => f,
            decimal m => (double)m,
            _ => null,
        };
        if (spec.Length == 0)
        {
            return value switch
            {
                null => ("None", null),
                double d => (d.ToString("R", CultureInfo.InvariantCulture) is var r && !r.Contains('.', StringComparison.Ordinal) && !r.Contains('E', StringComparison.Ordinal) ? r + ".0" : r, null),
                IFormattable f => (f.ToString(null, CultureInfo.InvariantCulture), null),
                _ => (value.ToString(), null),
            };
        }

        if (number is null)
        {
            return (null, $"Unknown format code '{spec[^1]}' for object of type 'str'");
        }

        var type = spec[^1];
        var precisionText = spec.Contains('.', StringComparison.Ordinal) ? spec[(spec.IndexOf('.', StringComparison.Ordinal) + 1)..^1] : string.Empty;
        var precision = int.TryParse(precisionText, NumberStyles.Integer, CultureInfo.InvariantCulture, out var p) ? p : 6;
        return type switch
        {
            'f' or 'F' => (number.Value.ToString("F" + precision.ToString(CultureInfo.InvariantCulture), CultureInfo.InvariantCulture), null),
            'd' when number.Value == Math.Floor(number.Value) && value is not double => (((long)number.Value).ToString(CultureInfo.InvariantCulture), null),
            'g' or 'G' => (ScheduleText.G(number.Value), null),
            _ => (null, $"Unknown format code '{type}' for object of type '{(value is double ? "float" : "int")}'"),
        };
    }
}
