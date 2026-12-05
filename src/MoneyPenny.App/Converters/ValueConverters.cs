using System.Globalization;
using System.Windows;
using System.Windows.Data;
using System.Windows.Media;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.App.Converters;

/// <summary>decimal → "1.234,56 €"; mit <see cref="Signed"/> zusätzlich "+" bei positiven Beträgen.</summary>
public sealed class MoneyConverter : IValueConverter
{
    public bool Signed { get; set; }

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        decimal d => MoneyFormat.Format(d, Signed),
        _ => "",
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Vorzeichen eines Betrags als "pos"/"neg"/"zero" – für Farb-Trigger in Styles.</summary>
public sealed class SignConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value switch
    {
        decimal d when d > 0 => "pos",
        decimal d when d < 0 => "neg",
        _ => "zero",
    };

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class HexToBrushConverter : IValueConverter
{
    private static readonly Brush Fallback = new SolidColorBrush(Color.FromRgb(0x7F, 0x84, 0x8E));

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture)
    {
        if (value is not string hex || string.IsNullOrWhiteSpace(hex))
        {
            return Fallback;
        }
        try
        {
            var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            if (parameter is string opacity && double.TryParse(opacity, CultureInfo.InvariantCulture, out var o))
            {
                brush.Opacity = o;
            }
            brush.Freeze();
            return brush;
        }
        catch (FormatException)
        {
            return Fallback;
        }
    }

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Sichtbar, wenn der Wert nicht null, nicht leer und nicht 0 ist; mit Parameter "invert" umgekehrt.</summary>
public sealed class HasValueToVisibilityConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        HasValueToBoolConverter.HasValue(value) ^ parameter is "invert" ? Visibility.Visible : Visibility.Collapsed;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class HasValueToBoolConverter : IValueConverter
{
    public static bool HasValue(object? value) => value switch
    {
        null => false,
        string s => !string.IsNullOrWhiteSpace(s),
        int i => i != 0,
        decimal d => d != 0,
        bool b => b,
        System.Collections.ICollection c => c.Count > 0,
        _ => true,
    };

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        HasValue(value) ^ parameter is "invert";

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class AccountTypeToSymbolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is AccountType type ? DisplayNames.IconOf(type) : Wpf.Ui.Controls.SymbolRegular.Wallet24;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

public sealed class InverseBoolConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => value is not true;
}

/// <summary>double → linker Einzug (Thickness) für hierarchische Listen.</summary>
public sealed class IndentConverter : IValueConverter
{
    public static IndentConverter Instance { get; } = new();

    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        new Thickness(value is double d ? d : 0, 0, 0, 0);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) => Binding.DoNothing;
}

/// <summary>Vergleicht den gebundenen Wert mit dem Parameter – für RadioButtons/Farbauswahl.</summary>
public sealed class EqualsConverter : IValueConverter
{
    public object Convert(object? value, Type targetType, object? parameter, CultureInfo culture) => Equals(value, parameter);

    public object ConvertBack(object? value, Type targetType, object? parameter, CultureInfo culture) =>
        value is true ? parameter! : Binding.DoNothing;
}
