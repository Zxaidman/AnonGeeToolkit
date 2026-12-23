using System.Globalization;
using System.Windows.Data;
using AnonGee.Core.Bulk;

namespace AnonGee.UI.Converters;

/// <summary>Shows a <see cref="ConditionOperator"/> in plain words: Equals as "is", HasValue as "has a value".</summary>
[ValueConversion(typeof(ConditionOperator), typeof(string))]
public sealed class ConditionOperatorTextConverter : IValueConverter
{
    /// <summary>The words for <paramref name="op"/>.</summary>
    public static string Text(ConditionOperator op) => op switch
    {
        ConditionOperator.Equals => "is",
        ConditionOperator.NotEquals => "is not",
        ConditionOperator.Contains => "contains",
        ConditionOperator.StartsWith => "starts with",
        ConditionOperator.EndsWith => "ends with",
        ConditionOperator.HasValue => "has a value",
        ConditionOperator.IsEmpty => "is empty",
        ConditionOperator.GreaterThan => "is more than",
        ConditionOperator.LessThan => "is less than",
        _ => op.ToString(),
    };

    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is ConditionOperator op ? Text(op) : string.Empty;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException("Operator words are shown only.");
}
