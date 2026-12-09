using System.Globalization;
using System.Windows;
using System.Windows.Data;

namespace FmEditor.App;

/// <summary>true → Visible, false → Collapsed. Pass ConverterParameter="Invert" to flip.</summary>
public sealed class BoolToVisibilityConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture)
    {
        bool visible = value is true;
        if (parameter is "Invert") visible = !visible;
        return visible ? Visibility.Visible : Visibility.Collapsed;
    }

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        throw new NotSupportedException();
}

/// <summary>Binds a RadioButton's IsChecked to a bool: checked when the bool equals ConverterParameter ("True"/"False").</summary>
public sealed class BoolEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture) =>
        value is bool b && bool.TryParse(parameter as string, out var expected) && b == expected;

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && bool.TryParse(parameter as string, out var expected) ? expected : Binding.DoNothing;
}

/// <summary>Two-way: a RadioButton is checked when the bound enum equals ConverterParameter (e.g. "Clubs").</summary>
public sealed class ModeEqualsConverter : IValueConverter
{
    public object Convert(object value, Type targetType, object? parameter, CultureInfo culture) =>
        value is not null && string.Equals(value.ToString(), parameter as string, StringComparison.Ordinal);

    public object ConvertBack(object value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true && parameter is string name ? Enum.Parse(targetType, name) : Binding.DoNothing;
}
