using System.Globalization;
using System.Text.RegularExpressions;

namespace AnonGee.Core.Rebar;

/// <summary>
/// Generates bar marks for bars the model leaves unmarked: "&lt;member prefix&gt;-T&lt;dia&gt;-&lt;nn&gt;",
/// numbered per prefix and diameter ("B3-T12-01", "B3-T12-02", "B3-T16-01").
/// </summary>
/// <remarks>
/// One instance per schedule run. The same element always gets the same mark within a run.
/// Ported from <c>core/bar_mark_manager.py</c>.
/// </remarks>
public sealed partial class AutoMarkGenerator
{
    private readonly Dictionary<(string Prefix, int Diameter), int> _counters = [];
    private readonly Dictionary<long, string> _marks = [];

    /// <summary>The mark for <paramref name="elementId"/>, creating the next one when it has none yet.</summary>
    public string GetOrCreate(long elementId, string memberName, int diameterMm)
    {
        if (_marks.TryGetValue(elementId, out var existing))
        {
            return existing;
        }

        var prefix = MemberPrefix(memberName);
        var key = (prefix, diameterMm);
        var sequence = _counters.GetValueOrDefault(key) + 1;
        _counters[key] = sequence;

        var mark = string.Create(CultureInfo.InvariantCulture, $"{prefix}-T{diameterMm}-{sequence:00}");
        _marks[elementId] = mark;
        return mark;
    }

    /// <summary>Forgets every mark and counter.</summary>
    public void Reset()
    {
        _counters.Clear();
        _marks.Clear();
    }

    /// <summary>
    /// A short prefix from a structural member name.
    /// </summary>
    /// <remarks>
    /// Pass 1: one letter and digits as a word (B3, C1, S2, F1, W4).
    /// Pass 2: a two-letter member code and digits, with an optional dash (BM-1, CB-2, SB-3, RB-4).
    /// Pass 3: one to three letters followed by digits anywhere.
    /// Fallback: the first five letters and digits, upper case, or "XX".
    /// </remarks>
    public static string MemberPrefix(string memberName)
    {
        memberName ??= string.Empty;
        var m = SingleLetter().Match(memberName);
        if (m.Success)
        {
            return m.Groups[1].Value.ToUpperInvariant();
        }

        m = MemberCode().Match(memberName);
        if (m.Success)
        {
            return (m.Groups[1].Value + m.Groups[2].Value).ToUpperInvariant();
        }

        m = LettersDigits().Match(memberName);
        if (m.Success)
        {
            return (m.Groups[1].Value + m.Groups[2].Value).ToUpperInvariant();
        }

        var clean = new string(memberName.Where(char.IsAsciiLetterOrDigit).ToArray());
        return clean.Length == 0 ? "XX" : clean[..Math.Min(5, clean.Length)].ToUpperInvariant();
    }

    [GeneratedRegex(@"\b([BCWSFVRbcwsfvr]\d+)\b", RegexOptions.CultureInvariant)]
    private static partial Regex SingleLetter();

    [GeneratedRegex(@"\b(BM|CB|SB|WB|FB|RB|PL|RC|SC|FC)-?\s*(\d+)\b", RegexOptions.CultureInvariant | RegexOptions.IgnoreCase)]
    private static partial Regex MemberCode();

    [GeneratedRegex(@"([A-Za-z]{1,3})(\d{1,3})", RegexOptions.CultureInvariant)]
    private static partial Regex LettersDigits();
}
