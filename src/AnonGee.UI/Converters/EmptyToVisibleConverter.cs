using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AnonGee.UI.Converters;

/// <summary>
/// Visible when the bound string is empty (placeholder text in search boxes). With
/// <see cref="Invert"/>, the reverse: visible only when there is text (optional tags, details).
/// </summary>
[ValueConversion(typeof(string), typeof(Visibility))]
public sealed class EmptyToVisibleConverter : IValueConverter
{
    /// <summary>Show when the string has text instead of when it is empty.</summary>
    public bool Invert { get; set; }

    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) != Invert ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
