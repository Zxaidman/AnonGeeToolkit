using System.Globalization;

namespace AnonGee.Core.Text;

/// <summary>Counted nouns for status lines ("1 line style", "3 line styles").</summary>
public static class Plural
{
    /// <summary>Formats <paramref name="count"/> with <paramref name="noun"/>, adding "s" unless the count is 1.</summary>
    public static string Of(int count, string noun) =>
        Of(count, noun, noun + "s");

    /// <summary>Formats <paramref name="count"/> with an irregular plural ("1 match", "2 matches").</summary>
    public static string Of(int count, string singular, string plural) =>
        string.Create(CultureInfo.InvariantCulture, $"{count} {(count == 1 ? singular : plural)}");
}
