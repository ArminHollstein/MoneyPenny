using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Meldet den Eintrag eines <see cref="ItemsControl"/> unter der Maus an das ViewModel (<c>null</c>, sobald sie die Liste
/// verlässt). <c>IsMouseOver</c> ist schreibgeschützt und lässt sich nicht binden.
/// </summary>
public static class HoverSync
{
    /// <summary>
    /// Vorgabewert ungleich <c>null</c>: Ist die gebundene Property anfangs <c>null</c>, meldet WPF sonst keine Änderung und die
    /// Maus-Handler würden nie angemeldet.
    /// </summary>
    private static readonly object NotBound = new();

    public static readonly DependencyProperty HoveredItemProperty = DependencyProperty.RegisterAttached(
        "HoveredItem", typeof(object), typeof(HoverSync),
        new FrameworkPropertyMetadata(NotBound, FrameworkPropertyMetadataOptions.BindsTwoWayByDefault, OnHoveredItemChanged));

    public static object? GetHoveredItem(DependencyObject element) => element.GetValue(HoveredItemProperty);

    public static void SetHoveredItem(DependencyObject element, object? value) => element.SetValue(HoveredItemProperty, value);

    private static void OnHoveredItemChanged(DependencyObject d, DependencyPropertyChangedEventArgs e)
    {
        if (d is not ItemsControl list || e.OldValue != NotBound)
        {
            return;
        }
        list.MouseMove += OnMouseMove;
        list.MouseLeave += OnMouseLeave;
    }

    private static void OnMouseMove(object sender, MouseEventArgs e)
    {
        var list = (ItemsControl)sender;
        Report(list, ItemUnder(list, e.OriginalSource));
    }

    private static void OnMouseLeave(object sender, MouseEventArgs e) => Report((ItemsControl)sender, null);

    /// <summary>Zwischen den Einträgen liegt der DataContext der Liste selbst – das zählt als kein Eintrag.</summary>
    private static object? ItemUnder(ItemsControl list, object source)
    {
        var context = source switch
        {
            FrameworkElement element => element.DataContext,
            FrameworkContentElement element => element.DataContext,
            _ => null,
        };
        return context is not null && list.Items.Contains(context) ? context : null;
    }

    private static void Report(ItemsControl list, object? item)
    {
        if (!Equals(GetHoveredItem(list), item))
        {
            // SetCurrentValue statt SetValue, damit die Bindung erhalten bleibt.
            list.SetCurrentValue(HoveredItemProperty, item);
        }
    }
}
