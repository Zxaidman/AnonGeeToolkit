using System.Collections.ObjectModel;

namespace AnonGee.Core.Filters;

/// <summary>A number read out of a value box, and the unit token typed after it.</summary>
/// <param name="Number">The number.</param>
/// <param name="Unit">The normalised unit token ("m2"), "" when none, or the unknown text as typed.</param>
public readonly record struct ParsedNumber(double Number, string Unit);

/// <summary>
/// What the user typed in a rule, what unit it is in, and whether an element's value matches it.
/// </summary>
/// <remarks>
/// Ported from <c>lib/anongee_filterrules/values.py</c>. Revit stores feet, square feet,
/// cubic feet and radians; every factor here converts one of the named units into that.
/// A comma is refused rather than guessed at: <c>1,5</c> is one-and-a-half in half of Europe
/// and fifteen everywhere else, and a rule that silently means something the user did not
/// type is worse than one that will not save.
/// </remarks>
public static class FilterValues
{
    private const double FeetPerMetre = 1.0 / 0.3048;

    // Relative tolerance on a float comparison. Two areas that agree to a part in 10^9 are
    // the same area; refusing to say so is how "equals 100" matches nothing.
    private const double Tolerance = 1e-9;

    private static readonly Dictionary<string, (string Quantity, double Factor)> Units = new(StringComparer.Ordinal)
    {
        ["mm"] = ("length", FeetPerMetre / 1000.0),
        ["cm"] = ("length", FeetPerMetre / 100.0),
        ["m"] = ("length", FeetPerMetre),
        ["ft"] = ("length", 1.0),
        ["in"] = ("length", 1.0 / 12.0),
        ["mm2"] = ("area", Math.Pow(FeetPerMetre / 1000.0, 2)),
        ["cm2"] = ("area", Math.Pow(FeetPerMetre / 100.0, 2)),
        ["m2"] = ("area", Math.Pow(FeetPerMetre, 2)),
        ["ft2"] = ("area", 1.0),
        ["in2"] = ("area", Math.Pow(1.0 / 12.0, 2)),
        ["mm3"] = ("volume", Math.Pow(FeetPerMetre / 1000.0, 3)),
        ["m3"] = ("volume", Math.Pow(FeetPerMetre, 3)),
        ["ft3"] = ("volume", 1.0),
        ["deg"] = ("angle", Math.PI / 180.0),
        ["rad"] = ("angle", 1.0),
    };

    // What people actually type, mapped onto a unit token. The superscript forms arrive from
    // Word, from Excel and from Revit's own parameter names.
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["m²"] = "m2", ["mm²"] = "mm2", ["cm²"] = "cm2", ["ft²"] = "ft2", ["in²"] = "in2",
        ["m³"] = "m3", ["mm³"] = "mm3", ["ft³"] = "ft3",
        ["sqm"] = "m2", ["sq.m"] = "m2", ["sqmm"] = "mm2", ["sqft"] = "ft2", ["sq.ft"] = "ft2",
        ["sm"] = "m2", ["sf"] = "ft2", ["cum"] = "m3", ["cuft"] = "ft3", ["cf"] = "ft3",
        ["meter"] = "m", ["meters"] = "m", ["metre"] = "m", ["metres"] = "m",
        ["foot"] = "ft", ["feet"] = "ft", ["inch"] = "in", ["inches"] = "in",
        ["degree"] = "deg", ["degrees"] = "deg", ["°"] = "deg",
        ["millimeter"] = "mm", ["millimeters"] = "mm", ["millimetre"] = "mm", ["millimetres"] = "mm",
    };

    private static readonly Dictionary<string, string> Labels = new(StringComparer.Ordinal)
    {
        ["equals"] = "equals",
        ["not_equals"] = "does not equal",
        ["contains"] = "contains",
        ["not_contains"] = "does not contain",
        ["begins_with"] = "begins with",
        ["ends_with"] = "ends with",
        ["greater"] = "is greater than",
        ["greater_equal"] = "is at least",
        ["less"] = "is less than",
        ["less_equal"] = "is at most",
        ["between"] = "is between",
        ["is_empty"] = "is empty",
        ["is_not_empty"] = "is not empty",
    };

    /// <summary>Every operator key, in the order the window's combo shows them.</summary>
    public static ReadOnlyCollection<string> Operators { get; } = new(
    [
        "equals", "not_equals", "contains", "not_contains", "begins_with", "ends_with",
        "greater", "greater_equal", "less", "less_equal", "between", "is_empty", "is_not_empty",
    ]);

    /// <summary>Operators whose value must be a number; the window offers a unit beside them.</summary>
    public static ReadOnlyCollection<string> NumericOperators { get; } = new(["greater", "greater_equal", "less", "less_equal", "between"]);

    /// <summary>Operators with no value at all; the window hides the value box.</summary>
    public static ReadOnlyCollection<string> ValuelessOperators { get; } = new(["is_empty", "is_not_empty"]);

    /// <summary>Every unit token this class can convert, sorted.</summary>
    public static IReadOnlyList<string> KnownUnits { get; } = Units.Keys.OrderBy(k => k, StringComparer.Ordinal).ToList();

    /// <summary>Whether <see cref="ToInternal(object?, string)"/> accepts <paramref name="unit"/>. "" is fine.</summary>
    public static bool IsKnownUnit(string? unit) => string.IsNullOrEmpty(unit) || Units.ContainsKey(unit);

    /// <summary>"length", "area", "volume" or "angle"; null for an unknown unit.</summary>
    public static string? QuantityOf(string? unit) => unit is not null && Units.TryGetValue(unit, out var row) ? row.Quantity : null;

    /// <summary>The words shown for an operator key, or "".</summary>
    public static string OperatorLabel(string? key) => key is not null && Labels.TryGetValue(key, out var label) ? label : string.Empty;

    /// <summary>The operator key for the words shown, or null.</summary>
    public static string? OperatorFromLabel(string? label) =>
        Labels.FirstOrDefault(pair => string.Equals(pair.Value, label, StringComparison.Ordinal)).Key;

    /// <summary>Whether <paramref name="key"/> is an operator this build knows.</summary>
    public static bool IsOperator(string? key) => key is not null && Labels.ContainsKey(key);

    /// <summary>Whether the operator takes no value.</summary>
    public static bool IsValueless(string? key) => key is not null && ValuelessOperators.Contains(key);

    /// <summary>Whether the operator needs a number.</summary>
    public static bool IsNumeric(string? key) => key is not null && NumericOperators.Contains(key);

    /// <summary>
    /// The number and unit token out of a value box ("100 m2", "3000mm"), or null when the
    /// text is not a number. An unknown unit is kept so the caller can name it.
    /// </summary>
    public static ParsedNumber? ParseNumber(object? text)
    {
        if (text is null)
        {
            return null;
        }

        var body = PyText.Str(text).Trim();
        if (body.Length == 0 || body.Contains(',', StringComparison.Ordinal))
        {
            return null; // Ambiguous by locale: refused on purpose.
        }

        var cut = body[0] is '+' or '-' ? 1 : 0;
        bool seenDigit = false, seenDot = false;
        while (cut < body.Length)
        {
            var c = body[cut];
            if (char.IsAsciiDigit(c))
            {
                seenDigit = true;
            }
            else if (c == '.' && !seenDot)
            {
                seenDot = true;
            }
            else if (c is 'e' or 'E' && seenDigit && cut + 1 < body.Length)
            {
                // Scientific notation: accept the exponent and let the parser judge the whole.
                var rest = body[(cut + 1)..];
                if (char.IsAsciiDigit(rest[0]) || (rest[0] is '+' or '-' && rest.Length > 1 && char.IsAsciiDigit(rest[1])))
                {
                    cut += 2;
                    while (cut < body.Length && char.IsAsciiDigit(body[cut]))
                    {
                        cut++;
                    }
                }

                break;
            }
            else
            {
                break;
            }

            cut++;
        }

        if (!seenDigit || !PyText.TryFloat(body[..cut], out var number))
        {
            return null;
        }

        return new ParsedNumber(number, NormaliseUnit(body[cut..]));
    }

    /// <summary>
    /// <paramref name="number"/> in <paramref name="unit"/>, as the number Revit stores. An empty
    /// unit passes through.
    /// </summary>
    /// <exception cref="FormatException">The number is not a number, or the unit is unknown (guessing one is how 100 becomes 30.48).</exception>
    public static double ToInternal(object? number, string? unit)
    {
        var value = number switch
        {
            double d => d,
            long l => l,
            int i => i,
            bool b => b ? 1 : 0,
            string s when PyText.TryFloat(s, out var parsed) => parsed,
            _ => throw new FormatException($"not a number: {PyText.Repr(number)}"),
        };
        if (string.IsNullOrEmpty(unit))
        {
            return value;
        }

        return Units.TryGetValue(unit, out var row)
            ? value * row.Factor
            : throw new FormatException($"unknown unit: {PyText.Repr(unit)}");
    }

    /// <summary>
    /// Whether <paramref name="actual"/> (off the element) satisfies <paramref name="op"/> against
    /// <paramref name="expected"/> (already in Revit's internal unit; a pair for "between").
    /// </summary>
    /// <remarks>
    /// A missing actual never matches a real comparison: a wall with no Comments is not
    /// "Comments = X" and not "Comments != X" either. Only "is empty" says yes. Anything else
    /// that cannot be compared answers false rather than throwing: a rule read off disk may
    /// name a parameter whose type has changed since.
    /// </remarks>
    /// <exception cref="ArgumentException">The operator is unknown.</exception>
    public static bool Compare(object? actual, string op, object? expected)
    {
        if (!IsOperator(op))
        {
            throw new ArgumentException($"unknown operator: {PyText.Repr(op)}", nameof(op));
        }

        switch (op)
        {
            case "is_empty":
                return IsBlank(actual);
            case "is_not_empty":
                return !IsBlank(actual);
        }

        if (actual is null)
        {
            return false;
        }

        if (op == "between")
        {
            if (expected is not IReadOnlyList<object?> { Count: 2 } pair)
            {
                return false;
            }

            var number = AsNumber(actual);
            var low = AsNumber(pair[0]);
            var high = AsNumber(pair[1]);
            if (number is null || low is null || high is null)
            {
                return false;
            }

            if (low > high)
            {
                (low, high) = (high, low);
            }

            return low <= number && number <= high;
        }

        if (IsNumeric(op))
        {
            var number = AsNumber(actual);
            var target = AsNumber(expected);
            if (number is not { } n || target is not { } t)
            {
                return false;
            }

            return op switch
            {
                "greater" => n > t && !Close(n, t),
                "greater_equal" => n >= t || Close(n, t),
                "less" => n < t && !Close(n, t),
                _ => n <= t || Close(n, t),
            };
        }

        if (op is "equals" or "not_equals")
        {
            // Numbers when both sides are numbers, so 100.0, "100" and 99.9999999999 agree.
            bool same;
            if (AsNumber(actual) is { } n && AsNumber(expected) is { } t)
            {
                same = Close(n, t);
            }
            else
            {
                same = string.Equals(
                    (AsText(actual) ?? string.Empty).Trim().ToLowerInvariant(),
                    (AsText(expected) ?? string.Empty).Trim().ToLowerInvariant(),
                    StringComparison.Ordinal);
            }

            return op == "equals" ? same : !same;
        }

        var left = (AsText(actual) ?? string.Empty).ToLowerInvariant();
        var right = (AsText(expected) ?? string.Empty).ToLowerInvariant();
        return op switch
        {
            "contains" => left.Contains(right, StringComparison.Ordinal),
            "not_contains" => !left.Contains(right, StringComparison.Ordinal),
            "begins_with" => left.StartsWith(right, StringComparison.Ordinal),
            _ => left.EndsWith(right, StringComparison.Ordinal),
        };
    }

    private static string NormaliseUnit(string raw)
    {
        if (string.IsNullOrEmpty(raw))
        {
            return string.Empty;
        }

        var token = string.Join(' ', raw.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToLowerInvariant();
        if (Aliases.TryGetValue(token, out var alias))
        {
            return alias;
        }

        var squashed = token.Replace(" ", string.Empty, StringComparison.Ordinal).Replace(".", string.Empty, StringComparison.Ordinal);
        return Aliases.TryGetValue(squashed, out alias) ? alias : squashed;
    }

    // Revit hands back strings for some parameters even when they read as numbers, so a rule
    // written as a number still has to work against one. A yes/no is not a number.
    private static double? AsNumber(object? value) => value switch
    {
        bool => null,
        double d => d,
        long l => l,
        int i => i,
        null => null,
        _ => ParseNumber(value)?.Number,
    };

    private static string? AsText(object? value) => value switch
    {
        null => null,
        bool b => b ? "yes" : "no",
        _ => PyText.Str(value),
    };

    private static bool IsBlank(object? value) => value switch
    {
        null => true,
        double or long or int or bool => false,
        _ => PyText.Str(value).Trim().Length == 0,
    };

    private static bool Close(double left, double right) =>
        Math.Abs(left - right) <= Tolerance * Math.Max(1.0, Math.Max(Math.Abs(left), Math.Abs(right)));
}
