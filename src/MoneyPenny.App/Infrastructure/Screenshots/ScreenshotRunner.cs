using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using MoneyPenny.App.ViewModels;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.App.ViewModels.Reports;
using MoneyPenny.App.Views;
using MoneyPenny.App.Views.Pages;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Platform.Security;
using Wpf.Ui;
using Wpf.Ui.Appearance;
using Wpf.Ui.Controls;

namespace MoneyPenny.App.Infrastructure.Screenshots;

/// <summary>
/// Screenshots für die Bedienungsanleitung (<c>--screenshots &lt;Ordner&gt;</c>, nur Debug-Build mit der Beispiel-Datenbank,
/// siehe <c>build/make-screenshots.ps1</c>). Geht Seiten und Reiter der Reihe nach durch und rendert die Fenster
/// selbst – kein Bildschirmfoto, andere Fenster oder Benachrichtigungen landen also nicht im Bild. Das Anmeldefenster bekommt
/// eine Hello-Attrappe (<see cref="NoHelloVault"/>): es bietet sonst beim Öffnen Windows Hello an. Dialoge öffnet der Lauf
/// nicht wie die App (modal über <see cref="EditorLauncher"/>), sondern frei – ein offener Dialog kann so nichts blockieren.
/// </summary>
public sealed class ScreenshotRunner(IServiceProvider services, MainWindow main, string folder)
{
    /// <summary>Zeit zum Laden der Daten und für die Animationen der Diagramme.</summary>
    private static readonly TimeSpan Settle = TimeSpan.FromSeconds(2.5);

    private readonly INavigationService _navigation = services.GetRequiredService<INavigationService>();

    /// <summary>Helles Design nur für diesen Lauf – die gespeicherten Einstellungen bleiben unverändert.</summary>
    public static void UseLightTheme() => ApplicationThemeManager.Apply(ApplicationTheme.Light, WindowBackdropType.None);

    public async Task RunAsync()
    {
        Directory.CreateDirectory(folder);
        main.WindowState = WindowState.Normal;
        main.Width = 1360;
        main.Height = 880;
        await WaitAsync();

        await PageAsync("uebersicht", typeof(DashboardPage));
        await ToolTipAsync("uebersicht-verfuegbar", main.RootNavigation);
        await PageAsync("konten", typeof(AccountsPage));
        await PageAsync("buchungen", typeof(TransactionsPage));
        await PageAsync("import", typeof(ImportPage));
        await PageAsync("kategorien", typeof(CategoriesPage));
        await PageAsync("regeln", typeof(RulesPage));
        await PageAsync("depots", typeof(DepotsPage));
        await PageAsync("artikel", typeof(ArticlesPage));
        await ReportTabsAsync();
        await PageAsync("einstellungen", typeof(SettingsPage));
        await DialogsAsync();
        await LoginAsync();
    }

    /// <summary>Wie beim Start der App, aber mit <see cref="NoHelloVault"/> – der echte Hello-Speicher bleibt unberührt.</summary>
    private async Task LoginAsync()
    {
        var viewModel = new LoginViewModel(services.GetRequiredService<Application.Abstractions.IDatabaseSession>(), new NoHelloVault(),
            services.GetRequiredService<ILogger<LoginViewModel>>());
        var login = new LoginWindow(viewModel) { WindowStartupLocation = WindowStartupLocation.CenterScreen };
        try
        {
            login.Show();
            await WaitAsync(TimeSpan.FromSeconds(1.5));
            Save(login, "anmeldung");
        }
        finally
        {
            login.Close();
        }
    }

    /// <summary>„Kein Windows Hello eingerichtet“ – das Anmeldefenster zeigt dann nur das Passwortfeld und ruft Hello nie auf.</summary>
    private sealed class NoHelloVault : IHelloVault
    {
        public bool IsEnabled => false;

        public Task<bool> IsHelloSupportedAsync() => Task.FromResult(false);

        public Task<HelloUnlockResult> UnlockAsync() => Task.FromResult(new HelloUnlockResult(HelloUnlockStatus.Unavailable));

        public Task DisableAsync() => Task.CompletedTask;
    }

    /// <summary>Die wichtigsten Bearbeitungsdialoge, jeweils mit Daten aus der Beispiel-Datenbank vorbelegt.</summary>
    private async Task DialogsAsync()
    {
        var recent = await services.GetRequiredService<TransactionService>().GetRecentAsync(50);
        if (recent.FirstOrDefault(t => t.Kind == TransactionKind.Regular && t.Amount < 0) is { } booking)
        {
            await EditorAsync<TransactionEditorViewModel>("dialog-buchung", e => e.InitializeAsync(booking.Id, null));
        }
        await EditorAsync<TransferEditorViewModel>("dialog-umbuchung", e => e.InitializeAsync(null, null));
        var accounts = await services.GetRequiredService<AccountService>().GetSummariesAsync(includeArchived: false);
        if (accounts.Count > 0)
        {
            await EditorAsync<AccountEditorViewModel>("dialog-konto", e => e.InitializeAsync(accounts[0].Account.Id));
        }
        await EditorAsync<RuleEditorViewModel>("dialog-regel", e => e.InitializeAsync(null, null));
        await EditorAsync<BudgetEditorViewModel>("dialog-budget", e => e.InitializeAsync(null, DateOnly.FromDateTime(DateTime.Today)));
        // Wie EditorLauncher.EditSecurityTransactionAsync: braucht die Funktion für „Neues Wertpapier“ (hier ohne Wirkung).
        await EditorAsync("dialog-depot-transaktion", e => e.InitializeAsync(null, null, null),
            () => ActivatorUtilities.CreateInstance<SecurityTransactionEditorViewModel>(services, (Func<Task<int?>>)(() => Task.FromResult<int?>(null))));
    }

    /// <summary>
    /// Zeigt den Dialog frei (nicht modal) über dem Hauptfenster, fotografiert ihn und schließt ihn. Ein Fehler beim Vorbelegen
    /// überspringt nur dieses Bild.
    /// </summary>
    private async Task EditorAsync<T>(string name, Func<T, Task> initialize, Func<T>? create = null) where T : EditorViewModel
    {
        EditorWindow? window = null;
        try
        {
            var editor = create?.Invoke() ?? services.GetRequiredService<T>();
            await initialize(editor);
            window = new EditorWindow { DataContext = editor, Owner = main, WindowStartupLocation = WindowStartupLocation.CenterOwner };
            window.Show();
            await WaitAsync(TimeSpan.FromSeconds(1.5));
            Save(window, name);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Screenshot {name} übersprungen: {ex.Message}");
        }
        finally
        {
            window?.Close();
        }
    }

    private async Task PageAsync(string name, Type page)
    {
        _navigation.Navigate(page);
        await WaitAsync();
        Save(main, name);
    }

    /// <summary>Reihenfolge wie in <c>ReportsPage.xaml</c>.</summary>
    private async Task ReportTabsAsync()
    {
        string[] tabs = ["einnahmen-ausgaben", "kategorien", "vermoegen", "depots", "budgets", "abos", "steuern", "tags", "geldfluss"];
        _navigation.Navigate(typeof(ReportsPage));
        await WaitAsync();
        var reports = services.GetRequiredService<ReportsViewModel>();
        for (var tab = 0; tab < tabs.Length; tab++)
        {
            reports.SelectedTab = tab;
            await WaitAsync();
            Save(main, "auswertungen-" + tabs[tab]);
        }
    }

    private static Task WaitAsync(TimeSpan? delay = null) => Task.Delay(delay ?? Settle);

    /// <summary>Rendert den Fensterinhalt auf dem Hintergrund des Designs (Mica wäre im Bild durchsichtig).</summary>
    /// <summary>
    /// Öffnet den Tooltip der Kachel „Verfügbar“ (die Schaltfläche mit dem Befehl <c>OpenRecurringCommand</c>), fotografiert ihn
    /// und schließt ihn wieder. Fehlt die Kachel (kein Girokonto), entfällt das Bild.
    /// </summary>
    private async Task ToolTipAsync(string name, DependencyObject root)
    {
        var button = Descendants(root).OfType<System.Windows.Controls.Button>()
            .FirstOrDefault(b => b.Command is { } command && b.DataContext is ViewModels.DashboardViewModel vm && command == vm.OpenRecurringCommand);
        if (button?.ToolTip is not System.Windows.Controls.ToolTip tip)
        {
            return;
        }
        tip.PlacementTarget = button;
        tip.IsOpen = true;
        await WaitAsync(TimeSpan.FromSeconds(1));
        Save(tip, tip, name);
        tip.IsOpen = false;
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var descendant in Descendants(child))
            {
                yield return descendant;
            }
        }
    }

    private void Save(Window window, string name)
    {
        if (window.Content is FrameworkElement root)
        {
            window.UpdateLayout();
            Save(root, window, name);
        }
    }

    private void Save(FrameworkElement root, Visual dpiSource, string name)
    {
        var size = new Size(root.ActualWidth, root.ActualHeight);
        var dpi = VisualTreeHelper.GetDpi(dpiSource);
        var visual = new DrawingVisual();
        using (var context = visual.RenderOpen())
        {
            var background = System.Windows.Application.Current.TryFindResource("ApplicationBackgroundBrush") as Brush ?? Brushes.White;
            context.DrawRectangle(background, null, new Rect(size));
            context.DrawRectangle(new VisualBrush(root), null, new Rect(size));
        }
        var bitmap = new RenderTargetBitmap((int)Math.Ceiling(size.Width * dpi.DpiScaleX), (int)Math.Ceiling(size.Height * dpi.DpiScaleY),
            dpi.PixelsPerInchX, dpi.PixelsPerInchY, PixelFormats.Pbgra32);
        bitmap.Render(visual);

        var encoder = new PngBitmapEncoder();
        encoder.Frames.Add(BitmapFrame.Create(bitmap));
        using var file = File.Create(Path.Combine(folder, name + ".png"));
        encoder.Save(file);
    }
}
