using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Counterparties;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Dashboard;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Rules;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Application.Transactions.Search;

namespace MoneyPenny.Application;

public static class ApplicationServiceCollectionExtensions
{
    /// <summary>Alle Application-Services (zustandslos, je Aufruf eigene Unit of Work) – gemeinsam für App und MCP-Server.</summary>
    public static IServiceCollection AddMoneyPennyApplication(this IServiceCollection services)
    {
        services.AddSingleton<BankService>();
        services.AddSingleton<AccountService>();
        services.AddSingleton<PensionService>();
        services.AddSingleton<TransactionService>();
        services.AddSingleton<TransferDetectionService>();
        services.AddSingleton<SearchCompletionService>();
        services.AddSingleton<CategoryService>();
        services.AddSingleton<CategorySuggestionService>();
        services.AddSingleton<RuleService>();
        services.AddSingleton<CounterpartyLinkService>();
        services.AddSingleton<DashboardService>();
        services.AddSingleton<ImportService>();
        services.AddSingleton<ImportProfileService>();
        services.AddSingleton<TextRepairService>();
        services.AddSingleton<DepotService>();
        services.AddSingleton<SecurityService>();
        services.AddSingleton<SecurityTransactionService>();
        services.AddSingleton<SavingsPlanService>();
        services.AddSingleton<PriceUpdateService>();
        services.AddSingleton<PriceHistoryService>();
        services.AddSingleton<CashflowReportService>();
        services.AddSingleton<WealthReportService>();
        services.AddSingleton<MoneyFlowService>();
        services.AddSingleton<DepotFlowService>();
        services.AddSingleton<TaxYearReportService>();
        services.AddSingleton<BudgetService>();
        services.AddSingleton<RecurringPaymentService>();
        services.AddSingleton<Receipts.ReceiptRecognizer>();
        services.AddSingleton<Receipts.ReceiptService>();
        services.AddSingleton<Receipts.ArticleService>();
        services.AddSingleton<Receipts.ReceiptProfileService>();
        services.AddSingleton<SecurityDocumentImportService>();
        return services;
    }
}
