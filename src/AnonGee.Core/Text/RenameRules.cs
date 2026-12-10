using System.Globalization;

namespace AnonGee.Core.Text;

/// <summary>How <see cref="RenameRules"/> changes letter case.</summary>
public enum NameCase
{
    /// <summary>Leave the case as it is.</summary>
    Keep,

    /// <summary>ALL CAPITALS.</summary>
    Upper,

    /// <summary>all lower case.</summary>
    Lower,

    /// <summary>Each Word Starts With A Capital.</summary>
    Title,
}

/// <summary>Where <see cref="RenameRules"/> puts the running number.</summary>
public enum NumberPosition
{
    /// <summary>Before the name: "01 Ground".</summary>
    Before,

    /// <summary>After the name: "Ground 01".</summary>
    After,
}

/// <summary>
/// The Bulk Rename rules, applied in a fixed order: find and replace, then case, then
/// prefix and suffix, then the running number.
/// </summary>
/// <remarks>
/// Pure and side-effect free, so the window's live preview and the final rename use the
/// same code. Find and replace is literal (no regular expressions), as in the pyRevit tool:
/// a user typing <c>(</c> or <c>*</c> gets that character.
/// </remarks>
public sealed record RenameRules
{
    /// <summary>Text to find; empty skips find and replace.</summary>
    public string Find { get; init; } = string.Empty;

    /// <summary>Replacement; empty deletes the found text.</summary>
    public string Replace { get; init; } = string.Empty;

    /// <summary>Case-sensitive find when true.</summary>
    public bool MatchCase { get; init; }

    /// <summary>Text put in front of every name.</summary>
    public string Prefix { get; init; } = string.Empty;

    /// <summary>Text put after every name.</summary>
    public string Suffix { get; init; } = string.Empty;

    /// <summary>Letter case change.</summary>
    public NameCase Case { get; init; } = NameCase.Keep;

    /// <summary>Adds a running number when true.</summary>
    public bool Renumber { get; init; }

    /// <summary>First number.</summary>
    public int Start { get; init; } = 1;

    /// <summary>Added for each following name; may be negative, never 0.</summary>
    public int Step { get; init; } = 1;

    /// <summary>Minimum digits; shorter numbers are padded with zeros (1 → "01").</summary>
    public int Digits { get; init; } = 2;

    /// <summary>Text between the name and the number.</summary>
    public string Separator { get; init; } = " ";

    /// <summary>Where the number goes.</summary>
    public NumberPosition NumberAt { get; init; } = NumberPosition.After;

    /// <summary>True when no rule would change any name.</summary>
    public bool IsEmpty =>
        Find.Length == 0 && Prefix.Length == 0 && Suffix.Length == 0 && Case == NameCase.Keep && !Renumber;

    /// <summary>The new name for <paramref name="name"/>, the <paramref name="index"/>-th selected name (from 0).</summary>
    /// <returns>The new name, trimmed: Revit rejects leading and trailing spaces.</returns>
    public string Apply(string name, int index)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfNegative(index);

        var result = NameReplacer.Replace(name, Find, Replace, MatchCase).Result;
        result = Case switch
        {
            NameCase.Upper => result.ToUpper(CultureInfo.CurrentCulture),
            NameCase.Lower => result.ToLower(CultureInfo.CurrentCulture),
            NameCase.Title => CultureInfo.CurrentCulture.TextInfo.ToTitleCase(result.ToLower(CultureInfo.CurrentCulture)),
            _ => result,
        };
        result = Prefix + result + Suffix;

        if (Renumber)
        {
            var number = NumberFor(index);
            result = NumberAt == NumberPosition.Before
                ? number + Separator + result
                : result + Separator + number;
        }

        return result.Trim();
    }

    /// <summary>The running number for the <paramref name="index"/>-th name, zero-padded.</summary>
    public string NumberFor(int index)
    {
        var step = Step == 0 ? 1 : Step;
        var value = (long)Start + ((long)step * index);
        var digits = Math.Clamp(Digits, 1, 9);
        var text = Math.Abs(value).ToString(new string('0', digits), CultureInfo.InvariantCulture);
        return value < 0 ? "-" + text : text;
    }
}
