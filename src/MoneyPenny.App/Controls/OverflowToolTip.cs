using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Zeigt den vollständigen Wert abgeschnittener Textfelder und Texte (<c>TextTrimming</c>) im Tooltip, über dem bisherigen
/// Hinweistext. Gilt app-weit über Class Handler: Beim Betreten mit der Maus wird geprüft, ob der Text hineinpasst, beim
/// Verlassen der ursprüngliche Tooltip (auch eine Bindung) wiederhergestellt.
/// </summary>
public static class OverflowToolTip
{
    private const double Tolerance = 0.5;
    private const double ToolTipMaxWidth = 420;

    private static readonly DependencyProperty SavedProperty = DependencyProperty.RegisterAttached(
        "Saved", typeof(SavedToolTip), typeof(OverflowToolTip), new PropertyMetadata(null));

    /// <summary>Hülle für den lokalen Wert: Eine <c>BindingExpression</c> direkt als Wert einer anderen Property zu setzen, würde sie dort anhängen.</summary>
    private sealed record SavedToolTip(object LocalValue);

    /// <summary>Einmal beim Start aufrufen.</summary>
    public static void Register()
    {
        foreach (var type in new[] { typeof(TextBox), typeof(TextBlock) })
        {
            EventManager.RegisterClassHandler(type, UIElement.MouseEnterEvent, new MouseEventHandler(OnMouseEnter));
            EventManager.RegisterClassHandler(type, UIElement.MouseLeaveEvent, new MouseEventHandler(OnMouseLeave));
        }
    }

    private static void OnMouseEnter(object sender, MouseEventArgs e)
    {
        var element = (FrameworkElement)sender;
        if (element.GetValue(SavedProperty) is not null || CutOffText(element) is not { } value)
        {
            return;
        }
        var hint = EffectiveToolTip(element);
        if (hint is not (null or string) || hint as string == value || !TrySave(element))
        {
            return;
        }
        element.ToolTip = Compose(value, hint as string);
    }

    private static void OnMouseLeave(object sender, MouseEventArgs e) => Restore((FrameworkElement)sender);

    private static string? CutOffText(FrameworkElement element) => element switch
    {
        TextBox box when IsCutOff(box) => box.Text,
        TextBlock block when IsCutOff(block) => block.Text,
        _ => null,
    };

    private static bool IsCutOff(TextBox box) =>
        box.Text.Length > 0
        && (box.ExtentWidth > box.ViewportWidth + Tolerance || box.ExtentHeight > box.ViewportHeight + Tolerance);

    private static bool IsCutOff(TextBlock block)
    {
        var available = block.ActualWidth - block.Padding.Left - block.Padding.Right;
        if (block.TextTrimming == TextTrimming.None || string.IsNullOrEmpty(block.Text) || available <= 0)
        {
            return false;
        }
        var text = Measure(block);
        if (block.TextWrapping == TextWrapping.NoWrap)
        {
            return text.Width > available + Tolerance;
        }
        text.MaxTextWidth = available;
        return text.Height > block.ActualHeight - block.Padding.Top - block.Padding.Bottom + Tolerance;
    }

    private static FormattedText Measure(TextBlock block) => new(
        block.Text, CultureInfo.CurrentUICulture, block.FlowDirection,
        new Typeface(block.FontFamily, block.FontStyle, block.FontWeight, block.FontStretch),
        block.FontSize, Brushes.Black, VisualTreeHelper.GetDpi(block).PixelsPerDip);

    /// <summary>
    /// Der Tooltip, den WPF ohne Eingriff zeigen würde: der eigene oder der des nächsten Vorfahren. Ein eigener Tooltip am
    /// Text verdeckt den des Vorfahren (z. B. eines Knopfs), deshalb muss dessen Hinweis mit hinein.
    /// </summary>
    private static object? EffectiveToolTip(DependencyObject element)
    {
        for (var node = element; node is not null; node = ParentOf(node))
        {
            if (node is FrameworkElement { ToolTip: { } toolTip })
            {
                return toolTip;
            }
        }
        return null;
    }

    private static DependencyObject? ParentOf(DependencyObject node) =>
        node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node);

    private static bool TrySave(FrameworkElement element)
    {
        var local = element.ReadLocalValue(FrameworkElement.ToolTipProperty);
        if (local is Expression and not BindingExpressionBase)
        {
            return false;
        }
        element.SetValue(SavedProperty, new SavedToolTip(local));
        return true;
    }

    private static void Restore(FrameworkElement element)
    {
        if (element.GetValue(SavedProperty) is not SavedToolTip saved)
        {
            return;
        }
        element.ClearValue(SavedProperty);
        switch (saved.LocalValue)
        {
            case BindingExpressionBase expression:
                BindingOperations.SetBinding(element, FrameworkElement.ToolTipProperty, expression.ParentBindingBase);
                break;
            case var unset when unset == DependencyProperty.UnsetValue:
                element.ClearValue(FrameworkElement.ToolTipProperty);
                break;
            case var value:
                element.SetValue(FrameworkElement.ToolTipProperty, value);
                break;
        }
    }

    private static StackPanel Compose(string value, string? hint)
    {
        var panel = new StackPanel { MaxWidth = ToolTipMaxWidth };
        panel.Children.Add(new TextBlock { Text = value, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
        if (!string.IsNullOrEmpty(hint))
        {
            panel.Children.Add(new TextBlock { Text = hint, Margin = new Thickness(0, 4, 0, 0), TextWrapping = TextWrapping.Wrap });
        }
        return panel;
    }
}
