using System.Collections.ObjectModel;
using System.Globalization;
using System.Text;

namespace AnonGee.Core.Filters.Parameters;

/// <summary>How a parameter stores its value, as far as filtering and editing care.</summary>
public enum ParameterStorage
{
    /// <summary>No value (or an unknown storage).</summary>
    None,

    /// <summary>Text (<c>StorageType.String</c>).</summary>
    Text,

    /// <summary>Whole number, also yes/no (<c>StorageType.Integer</c>).</summary>
    Whole,

    /// <summary>Real number in Revit's internal units (<c>StorageType.Double</c>).</summary>
    Real,

    /// <summary>A reference to another element (<c>StorageType.ElementId</c>).</summary>
    Reference,
}

/// <summary>One parameter read off one element: what the user sees, and the raw number behind it.</summary>
/// <param name="Text">The display text ("3000 mm", "[311] Level 1"); "" when unset.</param>
/// <param name="Storage">How the parameter stores its value.</param>
/// <param name="Number">The raw stored number for Integer and Double parameters; null otherwise.</param>
public sealed record ParameterSample(string Text, ParameterStorage Storage, double? Number)
{
    /// <summary>True for Integer and Double parameters.</summary>
    public bool IsNumeric => Storage is ParameterStorage.Whole or ParameterStorage.Real;
}

/// <summary>One condition of One/Multi Filter Parameter: parameter, operator words, typed value.</summary>
/// <param name="Parameter">Parameter name; an empty name makes the row inactive.</param>
/// <param name="Operator">Operator words, as the combo shows them ("is greater than").</param>
/// <param name="Value">What the user typed or picked.</param>
public sealed record ParameterCondition(string Parameter, string Operator, string Value);

/// <summary>
/// The filter rules of One and Multi Filter Parameter, decided on plain samples.
/// </summary>
/// <remarks>
/// Ported from the two pyRevit scripts (<c>_filter_elements</c> and <c>_evaluate_single_condition</c>),
/// which were the same rules written twice; here they are written once. Text operators compare
/// the display text case-insensitively. Numeric operators apply only to Integer and Double
/// parameters: the typed value is first looked up in the value list the user picked from (display
/// text to raw number), else the first number is pulled out of both display texts, else the
/// typed value is read as a plain number against the raw value.
/// </remarks>
public static class ParameterFilter
{
    /// <summary>Operators offered for a text (or element) parameter, in combo order.</summary>
    public static ReadOnlyCollection<string> TextOperators { get; } = new(
    [
        "equals", "does not equal", "contains", "does not contain",
        "begins with", "does not begin with", "ends with", "does not end with",
    ]);

    /// <summary>Operators offered for a numeric parameter, in combo order.</summary>
    public static ReadOnlyCollection<string> NumericOperators { get; } = new(
    [
        "equals", "does not equal", "is greater than", "is greater than or equal to",
        "is less than", "is less than or equal to",
    ]);

    /// <summary>The operators to offer for a parameter.</summary>
    public static IReadOnlyList<string> OperatorsFor(bool numeric) => numeric ? NumericOperators : TextOperators;

    /// <summary>
    /// Whether <paramref name="sample"/> passes. A missing parameter never passes.
    /// </summary>
    /// <param name="sample">The element's value, or null when it has no such parameter.</param>
    /// <param name="op">Operator words.</param>
    /// <param name="value">The typed value.</param>
    /// <param name="valueToNumber">Display text to raw number, collected from the loaded elements.</param>
    public static bool Matches(ParameterSample? sample, string op, string? value, IReadOnlyDictionary<string, double>? valueToNumber = null)
    {
        if (sample is null)
        {
            return false;
        }

        value ??= string.Empty;
        var current = sample.Text.ToLowerInvariant();
        var wanted = value.ToLowerInvariant();
        switch (op)
        {
            case "equals": return current == wanted;
            case "does not equal": return current != wanted;
            case "contains": return current.Contains(wanted, StringComparison.Ordinal);
            case "does not contain": return !current.Contains(wanted, StringComparison.Ordinal);
            case "begins with": return current.StartsWith(wanted, StringComparison.Ordinal);
            case "does not begin with": return !current.StartsWith(wanted, StringComparison.Ordinal);
            case "ends with": return current.EndsWith(wanted, StringComparison.Ordinal);
            case "does not end with": return !current.EndsWith(wanted, StringComparison.Ordinal);
        }

        if (!sample.IsNumeric || sample.Number is not { } raw)
        {
            return false;
        }

        double left = raw, right;
        if (valueToNumber is not null && valueToNumber.TryGetValue(value, out var picked))
        {
            right = picked;
        }
        else if (ExtractNumeric(sample.Text) is { } shown && ExtractNumeric(value) is { } typed)
        {
            // Both sides as the user reads them ("3000 mm" against "2500"), units and all.
            left = shown;
            right = typed;
        }
        else if (!PyText.TryFloat(value, out right))
        {
            return false;
        }

        return op switch
        {
            "is greater than" => left > right,
            "is greater than or equal to" => left >= right,
            "is less than" => left < right,
            "is less than or equal to" => left <= right,
            _ => false,
        };
    }

    /// <summary>
    /// Whether an element passes every (match all) or any (match any) active condition.
    /// Conditions with no parameter are ignored; no active conditions passes.
    /// </summary>
    public static bool MatchesAll(
        IReadOnlyList<ParameterCondition> conditions,
        Func<string, ParameterSample?> read,
        bool matchAll,
        IReadOnlyDictionary<string, IReadOnlyDictionary<string, double>>? valueToNumber = null)
    {
        ArgumentNullException.ThrowIfNull(conditions);
        ArgumentNullException.ThrowIfNull(read);
        var active = 0;
        foreach (var condition in conditions)
        {
            if (string.IsNullOrEmpty(condition.Parameter))
            {
                continue;
            }

            active++;
            IReadOnlyDictionary<string, double>? lookup = null;
            valueToNumber?.TryGetValue(condition.Parameter, out lookup);
            var passed = Matches(read(condition.Parameter), condition.Operator, condition.Value, lookup);
            if (matchAll && !passed)
            {
                return false;
            }

            if (!matchAll && passed)
            {
                return true;
            }
        }

        return matchAll || active == 0;
    }

    /// <summary>
    /// The first number in <paramref name="text"/> ("3 000,5 mm" gives 3000.5), or null.
    /// </summary>
    /// <remarks>
    /// Spaces are removed. When the last comma comes after the last dot the comma is the decimal
    /// separator (dots are thousands); otherwise commas are thousands. Mimics <c>-?\d+(\.\d+)?</c>.
    /// </remarks>
    public static double? ExtractNumeric(string? text)
    {
        if (string.IsNullOrEmpty(text))
        {
            return null;
        }

        var s = text.Replace(" ", string.Empty, StringComparison.Ordinal);
        if (s.LastIndexOf(',') > s.LastIndexOf('.'))
        {
            s = s.Replace(".", string.Empty, StringComparison.Ordinal).Replace(',', '.');
        }
        else
        {
            s = s.Replace(",", string.Empty, StringComparison.Ordinal);
        }

        for (var j = 0; j < s.Length; j++)
        {
            var c = s[j];
            if (!char.IsAsciiDigit(c) && !(c == '-' && j + 1 < s.Length && char.IsAsciiDigit(s[j + 1])))
            {
                continue;
            }

            var digits = new StringBuilder();
            var k = j;
            if (s[k] == '-')
            {
                digits.Append('-');
                k++;
            }

            while (k < s.Length && char.IsAsciiDigit(s[k]))
            {
                digits.Append(s[k++]);
            }

            if (k < s.Length && s[k] == '.')
            {
                var m = k + 1;
                var fraction = new StringBuilder();
                while (m < s.Length && char.IsAsciiDigit(s[m]))
                {
                    fraction.Append(s[m++]);
                }

                if (fraction.Length > 0)
                {
                    digits.Append('.').Append(fraction);
                }
            }

            if (double.TryParse(digits.ToString(), NumberStyles.Float, CultureInfo.InvariantCulture, out var number))
            {
                return number;
            }
        }

        return null;
    }
}
