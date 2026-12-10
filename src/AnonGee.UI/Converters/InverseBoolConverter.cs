using System.Globalization;
using System.Windows.Data;

namespace AnonGee.UI.Converters;

/// <summary>Negates a bool, for example <c>IsEnabled="{Binding IsBusy, Converter=...}"</c>.</summary>
public sealed class InverseBoolConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}
