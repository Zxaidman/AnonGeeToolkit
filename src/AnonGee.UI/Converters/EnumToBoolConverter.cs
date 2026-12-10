using System.Globalization;
using System.Windows.Data;

namespace AnonGee.UI.Converters;

/// <summary>
/// Binds a group of radio buttons (or <c>TagRadio</c> chips) to one enum property:
/// <c>IsChecked="{Binding Case, Converter={StaticResource EnumToBool}, ConverterParameter=Upper}"</c>.
/// </summary>
/// <remarks>
/// Checking a button sets the property to the button's value; unchecking does nothing, so
/// the group's other button setting the value is the only way it changes.
/// </remarks>
public sealed class EnumToBoolConverter : IValueConverter
{
    /// <inheritdoc />
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && parameter is not null
        && string.Equals(value.ToString(), parameter.ToString(), StringComparison.Ordinal);

    /// <inheritdoc />
    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        ArgumentNullException.ThrowIfNull(targetType);
        var enumType = Nullable.GetUnderlyingType(targetType) ?? targetType;
        return value is true && parameter is not null && enumType.IsEnum
            ? Enum.Parse(enumType, parameter.ToString()!)
            : Binding.DoNothing;
    }
}
