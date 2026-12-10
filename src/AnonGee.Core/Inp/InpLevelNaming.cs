using System.Globalization;
using System.Text.RegularExpressions;

namespace AnonGee.Core.Inp;

/// <summary>How the levels an .inp file needs are named: prefix, ordinal, suffix, separator.</summary>
/// <param name="Prefix">"00": a number counts up with each level and keeps its width (00, 01, 02); anything else repeats as is.</param>
/// <param name="Start">The first ordinal: its leading number is where the count starts ("0TH" starts at 0; no number starts at 1).</param>
/// <param name="Suffix">"LVL.".</param>
/// <param name="Separator">" ".</param>
public sealed record InpLevelNaming(string Prefix, string Start, string Suffix, string Separator)
{
    /// <summary>The defaults both tools shipped with: <c>00 0TH LVL.</c>, <c>01 1ST LVL.</c>, ...</summary>
    public static InpLevelNaming Default { get; } = new("00", "0TH", "LVL.", " ");

    /// <summary>The name of the <paramref name="index"/>-th level from the bottom (0-based).</summary>
    public string NameAt(int index)
    {
        var prefix = (Prefix ?? string.Empty).Trim();
        var start = LeadingNumber(Start);
        var current = prefix.Length > 0 && prefix.All(char.IsAsciiDigit)
            ? (long.Parse(prefix, CultureInfo.InvariantCulture) + index).ToString(CultureInfo.InvariantCulture).PadLeft(prefix.Length, '0')
            : prefix;
        var parts = new[] { current, Ordinal(start + index), (Suffix ?? string.Empty).Trim() }.Where(p => p.Length > 0);
        return string.Join(Separator ?? string.Empty, parts).Replace("  ", " ", StringComparison.Ordinal).Trim();
    }

    /// <summary>Elevation (metres) to name, numbering the sorted elevations from the bottom.</summary>
    public IReadOnlyDictionary<double, string> Names(IEnumerable<double> elevationsM)
    {
        ArgumentNullException.ThrowIfNull(elevationsM);
        return elevationsM.Distinct().Order().Select((z, i) => (z, NameAt(i))).ToDictionary(p => p.z, p => p.Item2);
    }

    /// <summary>"1ST", "2ND", "3RD", "4TH", "11TH", "21ST".</summary>
    public static string Ordinal(int number)
    {
        var tens = ((number % 100) + 100) % 100;
        var units = ((number % 10) + 10) % 10;
        var suffix = tens is >= 10 and <= 20 ? "TH" : units switch { 1 => "ST", 2 => "ND", 3 => "RD", _ => "TH" };
        return number.ToString(CultureInfo.InvariantCulture) + suffix;
    }

    /// <summary>The number a label starts with, or 1.</summary>
    public static int LeadingNumber(string? label)
    {
        var match = Regex.Match(label ?? string.Empty, @"^(\d+)", RegexOptions.CultureInvariant, TimeSpan.FromSeconds(1));
        return match.Success && int.TryParse(match.Groups[1].Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var value) ? value : 1;
    }
}
