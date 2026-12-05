using System.Windows;

namespace MoneyPenny.App.Converters;

/// <summary>Reicht den DataContext an Elemente außerhalb des Visual Trees weiter (z. B. DataGrid-Spalten).</summary>
public sealed class BindingProxy : Freezable
{
    public static readonly DependencyProperty DataProperty =
        DependencyProperty.Register(nameof(Data), typeof(object), typeof(BindingProxy));

    public object? Data
    {
        get => GetValue(DataProperty);
        set => SetValue(DataProperty, value);
    }

    protected override Freezable CreateInstanceCore() => new BindingProxy();
}
