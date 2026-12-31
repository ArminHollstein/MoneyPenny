using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.Infrastructure.Receipts;
using MoneyPenny.App.Infrastructure.Security;
using MoneyPenny.App.Infrastructure.Updates;
using MoneyPenny.App.ViewModels;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.App.ViewModels.Reports;
using MoneyPenny.App.Views;
using MoneyPenny.App.Views.Pages;
using MoneyPenny.Application;
using MoneyPenny.Application.Navigation;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Data;
using MoneyPenny.Import;
using MoneyPenny.Platform;
using MoneyPenny.Platform.Security;
using Wpf.Ui;
using Wpf.Ui.Abstractions;
using ThemeService = MoneyPenny.App.Infrastructure.ThemeService;

namespace MoneyPenny.App;

/// <summary>Registrierung aller Services, Seiten und Editoren der App – getrennt vom Host, damit ein Test sie prüfen kann.</summary>
internal static class AppServiceRegistration
{
    public static IServiceCollection AddMoneyPennyApp(this IServiceCollection services, StartupOptions options)
    {
        services.AddSingleton(options);
        services.AddMoneyPennyData(options.DatabasePath);

        services.AddMoneyPennyApplication();
        services.AddMoneyPennyImport(AppVersion.Text);

        // Infrastruktur der Oberfläche
        services.AddSingleton<AppSettingsStore>();
        services.AddSingleton<ThemeService>();
        services.AddSingleton<ISnackbarService, SnackbarService>();
        services.AddSingleton<INavigationService, NavigationService>();
        services.AddSingleton<PageProvider>();
        services.AddSingleton<INavigationViewPageProvider>(sp => sp.GetRequiredService<PageProvider>());
        services.AddSingleton<MessageLog>();
        services.AddSingleton<DialogService>();
        services.AddSingleton<LookupService>();
        services.AddSingleton<OpeningDateGuard>();
        services.AddSingleton<EditorLauncher>();
        services.AddSingleton<AppNavigator>();
        services.AddSingleton<PendingReminder>();
        services.AddSingleton(_ => new GitHubReleaseSource(GitHubReleaseSource.CreateHttpClient(AppVersion.Short)));
        services.AddSingleton<UpdateChecker>();
        services.AddSingleton<WindowsOcrReader>();
        services.AddSingleton<IReceiptTextReader, ReceiptTextReader>();
        services.AddSingleton<IReceiptImagePreparer, WindowsReceiptImagePreparer>();
        services.AddSingleton<ReceiptPreviewRenderer>();
        services.AddSingleton<ReceiptScanner>();
        services.AddSingleton<ReceiptInbox>();
        services.AddSingleton<NavigationHistory>();
        services.AddSingleton<HistoryNavigator>();
        services.AddSingleton<ImportFileRouter>();
        services.AddSingleton(_ => new WindowsHelloVault(options.DatabasePath, AppPaths.DataFolder));
        services.AddSingleton<IHelloVault>(sp => sp.GetRequiredService<WindowsHelloVault>());
        services.AddSingleton<AppLock>();

        // Fenster und Seiten
        services.AddTransient<LoginWindow>();
        services.AddTransient<LoginViewModel>();
        services.AddSingleton<MainWindow>();
        AddPage<DashboardPage, DashboardViewModel>(services);
        AddPage<AccountsPage, AccountsViewModel>(services);
        AddPage<DepotsPage, DepotsViewModel>(services);
        AddPage<TransactionsPage, TransactionsViewModel>(services);
        AddPage<ReportsPage, ReportsViewModel>(services);
        // Reiter der Auswertungsseite
        services.AddSingleton<CashflowReportViewModel>();
        services.AddSingleton<CategoryReportViewModel>();
        services.AddSingleton<CategoryTrendViewModel>();
        services.AddSingleton<WealthReportViewModel>();
        services.AddSingleton<DepotReportViewModel>();
        services.AddSingleton<BudgetsViewModel>();
        services.AddSingleton<RecurringReportViewModel>();
        services.AddSingleton<TaxReportViewModel>();
        services.AddSingleton<TagReportViewModel>();
        services.AddSingleton<MoneyFlowReportViewModel>();
        AddPage<ImportPage, ImportViewModel>(services);
        AddPage<CategoriesPage, CategoriesViewModel>(services);
        AddPage<RulesPage, RulesViewModel>(services);
        AddPage<ArticlesPage, ArticlesViewModel>(services);
        AddPage<SettingsPage, SettingsViewModel>(services);
        AddPage<MessagesPage, MessagesViewModel>(services);

        // Editoren: pro Dialog eine frische Instanz
        services.AddTransient<AccountEditorViewModel>();
        services.AddTransient<BankEditorViewModel>();
        services.AddTransient<CounterpartyLinkEditorViewModel>();
        services.AddTransient<CheckpointEditorViewModel>();
        services.AddTransient<PensionStatementEditorViewModel>();
        services.AddTransient<TransactionEditorViewModel>();
        services.AddTransient<TransactionBulkEditorViewModel>();
        services.AddTransient<TransferEditorViewModel>();
        services.AddTransient<RuleEditorViewModel>();
        services.AddTransient<CategoryDeleteViewModel>();
        services.AddTransient<CategoryCleanupViewModel>();
        services.AddTransient<ImportProfileEditorViewModel>();
        services.AddTransient<UmlautRepairViewModel>();
        services.AddTransient<DepotEditorViewModel>();
        services.AddTransient<SecurityEditorViewModel>();
        services.AddTransient<PriceEditorViewModel>();
        services.AddTransient<SavingsPlanEditorViewModel>();
        services.AddTransient<BudgetEditorViewModel>();
        services.AddTransient<SecurityDocumentImportViewModel>();
        services.AddTransient<ReceiptEditorViewModel>();
        services.AddTransient<ReceiptProfileEditorViewModel>();
        services.AddTransient<ArticleEditorViewModel>();
        services.AddTransient<ArticleCategoryAssignViewModel>();
        services.AddTransient<ArticleMergeViewModel>();
        services.AddTransient<ArticleDuplicatesViewModel>();
        services.AddTransient<ReceiptImageViewModel>();
        services.AddTransient<ReceiptPreviewViewModel>();
        services.AddTransient<SavingsPlanExecutionViewModel>();
        services.AddTransient<HelloSetupViewModel>();
        services.AddTransient<TransferFinderViewModel>();
        services.AddTransient<RestoreBackupViewModel>();
        services.AddTransient<CategoryQuickCreateViewModel>();
        services.AddTransient<CategoryAssignViewModel>();
        services.AddTransient<TextReplaceViewModel>();

        return services;
    }

    private static void AddPage<TPage, TViewModel>(IServiceCollection services)
        where TPage : class
        where TViewModel : class
    {
        services.AddSingleton<TViewModel>();
        services.AddSingleton<TPage>();
    }
}
