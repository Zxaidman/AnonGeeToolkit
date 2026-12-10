using System.Globalization;
using System.Text;

namespace AnonGee.Core.Filters;

/// <summary>
/// Turns the loosely typed values a rule carries (text, numbers, yes/no, pairs) into text
/// exactly the way the Python tool did, so a rule file and the messages about it read the
/// same in both versions.
/// </summary>
internal static class PyText
{
    /// <summary>Python's <c>str()</c> for the value kinds a rule can hold.</summary>
    public static string Str(object? value) => value switch
    {
        null => "None",
        string s => s,
        bool b => b ? "True" : "False",
        double d => Float(d),
        float f => Float(f),
        IReadOnlyList<object?> list => "(" + string.Join(", ", list.Select(Repr)) + (list.Count == 1 ? ",)" : ")"),
        IFormattable f => f.ToString(null, CultureInfo.InvariantCulture),
        _ => value.ToString() ?? string.Empty,
    };

    /// <summary>Python's <c>repr()</c>: strings in single quotes, everything else as <see cref="Str"/>.</summary>
    public static string Repr(object? value)
    {
        if (value is not string s)
        {
            return Str(value);
        }

        var quote = s.Contains('\'', StringComparison.Ordinal) && !s.Contains('"', StringComparison.Ordinal) ? '"' : '\'';
        var built = new StringBuilder().Append(quote);
        foreach (var c in s)
        {
            if (c == '\\' || c == quote)
            {
                built.Append('\\').Append(c);
            }
            else if (c == '\n')
            {
                built.Append("\\n");
            }
            else if (c == '\t')
            {
                built.Append("\\t");
            }
            else
            {
                built.Append(c);
            }
        }

        return built.Append(quote).ToString();
    }

    /// <summary>Python's <c>repr(float)</c>: shortest round-trip text, always with a decimal point.</summary>
    public static string Float(double value)
    {
        if (double.IsNaN(value))
        {
            return "nan";
        }

        if (double.IsInfinity(value))
        {
            return value > 0 ? "inf" : "-inf";
        }

        var text = value.ToString("R", CultureInfo.InvariantCulture);
        if (text.Contains('E', StringComparison.Ordinal))
        {
            // 1E+20 -> 1e+20, 1E-07 -> 1e-07 (Python pads the exponent to two digits).
            var at = text.IndexOf('E', StringComparison.Ordinal);
            var mantissa = text[..at];
            var exponent = int.Parse(text[(at + 1)..], NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture);
            return mantissa + "e" + (exponent < 0 ? "-" : "+") + Math.Abs(exponent).ToString("00", CultureInfo.InvariantCulture);
        }

        return text.Contains('.', StringComparison.Ordinal) ? text : text + ".0";
    }

    /// <summary>Python's <c>float(text)</c>: surrounding whitespace allowed, invariant culture.</summary>
    public static bool TryFloat(string? text, out double value)
    {
        value = 0;
        if (text is null)
        {
            return false;
        }

        var body = text.Trim();
        if (body.Length == 0 || body.Contains(',', StringComparison.Ordinal))
        {
            return false;
        }

        return double.TryParse(body, NumberStyles.Float, CultureInfo.InvariantCulture, out value);
    }
}
