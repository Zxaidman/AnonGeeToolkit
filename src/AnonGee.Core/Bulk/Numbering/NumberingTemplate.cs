using System.Globalization;

namespace AnonGee.Core.Bulk.Numbering;

/// <summary>
/// How Bulk Renumber builds each number: prefix, a running number padded to a width, suffix.
/// "A-" + 101, step 1, 3 digits gives A-101, A-102...
/// </summary>
public sealed record NumberingTemplate
{
    /// <summary>Text before the number.</summary>
    public string Prefix { get; init; } = string.Empty;

    /// <summary>First number.</summary>
    public int Start { get; init; } = 1;

    /// <summary>Added per item; may be negative to count down, never 0.</summary>
    public int Step { get; init; } = 1;

    /// <summary>Minimum digits; shorter numbers are padded with zeros.</summary>
    public int Digits { get; init; } = 1;

    /// <summary>Text after the number.</summary>
    public string Suffix { get; init; } = string.Empty;

    /// <summary>Why the template cannot be used, or null when it can.</summary>
    public string? Error => Step == 0
        ? "Step cannot be 0: every item would get the same number."
        : Digits is < 1 or > 9
            ? "Digits must be between 1 and 9."
            : null;

    /// <summary>The number of the <paramref name="index"/>-th item (0-based).</summary>
    public string Format(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        var value = (long)Start + ((long)index * Step);
        var digits = Math.Clamp(Digits, 1, 9);
        var number = value < 0
            ? "-" + Math.Abs(value).ToString("D" + digits, CultureInfo.InvariantCulture)
            : value.ToString("D" + digits, CultureInfo.InvariantCulture);
        return Prefix + number + Suffix;
    }
}
