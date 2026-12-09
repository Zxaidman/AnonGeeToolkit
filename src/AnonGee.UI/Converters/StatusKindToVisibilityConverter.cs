using System.Globalization;
using System.Windows;
using System.Windows.Data;
using AnonGee.UI.Status;

namespace AnonGee.UI.Converters;

/// <summary>
/// Visible when the bound <see cref="StatusKind"/> equals the converter parameter
/// ("Info", "Success" or "Error"); collapsed otherwise. Drives the three footer badges.
/// </summary>
[ValueConversion(typeof(StatusKind), typeof(Visibility))]
public sealed class StatusKindToVisibilityConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        value is StatusKind kind
        && parameter is string wanted
        && Enum.TryParse<StatusKind>(wanted, ignoreCase: true, out var expected)
        && kind == expected
            ? Visibility.Visible
            : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
