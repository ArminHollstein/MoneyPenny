using System.Windows;
using Microsoft.Extensions.Logging;
using Microsoft.Win32;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.App.Views;
using Wpf.Ui;
using Wpf.Ui.Controls;
using MessageBox = Wpf.Ui.Controls.MessageBox;
using MessageBoxResult = Wpf.Ui.Controls.MessageBoxResult;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Dialoge und Meldungen; jede angezeigte Meldung landet auch im Meldungsverlauf und im Protokoll.</summary>
public sealed class DialogService(ISnackbarService snackbar, MessageLog messages, ILogger<DialogService> log)
{
    private static readonly TimeSpan SnackbarDuration = TimeSpan.FromSeconds(4);

    /// <summary>Längere Hinweise, Warnungen und Fehler bleiben stehen, bis sie weggeklickt werden – praktisch unbegrenzt.</summary>
    private static readonly TimeSpan UntilClosed = TimeSpan.FromHours(1);

    /// <summary>Ab dieser Länge ist eine Meldung in wenigen Sekunden nicht mehr zu lesen.</summary>
    private const int LongMessageLength = 90;

    public bool ShowEditor(EditorViewModel editor)
    {
        // Aktives Fenster als Besitzer, damit ein Dialog aus einem Dialog heraus (z. B. "Neue Kategorie") davor bleibt.
        var app = System.Windows.Application.Current;
        var window = new EditorWindow
        {
            DataContext = editor,
            Owner = app.Windows.OfType<Window>().FirstOrDefault(w => w.IsActive) ?? app.MainWindow,
        };
        return window.ShowDialog() == true;
    }

    public async Task<bool> ConfirmAsync(string title, string message, string confirmText, bool destructive = false)
    {
        var box = new MessageBox
        {
            Title = title,
            Content = message,
            PrimaryButtonText = confirmText,
            PrimaryButtonAppearance = destructive ? ControlAppearance.Danger : ControlAppearance.Primary,
            CloseButtonText = "_Abbrechen",
            MaxWidth = 480,
        };
        box.Loaded += (_, _) => FocusButton(box, destructive ? box.CloseButtonText : box.PrimaryButtonText);
        return await box.ShowDialogAsync() == MessageBoxResult.Primary;
    }

    /// <summary>Bei Löschrückfragen steht der Fokus auf „Abbrechen“, damit ein versehentliches Enter nichts löscht.</summary>
    private static void FocusButton(DependencyObject root, string text) =>
        Descendants(root).OfType<System.Windows.Controls.Button>().FirstOrDefault(b => Equals(b.Content, text))?.Focus();

    private static IEnumerable<DependencyObject> Descendants(DependencyObject node)
    {
        for (var i = 0; i < System.Windows.Media.VisualTreeHelper.GetChildrenCount(node); i++)
        {
            var child = System.Windows.Media.VisualTreeHelper.GetChild(node, i);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    /// <param name="action">Folgeschritt, z. B. „Anzeigen“ für die betroffenen Buchungen – auch später im Meldungsverlauf.</param>
    public void ShowSuccess(string message, MessageAction? action = null)
    {
        log.LogInformation("Meldung: {Message}", message);
        messages.Add(MessageKind.Success, "Erledigt", message, action);
        Show("Erledigt", message, ControlAppearance.Success, SymbolRegular.CheckmarkCircle24, SnackbarDuration, action);
    }

    public void ShowInfo(string title, string message, MessageAction? action = null)
    {
        log.LogInformation("Hinweis „{Title}“: {Message}", title, message);
        messages.Add(MessageKind.Info, title, message, action);
        Show(title, message, ControlAppearance.Secondary, SymbolRegular.Info24, SnackbarDuration, action);
    }

    public void ShowWarning(string title, string message, MessageAction? action = null)
    {
        log.LogWarning("Warnung „{Title}“: {Message}", title, message);
        messages.Add(MessageKind.Warning, title, message, action);
        Show(title, message, ControlAppearance.Caution, SymbolRegular.Warning24, SnackbarDuration * 2, action);
    }

    public void ShowError(string message)
    {
        log.LogWarning("Fehlermeldung: {Message}", message);
        messages.Add(MessageKind.Error, "Das hat nicht geklappt", message);
        Show("Das hat nicht geklappt", message, ControlAppearance.Danger, SymbolRegular.ErrorCircle24, SnackbarDuration * 2);
    }

    /// <summary>
    /// Zeigt die Meldung sofort und ersetzt eine noch sichtbare – die Warteschlange von WPF-UI würde neue Meldungen sonst
    /// hinter einer stehenbleibenden zurückhalten. Kurze Meldungen verschwinden von selbst, lange bleiben, bis sie
    /// geschlossen werden. Ersetzte Meldungen bleiben im Meldungsverlauf nachlesbar.
    /// </summary>
    private void Show(string title, string message, ControlAppearance appearance, SymbolRegular icon, TimeSpan shortDuration,
        MessageAction? action = null)
    {
        if (snackbar.GetSnackbarPresenter() is not { } presenter)
        {
            return;
        }
        var bar = new Snackbar(presenter)
        {
            Title = title,
            Appearance = appearance,
            Icon = new SymbolIcon(icon),
            // Mit Folgeschritt mindestens so lange, dass man ihn anklicken kann.
            Timeout = message.Length > LongMessageLength ? UntilClosed : action is null ? shortDuration : SnackbarDuration * 3,
            IsCloseButtonEnabled = true,
        };
        bar.Content = action is null ? message : ContentWithAction(message, action, presenter);
        _ = presenter.ImmediatelyDisplay(bar);
    }

    /// <summary>Meldungstext mit Schaltfläche für den Folgeschritt; ein Klick schließt die Meldung.</summary>
    private static UIElement ContentWithAction(string message, MessageAction action, SnackbarPresenter presenter)
    {
        var button = new Wpf.Ui.Controls.Button { Content = action.Text, Margin = new Thickness(12, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
        button.Click += async (_, _) =>
        {
            await presenter.HideCurrent();
            await action.Execute();
        };
        var panel = new System.Windows.Controls.DockPanel();
        System.Windows.Controls.DockPanel.SetDock(button, System.Windows.Controls.Dock.Right);
        panel.Children.Add(button);
        panel.Children.Add(new System.Windows.Controls.TextBlock { Text = message, TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center });
        return panel;
    }

    public string? AskOpenFile(string title, string filter, string? initialFolder = null)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true };
        if (initialFolder is not null && System.IO.Directory.Exists(initialFolder))
        {
            dialog.InitialDirectory = initialFolder;
        }
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null;
    }

    /// <summary>Mehrfachauswahl; <c>null</c> bei Abbruch.</summary>
    public IReadOnlyList<string>? AskOpenFiles(string title, string filter)
    {
        var dialog = new OpenFileDialog { Title = title, Filter = filter, CheckFileExists = true, Multiselect = true };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileNames : null;
    }

    public string? AskSaveFile(string title, string fileName, string filter, string? initialFolder)
    {
        var dialog = new SaveFileDialog
        {
            Title = title,
            FileName = fileName,
            Filter = filter,
            InitialDirectory = initialFolder ?? Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments),
            OverwritePrompt = true,
        };
        return dialog.ShowDialog(System.Windows.Application.Current.MainWindow) == true ? dialog.FileName : null;
    }
}
