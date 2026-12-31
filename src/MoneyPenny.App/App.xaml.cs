using System.Globalization;
using System.Windows;
using System.Windows.Markup;
using System.Windows.Threading;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.Infrastructure.Security;
using MoneyPenny.App.ViewModels;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.App.ViewModels.Reports;
using MoneyPenny.App.Views;
using MoneyPenny.App.Views.Pages;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Application.Navigation;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Rules;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Data;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;
using MoneyPenny.Import.Prices;
using MoneyPenny.Platform;
using MoneyPenny.Platform.Logging;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using ThemeService = MoneyPenny.App.Infrastructure.ThemeService;

namespace MoneyPenny.App;

public partial class App
{
    private IHost? _host;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        UseGermanCulture();
        Controls.OverflowToolTip.Register();
        Controls.SelectAllOnFocus.Register();

        _host = BuildHost(StartupOptions.Parse(e.Args));
        var services = _host.Services;
        LogStartup(services);
        AppDomain.CurrentDomain.UnhandledException += (_, args) => Log?.LogCritical(args.ExceptionObject as Exception, "Absturz außerhalb der Oberfläche");
        TaskScheduler.UnobservedTaskException += (_, args) => Log?.LogError(args.Exception, "Unbeobachteter Fehler in einer Hintergrundaufgabe");

        services.GetRequiredService<AppSettingsStore>().Load();
        var themes = services.GetRequiredService<ThemeService>();
        themes.ApplyCurrent();

        if (services.GetRequiredService<StartupOptions>().ScreenshotFolder is { } screenshotFolder)
        {
            await TakeScreenshotsAsync(services, screenshotFolder);
            Shutdown();
            return;
        }

        if (!await TryDevUnlockAsync(services))
        {
            var login = services.GetRequiredService<LoginWindow>();
            themes.Attach(login);
            if (login.ShowDialog() != true)
            {
                Shutdown();
                return;
            }
        }

        Controls.CategoryPicker.CreateHandler = services.GetRequiredService<EditorLauncher>().CreateCategoryAsync;

        var main = services.GetRequiredService<MainWindow>();
        themes.Attach(main);
        MainWindow = main;
        ShutdownMode = ShutdownMode.OnMainWindowClose;
        main.Show();
        services.GetRequiredService<AppLock>().Start(main);
        ReportUpdateCopy(services);
        _ = services.GetRequiredService<PendingReminder>().CheckAsync();
#if !DEBUG
        // Entwicklungsstände haben keine Release-Version; geprüft wird dort nur über „Nach Updates suchen“.
        _ = services.GetRequiredService<Infrastructure.Updates.UpdateChecker>().CheckOnStartupAsync();
#endif
        services.GetRequiredService<Infrastructure.Receipts.ReceiptInbox>().Restart();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        Log?.LogInformation("MoneyPenny beendet");
        _host?.Dispose();
        base.OnExit(e);
    }

    private static IHost BuildHost(StartupOptions options)
    {
        var builder = Host.CreateApplicationBuilder(new HostApplicationBuilderSettings { DisableDefaults = true });
        var services = builder.Services;

        var logging = new FileLoggerProvider(AppPaths.LogFolder);
        services.AddSingleton(logging);
        builder.Logging.ClearProviders().AddProvider(logging).SetMinimumLevel(LogLevel.Information).AddFilter("Microsoft", LogLevel.Warning);
        services.AddMoneyPennyApp(options);

        return builder.Build();
    }

    /// <summary>
    /// Nur im Debug-Build und nur mit <c>MONEYPENNY_DEV_PASSWORD</c> (Beispiel-Datenbank, siehe <c>build/make-screenshots.ps1</c>):
    /// kein Login-Fenster, kein Windows Hello, keine Sperre, kein Bon-Ordner – nur die Seiten fotografieren und beenden.
    /// </summary>
    private async Task TakeScreenshotsAsync(IServiceProvider services, string folder)
    {
        if (!await TryDevUnlockAsync(services))
        {
            Log?.LogWarning("Screenshots übersprungen: nur im Debug-Build mit MONEYPENNY_DEV_PASSWORD");
            return;
        }
        Infrastructure.Screenshots.ScreenshotRunner.UseLightTheme();
        Controls.CategoryPicker.CreateHandler = services.GetRequiredService<EditorLauncher>().CreateCategoryAsync;
        var main = services.GetRequiredService<MainWindow>();
        MainWindow = main;
        main.Show();
        var only = services.GetRequiredService<StartupOptions>().ScreenshotsOnly;
        await new Infrastructure.Screenshots.ScreenshotRunner(services, main, folder, only).RunAsync();
        Log?.LogInformation("Screenshots gespeichert in {Folder}", folder);
    }

    /// <summary>Nach einem Update mit Datenbankänderung oder dem Einspielen eines Backups sagen, wo der vorherige Stand liegt.</summary>
    private void ReportUpdateCopy(IServiceProvider services)
    {
        var dialogs = services.GetRequiredService<DialogService>();
        if (services.GetRequiredService<StartupOptions>().RestoredSafetyCopy is { } restored)
        {
            dialogs.ShowInfo("Backup eingespielt",
                $"Das Backup ist eingespielt. Der Stand davor ist gesichert unter {restored} (die letzten drei Sicherungen bleiben erhalten).",
                Explorer.ShowFileAction(restored));
        }
        var session = services.GetRequiredService<Application.Abstractions.IDatabaseSession>();
        if (session.LastUpdateCopy is { } copy)
        {
            Log?.LogInformation("Vor der Datenbankänderung gesichert: {Copy}", copy);
            dialogs.ShowInfo("Datenbank aktualisiert",
                $"Dieses Update hat die Datenbank angepasst. Der vorherige Stand ist gesichert unter {copy} (die letzten drei Sicherungen bleiben erhalten).",
                Explorer.ShowFileAction(copy));
        }
        if (session.ResplitReceiptBookings > 0)
        {
            dialogs.ShowInfo("Kassenbons",
                $"{session.ResplitReceiptBookings} Buchung(en) mit Kassenbon sind jetzt je Bon-Position aufgeteilt – im Buchungsdialog steht bei jeder Zeile der Artikel.");
        }
    }

    /// <summary>
    /// Nur in Debug-Builds: entsperrt mit dem Passwort aus <c>MONEYPENNY_DEV_PASSWORD</c> ohne Login-Dialog
    /// (für automatisierte Oberflächentests mit Demo-Datenbanken).
    /// </summary>
    private static async Task<bool> TryDevUnlockAsync(IServiceProvider services)
    {
#if DEBUG
        var password = Environment.GetEnvironmentVariable("MONEYPENNY_DEV_PASSWORD");
        return !string.IsNullOrEmpty(password)
               && await services.GetRequiredService<Application.Abstractions.IDatabaseSession>().UnlockAsync(password)
               == Application.Abstractions.UnlockResult.Success;
#else
        await Task.CompletedTask;
        return false;
#endif
    }

    private static void UseGermanCulture()
    {
        var culture = MoneyFormat.Culture;
        CultureInfo.DefaultThreadCurrentCulture = culture;
        CultureInfo.DefaultThreadCurrentUICulture = culture;
        Thread.CurrentThread.CurrentCulture = culture;
        Thread.CurrentThread.CurrentUICulture = culture;
        FrameworkElement.LanguageProperty.OverrideMetadata(typeof(FrameworkElement),
            new FrameworkPropertyMetadata(XmlLanguage.GetLanguage(culture.IetfLanguageTag)));
    }

    private ILogger? Log => _host?.Services.GetService<ILogger<App>>();

    private static void LogStartup(IServiceProvider services)
    {
        var options = services.GetRequiredService<StartupOptions>();
        services.GetRequiredService<ILogger<App>>().LogInformation(
            "MoneyPenny {Version} gestartet · .NET {Runtime} · {Os} · Datenbank {Database}",
            AppVersion.Text, Environment.Version, Environment.OSVersion.VersionString, options.DatabasePath);
    }

    private void OnDispatcherUnhandledException(object sender, DispatcherUnhandledExceptionEventArgs e)
    {
        Log?.LogCritical(e.Exception, "Unerwarteter Fehler");
        System.Windows.MessageBox.Show(
            $"Ein unerwarteter Fehler ist aufgetreten:\n\n{e.Exception.Message}\n\nDetails stehen im Protokoll unter {AppPaths.LogFolder}.",
            "MoneyPenny", MessageBoxButton.OK, MessageBoxImage.Error);
        e.Handled = true;
    }
}
