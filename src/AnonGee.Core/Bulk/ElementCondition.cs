using System.Globalization;

namespace AnonGee.Core.Bulk;

/// <summary>How a condition compares a field with its value.</summary>
public enum ConditionOperator
{
    /// <summary>Equal, ignoring case.</summary>
    Equals,

    /// <summary>Not equal, ignoring case.</summary>
    NotEquals,

    /// <summary>Contains the value, ignoring case.</summary>
    Contains,

    /// <summary>Starts with the value, ignoring case.</summary>
    StartsWith,

    /// <summary>Ends with the value, ignoring case.</summary>
    EndsWith,

    /// <summary>Has a non-empty value.</summary>
    HasValue,

    /// <summary>Is empty or missing.</summary>
    IsEmpty,

    /// <summary>Numerically greater (both sides parse as numbers).</summary>
    GreaterThan,

    /// <summary>Numerically less (both sides parse as numbers).</summary>
    LessThan,
}

/// <summary>One test on an element: <c>Level Equals "L1"</c>.</summary>
/// <param name="Field">Name, Category, Level, or a parameter name.</param>
/// <param name="Operator">How to compare.</param>
/// <param name="Value">What to compare with; unused by HasValue and IsEmpty.</param>
public sealed record ElementCondition(string Field, ConditionOperator Operator, string Value = "")
{
    /// <summary>True when <paramref name="facts"/> passes the test. A missing parameter only passes IsEmpty and NotEquals.</summary>
    public bool Matches(ElementFacts facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        var actual = facts.Get(Field);
        var expected = Value ?? string.Empty;
        const StringComparison ignore = StringComparison.CurrentCultureIgnoreCase;
        return Operator switch
        {
            ConditionOperator.Equals => actual is not null && string.Equals(actual.Trim(), expected.Trim(), ignore),
            ConditionOperator.NotEquals => actual is null || !string.Equals(actual.Trim(), expected.Trim(), ignore),
            ConditionOperator.Contains => actual is not null && actual.Contains(expected, ignore),
            ConditionOperator.StartsWith => actual is not null && actual.StartsWith(expected, ignore),
            ConditionOperator.EndsWith => actual is not null && actual.EndsWith(expected, ignore),
            ConditionOperator.HasValue => !string.IsNullOrWhiteSpace(actual),
            ConditionOperator.IsEmpty => string.IsNullOrWhiteSpace(actual),
            ConditionOperator.GreaterThan => Compare(actual, expected) is > 0,
            ConditionOperator.LessThan => Compare(actual, expected) is < 0,
            _ => false,
        };
    }

    /// <summary>"Level equals L1", for a rule card's summary.</summary>
    public string Describe() => Operator switch
    {
        ConditionOperator.HasValue => $"{Field} has a value",
        ConditionOperator.IsEmpty => $"{Field} is empty",
        _ => $"{Field} {Words(Operator)} {Value}",
    };

    private static string Words(ConditionOperator op) => op switch
    {
        ConditionOperator.Equals => "is",
        ConditionOperator.NotEquals => "is not",
        ConditionOperator.Contains => "contains",
        ConditionOperator.StartsWith => "starts with",
        ConditionOperator.EndsWith => "ends with",
        ConditionOperator.GreaterThan => ">",
        ConditionOperator.LessThan => "<",
        _ => op.ToString(),
    };

    /// <summary>Compares the leading numbers of two values ("3000 mm" vs "2500"); null when either is not a number.</summary>
    private static int? Compare(string? actual, string expected)
    {
        var a = LeadingNumber(actual);
        var b = LeadingNumber(expected);
        return a is null || b is null ? null : a.Value.CompareTo(b.Value);
    }

    /// <summary>The number a value starts with, in the current culture or the invariant one.</summary>
    internal static double? LeadingNumber(string? text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var trimmed = text.Trim();
        var end = 0;
        while (end < trimmed.Length && (char.IsDigit(trimmed[end]) || trimmed[end] is '.' or ',' or '-' or '+'))
        {
            end++;
        }

        var number = trimmed[..end];
        if (double.TryParse(number, NumberStyles.Float, CultureInfo.CurrentCulture, out var value)
            || double.TryParse(number, NumberStyles.Float, CultureInfo.InvariantCulture, out value))
        {
            return value;
        }

        return null;
    }
}
