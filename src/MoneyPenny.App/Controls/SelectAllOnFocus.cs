using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;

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

    /// <summary>
    /// Nur bei einem Wechsel innerhalb der App (Tab, Dialog). Kommt der Fokus von außen zurück (Alt+Tab, Fenster wieder aktiv),
    /// ist <c>OldFocus</c> leer – dann bleibt die Schreibmarke, wo sie war.
    /// </summary>
    private static void OnGotFocus(object sender, KeyboardFocusChangedEventArgs e)
    {
        if (sender is TextBox box && Applies(box) && e.OldFocus is not null)
        {
            SelectAllAfterFocus(box);
        }
    }

    /// <summary>
    /// Der erste Klick in ein Feld ohne Fokus setzt sonst die Schreibmarke und hebt die Markierung wieder auf. Er setzt deshalb
    /// nur den Fokus und markiert; weitere Klicks verhalten sich wie gewohnt.
    /// </summary>
    private static void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (sender is TextBox box && Applies(box) && !box.IsKeyboardFocusWithin)
        {
            box.Focus();
            SelectAllAfterFocus(box);
            e.Handled = true;
        }
    }

    /// <summary>Erst danach: Das WPF-UI-Textfeld setzt beim Fokus selbst die Schreibmarke ans Ende und höbe die Markierung auf.</summary>
    private static void SelectAllAfterFocus(TextBox box) =>
        box.Dispatcher.BeginInvoke(DispatcherPriority.Input, () =>
        {
            if (box.IsKeyboardFocusWithin)
            {
                box.SelectAll();
            }
        });
}
