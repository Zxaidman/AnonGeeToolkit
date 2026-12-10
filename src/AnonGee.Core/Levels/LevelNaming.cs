using System.Globalization;
using System.Text;

namespace AnonGee.Core.Levels;

/// <summary>How <see cref="LevelNaming.ApplyAffixes"/> changes the case of a whole name.</summary>
public enum NameCase
{
    /// <summary>Leave the case as it is.</summary>
    Keep,

    /// <summary>UPPERCASE.</summary>
    Upper,

    /// <summary>lowercase.</summary>
    Lower,

    /// <summary>Title Case (every word capitalised, Python <c>str.title</c> rules).</summary>
    Title,
}

/// <summary>
/// Level naming: learn the model's own convention, render a template, and keep names valid and unique.
/// </summary>
/// <remarks>
/// Ported from AutoLevel's <c>naming.py</c>. An office template arrives with levels already named
/// the way that office names levels (<c>02 2ND FLOOR LVL.</c>, <c>L03 - Third Floor</c>,
/// <c>Level 4</c>). A tool that appends <c>Level 12</c> to that stack makes a mess someone has to
/// clean up, so <see cref="LearnConvention"/> reads the names that are there, works out the
/// pattern including how the index is spelled, and continues it. When there is no pattern, or the
/// user would rather say it, <see cref="RenderTemplate"/> covers the rest.
/// </remarks>
public static class LevelNaming
{
    /// <summary>
    /// Characters Revit refuses in any element name. <c>Element.Name</c> throws "Name cannot
    /// include prohibited characters"; worth knowing before Apply rather than after.
    /// </summary>
    public const string Prohibited = "\\:{}[]|;<>?`~";

    /// <summary>One-line help for the template tokens, for tooltips.</summary>
    public const string TemplateHelp =
        "{n} 1 · {nn} 01 · {nnn} 001 · {ordinal} 1st · {ORDINAL} 1ST · "
        + "{Word} First · {roman} I · {elev_m} 3.500 · {elev_mm} 3500 · {label} · "
        + "offset any index token: {n+1} {nn-1} {ORDINAL+2}";

    internal static readonly string[] OrdinalWords =
    [
        "ZEROTH", "FIRST", "SECOND", "THIRD", "FOURTH", "FIFTH", "SIXTH",
        "SEVENTH", "EIGHTH", "NINTH", "TENTH", "ELEVENTH", "TWELFTH",
        "THIRTEENTH", "FOURTEENTH", "FIFTEENTH", "SIXTEENTH", "SEVENTEENTH",
        "EIGHTEENTH", "NINETEENTH", "TWENTIETH",
    ];

    private static readonly (int Value, string Glyph)[] RomanPairs =
    [
        (1000, "M"), (900, "CM"), (500, "D"), (400, "CD"), (100, "C"), (90, "XC"),
        (50, "L"), (40, "XL"), (10, "X"), (9, "IX"), (5, "V"), (4, "IV"), (1, "I"),
    ];

    // ── index spellings ──────────────────────────────────────────────

    /// <summary>ST / ND / RD / TH, with the 11–13 exception English needs.</summary>
    public static string OrdinalSuffix(int index)
    {
        var hundreds = PyMod(index, 100);
        if (hundreds is >= 10 and <= 20)
        {
            return "TH";
        }

        return PyMod(index, 10) switch
        {
            1 => "ST",
            2 => "ND",
            3 => "RD",
            _ => "TH",
        };
    }

    /// <summary>Roman numerals for 1–3999; other values as plain digits.</summary>
    public static string ToRoman(int index)
    {
        if (index is <= 0 or > 3999)
        {
            return index.ToString(CultureInfo.InvariantCulture);
        }

        var output = new StringBuilder();
        var remainder = index;
        foreach (var (value, glyph) in RomanPairs)
        {
            while (remainder >= value)
            {
                output.Append(glyph);
                remainder -= value;
            }
        }

        return output.ToString();
    }

    /// <summary>The value of a Roman numeral, or null when it is not one.</summary>
    public static int? FromRoman(string? token)
    {
        if (string.IsNullOrEmpty(token))
        {
            return null;
        }

        var total = 0;
        var previous = 0;
        for (var i = token.Length - 1; i >= 0; i--)
        {
            var value = RomanValue(char.ToUpperInvariant(token[i]));
            if (value == 0)
            {
                return null;
            }

            if (value < previous)
            {
                total -= value;
            }
            else
            {
                total += value;
                previous = value;
            }
        }

        return total > 0 ? total : null;
    }

    // ── the learned convention ───────────────────────────────────────

    /// <summary>
    /// Infers the naming pattern from existing level names, lowest level first.
    /// </summary>
    /// <remarks>
    /// The names must agree on their word count and on at least one word that counts up. Two
    /// levels called <c>Level 1</c> and <c>Level 2</c> are a convention; <c>Ground</c> and
    /// <c>Roof</c> are not, and saying so is the honest answer. Names with an odd word count
    /// (a lone "Site") are left out rather than breaking the majority pattern.
    /// </remarks>
    /// <returns>The convention, or null when there is none.</returns>
    public static NamingConvention? LearnConvention(IEnumerable<string?>? names)
    {
        var cleaned = (names ?? []).Where(n => !string.IsNullOrWhiteSpace(n)).Select(n => n!.Trim()).ToList();
        if (cleaned.Count < 2)
        {
            return null;
        }

        var split = cleaned.Select(SplitWords).ToList();

        // The most common word count wins; on a tie, the longer one.
        var bestCount = split
            .GroupBy(t => t.Length)
            .OrderByDescending(g => g.Count())
            .ThenByDescending(g => g.Key)
            .First()
            .Key;
        var group = split.Where(t => t.Length == bestCount).ToList();
        if (group.Count < 2)
        {
            return null;
        }

        var literals = new string?[bestCount];
        var varying = new List<(int Position, List<string> Column)>();
        for (var position = 0; position < bestCount; position++)
        {
            var column = group.Select(t => t[position]).ToList();
            if (column.All(v => v == column[0]))
            {
                literals[position] = column[0];
            }
            else
            {
                varying.Add((position, column));
            }
        }

        if (varying.Count == 0)
        {
            return null;
        }

        // Each varying column must count up in step, and all of them must agree on the same
        // step and the same final index.
        var resolved = new List<(int Position, List<int> Values, IndexFormat Format)>();
        foreach (var (position, column) in varying)
        {
            var reading = ResolveColumn(column);
            if (reading is null)
            {
                return null;
            }

            resolved.Add((position, reading.Value.Values, reading.Value.Format));
        }

        var steps = resolved.Select(r => r.Values[1] - r.Values[0]).Distinct().ToList();
        var finals = resolved.Select(r => r.Values[^1]).Distinct().ToList();
        if (steps.Count != 1 || finals.Count != 1 || steps[0] == 0)
        {
            return null;
        }

        var slots = resolved.ToDictionary(r => r.Position, r => r.Format);
        return new NamingConvention(literals, slots, finals[0], cleaned[^1], steps[0]);
    }

    // ── the template language ────────────────────────────────────────

    /// <summary>
    /// Fills a user template. Unknown <c>{tokens}</c> are left exactly as typed.
    /// </summary>
    /// <remarks>
    /// Tokens: <c>{n}</c> 1, <c>{nn}</c> 01, <c>{nnn}</c> 001, <c>{ordinal}</c> 1st,
    /// <c>{Ordinal}</c>/<c>{ORDINAL}</c> 1ST, <c>{word}</c>/<c>{Word}</c>/<c>{WORD}</c> first,
    /// <c>{roman}</c> I, <c>{elev_m}</c> 3.500, <c>{elev_mm}</c> 3500, <c>{label}</c>.
    /// Index tokens accept an offset, so one template can number two things that run out of
    /// step: <c>{nn} {ORDINAL+1} FLOOR</c> gives <c>01 2ND FLOOR</c> when the ground floor is 00.
    /// </remarks>
    public static string RenderTemplate(string? template, int index, double? elevationMm = null, string? label = "")
    {
        if (string.IsNullOrEmpty(template))
        {
            return string.Empty;
        }

        var output = new StringBuilder();
        var i = 0;
        var n = template.Length;
        while (i < n)
        {
            var ch = template[i];
            if (ch != '{')
            {
                output.Append(ch);
                i++;
                continue;
            }

            var close = template.IndexOf('}', i);
            if (close < 0)
            {
                output.Append(template, i, n - i);
                break;
            }

            var token = template[i..(close + 1)];
            string? replacement = null;
            if (SplitOffset(token[1..^1]) is { } split)
            {
                replacement = TemplateValue("{" + split.Base + "}", index + split.Offset, elevationMm, label);
            }

            output.Append(replacement ?? token);
            i = close + 1;
        }

        return output.ToString().Trim();
    }

    // ── validity and uniqueness ──────────────────────────────────────

    /// <summary>The prohibited characters in <paramref name="name"/>, in order of appearance, once each.</summary>
    public static IReadOnlyList<char> BadCharacters(string? name)
    {
        var found = new List<char>();
        foreach (var ch in name ?? string.Empty)
        {
            if (Prohibited.Contains(ch, StringComparison.Ordinal) && !found.Contains(ch))
            {
                found.Add(ch);
            }
        }

        return found;
    }

    /// <summary>Would Revit accept this as an element name?</summary>
    /// <returns>True and an empty message, or false and the reason.</returns>
    public static (bool Ok, string Message) IsValidName(string? name)
    {
        var text = (name ?? string.Empty).Trim();
        if (text.Length == 0)
        {
            return (false, "A level needs a name.");
        }

        var bad = BadCharacters(text);
        return bad.Count > 0 ? (false, DescribeBad(bad)) : (true, string.Empty);
    }

    /// <summary>"Revit won't accept "{" "}" in a name."</summary>
    public static string DescribeBad(IReadOnlyList<char> bad) =>
        "Revit won't accept " + string.Join(' ', (bad ?? []).Select(c => $"\"{c}\"")) + " in a name.";

    /// <summary>
    /// Strips the characters Revit refuses and collapses whitespace.
    /// </summary>
    /// <remarks>
    /// Used where names arrive from outside (drawing text, a DXF, a paste box) so a stray brace on
    /// a sheet cannot become a name that fails at Apply. Names the user types are validated
    /// instead of silently rewritten.
    /// </remarks>
    public static string SanitizeName(string? name, string replacement = "")
    {
        var cleaned = new StringBuilder();
        foreach (var ch in name ?? string.Empty)
        {
            if (Prohibited.Contains(ch, StringComparison.Ordinal))
            {
                cleaned.Append(replacement);
            }
            else
            {
                cleaned.Append(ch);
            }
        }

        return string.Join(' ', SplitWords(cleaned.ToString()));
    }

    /// <summary>
    /// A name not already in <paramref name="taken"/> (case-insensitive): <c>Level 1</c>, else
    /// <c>Level 1 (2)</c>, <c>Level 1 (3)</c>, ... Level names must be unique in a document.
    /// </summary>
    public static string UniqueName(string? baseName, IEnumerable<string?>? taken, string separator = " ")
    {
        var name = (baseName ?? string.Empty).Trim();
        if (name.Length == 0)
        {
            name = "Level";
        }

        var lowered = new HashSet<string>((taken ?? []).Select(t => (t ?? string.Empty).Trim().ToLowerInvariant()), StringComparer.Ordinal);
        if (!lowered.Contains(name.ToLowerInvariant()))
        {
            return name;
        }

        for (var counter = 2; ; counter++)
        {
            var candidate = string.Create(CultureInfo.InvariantCulture, $"{name}{separator}({counter})");
            if (!lowered.Contains(candidate.ToLowerInvariant()))
            {
                return candidate;
            }
        }
    }

    /// <summary>Batch-rename primitive: find-replace (exact case), then prefix/suffix, then case.</summary>
    public static string ApplyAffixes(string? name, string? prefix = "", string? suffix = "", string? find = "", string? replace = "", NameCase caseMode = NameCase.Keep)
    {
        var text = name ?? string.Empty;
        if (!string.IsNullOrEmpty(find))
        {
            text = text.Replace(find, replace ?? string.Empty, StringComparison.Ordinal);
        }

        text = (prefix ?? string.Empty) + text + (suffix ?? string.Empty);
        text = caseMode switch
        {
            NameCase.Upper => text.ToUpperInvariant(),
            NameCase.Lower => text.ToLowerInvariant(),
            NameCase.Title => PyText.Title(text),
            _ => text,
        };
        return text.Trim();
    }

    // ── internals ────────────────────────────────────────────────────

    internal static string[] SplitWords(string text) => text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);

    /// <summary>Peels non-alphanumeric edges off a token: <c>(02.,</c> gives (, 02, .,</summary>
    internal static (string Prefix, string Body, string Suffix) SplitAffixes(string token)
    {
        var start = 0;
        var end = token.Length;
        while (start < end && !char.IsLetterOrDigit(token[start]))
        {
            start++;
        }

        while (end > start && !char.IsLetterOrDigit(token[end - 1]))
        {
            end--;
        }

        return (token[..start], token[start..end], token[end..]);
    }

    /// <summary>Python's modulo: the result has the sign of the divisor.</summary>
    private static int PyMod(int value, int divisor) => ((value % divisor) + divisor) % divisor;

    private static int RomanValue(char ch) => ch switch
    {
        'I' => 1,
        'V' => 5,
        'X' => 10,
        'L' => 50,
        'C' => 100,
        'D' => 500,
        'M' => 1000,
        _ => 0,
    };

    /// <summary>Every way <paramref name="token"/> can be read as an index (at most one).</summary>
    private static (int Value, IndexFormat Format)? DecodeToken(string token)
    {
        var (prefix, body, suffix) = SplitAffixes(token);
        if (body.Length == 0)
        {
            return null;
        }

        var upper = body.ToUpperInvariant();
        if (body.All(IsAsciiDigit))
        {
            if (!int.TryParse(body, NumberStyles.None, CultureInfo.InvariantCulture, out var plain))
            {
                return null;
            }

            return body.Length > 1 && body[0] == '0'
                ? (plain, new IndexFormat(IndexKind.Padded, body.Length, NameCase.Upper, prefix, suffix))
                : (plain, new IndexFormat(IndexKind.Plain, 0, NameCase.Upper, prefix, suffix));
        }

        // 2ND / 12th
        var digitCount = 0;
        while (digitCount < body.Length && IsAsciiDigit(body[digitCount]))
        {
            digitCount++;
        }

        if (digitCount > 0 && upper[digitCount..] is "ST" or "ND" or "RD" or "TH"
            && int.TryParse(body[..digitCount], NumberStyles.None, CultureInfo.InvariantCulture, out var ordinal)
            && upper[digitCount..] == OrdinalSuffix(ordinal))
        {
            return (ordinal, new IndexFormat(IndexKind.Ordinal, 0, CaseOf(body), prefix, suffix));
        }

        var wordIndex = Array.IndexOf(OrdinalWords, upper);
        if (wordIndex >= 0)
        {
            return (wordIndex, new IndexFormat(IndexKind.Word, 0, CaseOf(body), prefix, suffix));
        }

        // A letter glued to the number: L01, FL02, B1. The letters belong to the literal part of
        // the name; only the digits count up.
        var tail = body.Length;
        while (tail > 0 && IsAsciiDigit(body[tail - 1]))
        {
            tail--;
        }

        var head = body[..tail];
        var digitRun = body[tail..];
        if (digitRun.Length > 0 && head.Length > 0 && head.All(char.IsLetter)
            && int.TryParse(digitRun, NumberStyles.None, CultureInfo.InvariantCulture, out var glued))
        {
            var kind = digitRun.Length > 1 && digitRun[0] == '0' ? IndexKind.Padded : IndexKind.Plain;
            return (glued, new IndexFormat(kind, digitRun.Length, NameCase.Upper, prefix + head, suffix));
        }

        if (FromRoman(body) is { } roman && body.All(c => RomanValue(char.ToUpperInvariant(c)) > 0))
        {
            return (roman, new IndexFormat(IndexKind.Roman, 0, CaseOf(body), prefix, suffix));
        }

        return null;
    }

    /// <summary>Reads a varying token column as one index spelling, or null.</summary>
    private static (List<int> Values, IndexFormat Format)? ResolveColumn(List<string> column)
    {
        var readings = column.Select(DecodeToken).ToList();
        if (readings.Any(r => r is null))
        {
            return null;
        }

        var first = readings[0]!.Value;
        var values = new List<int> { first.Value };
        foreach (var reading in readings.Skip(1))
        {
            var other = reading!.Value;
            var same = other.Format.Kind == first.Format.Kind
                && other.Format.Prefix == first.Format.Prefix
                && other.Format.Suffix == first.Format.Suffix
                && (first.Format.Kind != IndexKind.Padded || other.Format.Width == first.Format.Width);
            if (!same)
            {
                return null;
            }

            values.Add(other.Value);
        }

        if (values.Count < 2)
        {
            return null;
        }

        var step = values[1] - values[0];
        if (step == 0)
        {
            return null;
        }

        for (var i = 0; i < values.Count - 1; i++)
        {
            if (values[i + 1] - values[i] != step)
            {
                return null;
            }
        }

        return (values, first.Format);
    }

    private static NameCase CaseOf(string token)
    {
        if (!token.Any(char.IsLetter) || PyText.IsUpper(token))
        {
            return NameCase.Upper;
        }

        return PyText.IsLower(token) ? NameCase.Lower : NameCase.Title;
    }

    /// <summary><c>"n+1"</c> gives ("n", 1); null when the offset is malformed.</summary>
    private static (string Base, int Offset)? SplitOffset(string body)
    {
        for (var position = 1; position < body.Length; position++)
        {
            var ch = body[position];
            if (ch is not ('+' or '-'))
            {
                continue;
            }

            var digits = body[(position + 1)..].Trim();
            if (digits.Length == 0 || !digits.All(IsAsciiDigit)
                || !int.TryParse(digits, NumberStyles.None, CultureInfo.InvariantCulture, out var amount))
            {
                return null;
            }

            return (body[..position].Trim(), ch == '+' ? amount : -amount);
        }

        return (body.Trim(), 0);
    }

    private static string? TemplateValue(string token, int index, double? elevationMm, string? label)
    {
        var invariant = CultureInfo.InvariantCulture;
        switch (token)
        {
            case "{n}":
                return index.ToString(invariant);
            case "{nn}":
                return index.ToString(invariant).PadLeft(2, '0');
            case "{nnn}":
                return index.ToString(invariant).PadLeft(3, '0');
            case "{ordinal}":
                return (index.ToString(invariant) + OrdinalSuffix(index)).ToLowerInvariant();
            case "{Ordinal}":
            case "{ORDINAL}":
                return index.ToString(invariant) + OrdinalSuffix(index);
            case "{word}":
            case "{Word}":
            case "{WORD}":
                var text = index >= 0 && index < OrdinalWords.Length ? OrdinalWords[index] : index.ToString(invariant) + OrdinalSuffix(index);
                return token switch
                {
                    "{word}" => text.ToLowerInvariant(),
                    "{Word}" => PyText.Title(text),
                    _ => text.ToUpperInvariant(),
                };
            case "{roman}":
                return ToRoman(index);
            case "{elev_m}":
                return elevationMm is { } metres ? (metres / 1000.0).ToString("F3", invariant) : string.Empty;
            case "{elev_mm}":
                return elevationMm is { } mm ? mm.ToString("F0", invariant) : string.Empty;
            case "{label}":
                return label ?? string.Empty;
            default:
                return null;
        }
    }

    private static bool IsAsciiDigit(char c) => c is >= '0' and <= '9';
}

/// <summary>How a single word spells an index.</summary>
internal enum IndexKind
{
    Plain,
    Padded,
    Ordinal,
    Word,
    Roman,
}

/// <summary>How one word of a name spells its index, so it can be spelled again for another index.</summary>
internal sealed record IndexFormat(IndexKind Kind, int Width, NameCase Case, string Prefix, string Suffix)
{
    public string Render(int index)
    {
        var invariant = CultureInfo.InvariantCulture;
        var body = Kind switch
        {
            IndexKind.Padded => index.ToString(invariant).PadLeft(Width, '0'),
            IndexKind.Ordinal => PyText.ApplyCase(index.ToString(invariant) + LevelNaming.OrdinalSuffix(index), Case),
            IndexKind.Word => PyText.ApplyCase(
                index >= 0 && index < LevelNaming.OrdinalWords.Length
                    ? LevelNaming.OrdinalWords[index]
                    : index.ToString(invariant) + LevelNaming.OrdinalSuffix(index),
                Case),
            IndexKind.Roman => PyText.ApplyCase(LevelNaming.ToRoman(index), Case),
            _ => index.ToString(invariant),
        };
        return Prefix + body + Suffix;
    }
}

/// <summary>A name pattern learned from the model, ready to be continued.</summary>
public sealed class NamingConvention
{
    private readonly IReadOnlyList<string?> _literals;
    private readonly IReadOnlyDictionary<int, IndexFormat> _slots;

    internal NamingConvention(IReadOnlyList<string?> literals, IReadOnlyDictionary<int, IndexFormat> slots, int lastIndex, string sample, int step)
    {
        _literals = literals;
        _slots = slots;
        LastIndex = lastIndex;
        Sample = sample;
        Step = step;
    }

    /// <summary>The index of the last (highest) existing name.</summary>
    public int LastIndex { get; }

    /// <summary>The last existing name, for messages.</summary>
    public string Sample { get; }

    /// <summary>How much the index grows per level (usually 1).</summary>
    public int Step { get; }

    /// <summary>The name for <paramref name="index"/>.</summary>
    public string Render(int index)
    {
        var parts = new List<string>(_literals.Count);
        for (var position = 0; position < _literals.Count; position++)
        {
            parts.Add(_slots.TryGetValue(position, out var format) ? format.Render(index) : _literals[position] ?? string.Empty);
        }

        return string.Join(' ', parts);
    }

    /// <summary>The next <paramref name="count"/> names, starting after the last one (or at <paramref name="startIndex"/>).</summary>
    public IReadOnlyList<string> NextNames(int count, int? startIndex = null)
    {
        var start = startIndex ?? (LastIndex + Step);
        return Enumerable.Range(0, Math.Max(0, count)).Select(i => Render(start + (i * Step))).ToList();
    }

    /// <summary>"continues "Level 3" from 4".</summary>
    public string Describe() => string.Create(CultureInfo.InvariantCulture, $"continues \"{Sample}\" from {LastIndex + Step}");
}

/// <summary>The few Python string behaviours the naming rules depend on.</summary>
internal static class PyText
{
    /// <summary>Python <c>str.title()</c>: a letter after a non-letter is upper, others lower ("2nd" gives "2Nd").</summary>
    public static string Title(string text)
    {
        var output = new StringBuilder(text.Length);
        var previousCased = false;
        foreach (var ch in text)
        {
            if (char.IsLetter(ch))
            {
                output.Append(previousCased ? char.ToLowerInvariant(ch) : char.ToUpperInvariant(ch));
                previousCased = true;
            }
            else
            {
                output.Append(ch);
                previousCased = false;
            }
        }

        return output.ToString();
    }

    /// <summary>Python <c>str.isupper()</c>: at least one letter, none lowercase.</summary>
    public static bool IsUpper(string text) => text.Any(char.IsLetter) && !text.Any(char.IsLower);

    /// <summary>Python <c>str.islower()</c>: at least one letter, none uppercase.</summary>
    public static bool IsLower(string text) => text.Any(char.IsLetter) && !text.Any(char.IsUpper);

    public static string ApplyCase(string text, NameCase mode) => mode switch
    {
        NameCase.Upper => text.ToUpperInvariant(),
        NameCase.Lower => text.ToLowerInvariant(),
        NameCase.Title => Title(text),
        _ => text,
    };
}
