using System.Globalization;
using System.Text;

namespace AnonGee.Core.Bulk.Parameters;

/// <summary>Output case for the Case operation of Bulk Parameter Edit.</summary>
public enum TextCase
{
    /// <summary>UPPERCASE.</summary>
    Upper,

    /// <summary>lowercase.</summary>
    Lower,

    /// <summary>Title Case: the first letter of every run of letters upper, the rest lower.</summary>
    Title,
}

/// <summary>
/// The text rules behind Bulk Parameter Edit's Formula, Sequence and Case operations. Pure, so
/// every rule is unit tested without Revit.
/// </summary>
/// <remarks>
/// <para>Ported from Parameter Combine (3.0.0), which these operations replace.</para>
/// <para>
/// A formula is a template with <c>{Parameter}</c> tokens. Into a text parameter each token
/// becomes the value as Revit shows it (<c>{Mark}-{Level}</c> gives "D01-Level 1"). Into a number
/// parameter each token becomes its number and the result is arithmetic evaluated by
/// <see cref="SafeMath"/> (<c>{Width} * 2 + 50</c>). Text and maths are not mixed in one formula:
/// Parameter Combine's "evaluate maths between quotes" switch is gone because one rule per target
/// type is easier to predict than a quoting convention.
/// </para>
/// </remarks>
public static class ParameterFormula
{
    /// <summary>The <c>{Parameter}</c> names in <paramref name="formula"/>, in order, without repeats.</summary>
    /// <remarks>A token never spans a line break, and an unclosed <c>{</c> is plain text.</remarks>
    public static IReadOnlyList<string> Variables(string? formula)
    {
        var found = new List<string>();
        var at = 0;
        while (formula is not null && at < formula.Length)
        {
            var open = formula.IndexOf('{', at);
            if (open < 0)
            {
                break;
            }

            var close = formula.IndexOf('}', open + 1);
            if (close < 0)
            {
                break;
            }

            var newline = formula.IndexOf('\n', open + 1);
            if (newline >= 0 && newline < close)
            {
                at = newline + 1;
                continue;
            }

            var name = formula[(open + 1)..close].Trim();
            if (name.Length > 0 && !found.Contains(name, StringComparer.Ordinal))
            {
                found.Add(name);
            }

            at = close + 1;
        }

        return found;
    }

    /// <summary>
    /// Substitutes every token with its value as shown. <paramref name="lookup"/> returns null
    /// for a parameter the element does not have.
    /// </summary>
    /// <returns>The text, or null with <paramref name="error"/> set.</returns>
    public static string? Text(string formula, Func<string, string?> lookup, out string? error)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(lookup);
        var built = formula;
        foreach (var name in Variables(formula))
        {
            if (lookup(name) is not { } value)
            {
                error = Missing(name);
                return null;
            }

            built = ReplaceToken(built, name, value);
        }

        error = null;
        return built;
    }

    /// <summary>
    /// Substitutes every token with its number (the value as shown, without its unit) and
    /// evaluates the arithmetic.
    /// </summary>
    /// <returns>The result, or null with <paramref name="error"/> set.</returns>
    public static double? Number(string formula, Func<string, string?> lookup, out string? error)
    {
        ArgumentNullException.ThrowIfNull(formula);
        ArgumentNullException.ThrowIfNull(lookup);
        var expression = formula;
        foreach (var name in Variables(formula))
        {
            if (lookup(name) is not { } value)
            {
                error = Missing(name);
                return null;
            }

            if (!ParameterEditPlan.TrySplitNumber(value, out var number, out _))
            {
                error = $"{name} \"{value}\" is not a number";
                return null;
            }

            // Brackets keep a negative value negative: 10 - {Offset} with -5 is 10 - (-5).
            expression = ReplaceToken(expression, name, "(" + number.ToString("R", CultureInfo.InvariantCulture) + ")");
        }

        try
        {
            var result = SafeMath.Evaluate(expression);
            var real = result is long whole ? whole : (double)result;
            if (double.IsNaN(real) || double.IsInfinity(real))
            {
                error = "The result is not a number";
                return null;
            }

            error = null;
            return real;
        }
        catch (Exception ex) when (ex is FormatException or OverflowException or DivideByZeroException)
        {
            error = $"Formula: {ex.Message}";
            return null;
        }
    }

    /// <summary>
    /// The <paramref name="index"/>th value of a sequence that starts at <paramref name="start"/>:
    /// trailing digits count up and keep their width ("D-01", "D-02"... "D-10"); a start without
    /// trailing digits gets the count appended from the second value on ("A", "A1", "A2").
    /// </summary>
    public static string Sequence(string start, long index, long step)
    {
        ArgumentNullException.ThrowIfNull(start);
        var cut = start.Length;
        while (cut > 0 && char.IsAsciiDigit(start[cut - 1]))
        {
            cut--;
        }

        if (cut == start.Length)
        {
            return start + (index > 0 ? (index * step).ToString(CultureInfo.InvariantCulture) : string.Empty);
        }

        var digits = start[cut..];
        var number = long.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture) + (index * step);
        return start[..cut] + ZeroFill(number, digits.Length);
    }

    /// <summary>Changes the case of <paramref name="text"/>. Culture-invariant, so results do not depend on the PC.</summary>
    public static string ApplyCase(string text, TextCase textCase)
    {
        ArgumentNullException.ThrowIfNull(text);
        switch (textCase)
        {
            case TextCase.Upper:
                return text.ToUpperInvariant();
            case TextCase.Lower:
                return text.ToLowerInvariant();
            case TextCase.Title:
                var built = new StringBuilder(text.Length);
                var previousLetter = false;
                foreach (var c in text)
                {
                    var letter = char.IsLetter(c);
                    built.Append(letter ? (previousLetter ? char.ToLowerInvariant(c) : char.ToUpperInvariant(c)) : c);
                    previousLetter = letter;
                }

                return built.ToString();
            default:
                throw new ArgumentOutOfRangeException(nameof(textCase), textCase, null);
        }
    }

    private static string Missing(string name) => $"No parameter \"{name}\"";

    // Tokens may carry spaces inside the braces ("{ Mark }"); Variables trims them, so match both.
    private static string ReplaceToken(string text, string name, string value)
    {
        var built = new StringBuilder(text.Length);
        var at = 0;
        while (at < text.Length)
        {
            var open = text.IndexOf('{', at);
            var close = open < 0 ? -1 : text.IndexOf('}', open + 1);
            if (open < 0 || close < 0)
            {
                break;
            }

            built.Append(text, at, open - at);
            var inner = text[(open + 1)..close];
            built.Append(!inner.Contains('\n', StringComparison.Ordinal) && string.Equals(inner.Trim(), name, StringComparison.Ordinal)
                ? value
                : text[open..(close + 1)]);
            at = close + 1;
        }

        return built.Append(text, at, text.Length - at).ToString();
    }

    // Python's str(n).zfill(width): the sign stays in front of the padding.
    private static string ZeroFill(long number, int width)
    {
        var digits = Math.Abs(number).ToString(CultureInfo.InvariantCulture);
        var sign = number < 0 ? "-" : string.Empty;
        return sign + digits.PadLeft(Math.Max(0, width - sign.Length), '0');
    }
}
