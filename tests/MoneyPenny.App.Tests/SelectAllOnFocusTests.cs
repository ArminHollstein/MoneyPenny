using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Threading;
using MoneyPenny.App.Controls;

namespace MoneyPenny.App.Tests;

/// <summary>Das WPF-UI-Textfeld setzt beim Fokus selbst die Schreibmarke – die Markierung muss das überstehen.</summary>
public class SelectAllOnFocusTests
{
    [Fact]
    public void WpfUiTextBox_GettingFocus_SelectsWholeText()
    {
        Exception? error = null;
        var selected = -1;
        var multiLineSelected = -1;
        var returnSelected = -1;
        var thread = new Thread(() =>
        {
            try
            {
                SelectAllOnFocus.Register();
                var box = new Wpf.Ui.Controls.TextBox { Text = "1,19" };
                var other = new Wpf.Ui.Controls.TextBox { Text = "Zeile", AcceptsReturn = true };
                // Eigener Stil statt des Fensterstils der App (WPF-UI, transparent).
                var window = new Window
                {
                    Style = new Style(typeof(Window)),
                    Content = new StackPanel { Children = { box, other } }, Width = 300, Height = 200,
                    Left = -2000, ShowActivated = true, ShowInTaskbar = false, WindowStartupLocation = WindowStartupLocation.Manual,
                };
                // WPF-UI-Ressourcen am Fenster: Die der App gehören womöglich zum Thread eines anderen Tests.
                window.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ThemesDictionary { Theme = Wpf.Ui.Appearance.ApplicationTheme.Light });
                window.Resources.MergedDictionaries.Add(new Wpf.Ui.Markup.ControlsDictionary());
                window.Show();
                window.Activate();
                box.Focus();
                Flush();
                selected = box.SelectionLength;
                other.Focus();
                Flush();
                multiLineSelected = other.SelectionLength;
                // Wie Alt+Tab: Fokus verlässt die App und kehrt ohne vorheriges Element zurück.
                box.Focus();
                Flush();
                box.CaretIndex = 2;
                Keyboard.ClearFocus();
                Flush();
                box.Focus();
                Flush();
                returnSelected = box.SelectionLength;
                window.Close();
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
        Assert.Equal(4, selected);
        Assert.Equal(0, multiLineSelected);
        Assert.Equal(0, returnSelected);
    }

    private static void Flush() => Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);
}
