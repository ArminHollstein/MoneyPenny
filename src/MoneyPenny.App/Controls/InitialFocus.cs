using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Erster Fokus beim Öffnen: in Dialogen das mit <c>InitialFocus.IsInitial="True"</c> markierte Feld, sonst das erste
/// Eingabefeld in Lesereihenfolge, sonst den übergebenen Ersatz (z. B. den Hauptbutton); auf Seiten nur das markierte Feld.
/// </summary>
public static class InitialFocus
{
    public static readonly DependencyProperty IsInitialProperty = DependencyProperty.RegisterAttached(
        "IsInitial", typeof(bool), typeof(InitialFocus), new PropertyMetadata(false));

    public static bool GetIsInitial(DependencyObject element) => (bool)element.GetValue(IsInitialProperty);

    public static void SetIsInitial(DependencyObject element, bool value) => element.SetValue(IsInitialProperty, value);

    public static void FocusInitial(DependencyObject content, params UIElement?[] fallbacks)
    {
        var candidates = Usable(content).ToList();
        var target = candidates.FirstOrDefault(GetIsInitial)
            ?? candidates.FirstOrDefault(IsInputField)
            ?? fallbacks.FirstOrDefault(f => f is not null && IsUsable(f));
        if (target is not null)
        {
            Focus(target);
        }
    }

    /// <summary>Nur das markierte Feld, ohne Automatik – nicht jede Seite hat ein sinnvolles erstes Feld (z. B. die Übersicht).</summary>
    public static void FocusMarked(DependencyObject root)
    {
        if (Usable(root).FirstOrDefault(GetIsInitial) is { } target)
        {
            Focus(target);
        }
    }

    /// <summary>Sichtbare, aktive Elemente in Lesereihenfolge (Tiefensuche); verborgene Zweige werden übersprungen.</summary>
    private static IEnumerable<UIElement> Usable(DependencyObject node)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
        {
            if (VisualTreeHelper.GetChild(node, i) is not UIElement { IsVisible: true, IsEnabled: true } child)
            {
                continue;
            }
            yield return child;
            foreach (var descendant in Usable(child))
            {
                yield return descendant;
            }
        }
    }

    private static bool IsUsable(UIElement element) => element is { IsVisible: true, IsEnabled: true };

    private static bool IsInputField(UIElement element) => element switch
    {
        TextBoxBase box => !box.IsReadOnly && box.Focusable,
        PasswordBox or ComboBox or CategoryPicker => true,
        _ => false,
    };

    private static void Focus(UIElement target)
    {
        switch (target)
        {
            case CategoryPicker picker:
                picker.FocusSelection();
                break;
            case TextBox box:
                box.Focus();
                box.SelectAll();
                break;
            default:
                target.Focus();
                break;
        }
    }
}
