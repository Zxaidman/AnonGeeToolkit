using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace AnonGee.UI.Converters;

/// <summary>Visible when the bound string is empty. Shows placeholder text in search boxes.</summary>
[ValueConversion(typeof(string), typeof(Visibility))]
public sealed class EmptyToVisibleConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object value, Type targetType, object parameter, CultureInfo culture) =>
        string.IsNullOrEmpty(value as string) ? Visibility.Visible : Visibility.Collapsed;

    /// <inheritdoc />
    public object ConvertBack(object value, Type targetType, object parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}
