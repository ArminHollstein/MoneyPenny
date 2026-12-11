using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Markiert den Inhalt eines einzeiligen Textfelds, sobald es den Fokus bekommt – per Tab wie per Klick –, damit Tippen
/// den Wert ersetzt. Mehrzeilige Felder (Verwendungszweck, Notizen) behalten die Schreibmarke an der Klickstelle.
/// Gilt app-weit über Class Handler.
/// </summary>
public static class SelectAllOnFocus
{
    /// <summary>Einmal beim Start aufrufen.</summary>
    public static void Register()
    {
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.GotKeyboardFocusEvent, new KeyboardFocusChangedEventHandler(OnGotFocus));
        EventManager.RegisterClassHandler(typeof(TextBox), UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(OnMouseDown));
    }

    private static bool Applies(TextBox box) => !box.AcceptsReturn && !box.IsReadOnly;

    private static void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox box && Applies(box))
        {
            box.SelectAll();
        }
    }

    /// <summary>
    /// Der erste Klick in ein Feld ohne Fokus setzt sonst die Schreibmarke und hebt die Markierung wieder auf. Er setzt deshalb
    /// nur den Fokus; weitere Klicks verhalten sich wie gewohnt.
    /// </summary>
    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox box && Applies(box) && !box.IsKeyboardFocusWithin)
        {
            box.Focus();
            e.Handled = true;
        }
    }
}
