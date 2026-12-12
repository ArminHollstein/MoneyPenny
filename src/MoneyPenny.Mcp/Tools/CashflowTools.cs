using System.ComponentModel;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Mcp.Resolving;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class CashflowTools(
    DatabaseAccess database,
    CashflowReportService cashflow,
    TransactionService transactions,
    AccountService accounts,
    CategoryService categories,
    TransactionMasker masker,
    TimeProvider time)
{
    [McpServerTool(Name = "cashflow_report", Title = "Einnahmen und Ausgaben", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Einnahmen und Ausgaben je Monat und Kategorie, Fixkosten, Vorjahr (falls vorhanden) und größte Empfänger/Zahler. "
                 + "Ohne from: zwölf Kalendermonate bis to. Ausgaben sind hier positive Summen, Erstattungen sind abgezogen; "
                 + "Umbuchungen, Wertpapierhandel und Wertentwicklungen von Vorsorgeverträgen zählen nicht; Beiträge zu "
                 + "Vorsorgeverträgen sind Umbuchungen (angelegt, keine Ausgabe). category gliedert nur die Kategorielisten eine Ebene tiefer auf, "
                 + "die übrigen Werte gelten weiter für alle Kategorien. Privatpersonen erscheinen als „Gegenseite #n“. "
                 + "TopPayees/TopPayers sind Salden je Gegenseite.")]
    public async Task<CashflowOverview> CashflowReport(
        [Description("Erster Tag, Format JJJJ-MM-TT.")] DateOnly? from = null,
        [Description("Letzter Tag, Format JJJJ-MM-TT (Standard: heute).")] DateOnly? to = null,
        [Description("Kontoname wie in list_accounts; ohne Angabe alle aktiven Konten.")] string? account = null,
        [Description("Kategorie als Pfad oder Name wie in list_categories, deren Unterkategorien aufgelistet werden.")] string? category = null,
        CancellationToken ct = default)
    {
        var period = ReportPeriod.Resolve(from, to, time);
        await database.EnsureOpenAsync(ct);

        int? accountId = account is null
            ? null
            : AccountResolver.Resolve(await accounts.GetAllAsync(includeArchived: false, ct), account).Id;
        IReadOnlySet<int>? accountIds = accountId is { } id ? new HashSet<int> { id } : null;
        int? parentId = category is null ? null : CategoryResolver.Resolve(await categories.GetHierarchyAsync(ct), category).Id;

        var report = await cashflow.GetCashflowAsync(period.From, period.To, accountIds, ct);
        var expenses = await cashflow.GetCategoryBreakdownAsync(period.From, period.To, CategoryDirection.Expense, parentId, accountIds, ct);
        var income = await cashflow.GetCategoryBreakdownAsync(period.From, period.To, CategoryDirection.Income, parentId, accountIds, ct);
        var masked = await MaskedRegularTransactionsAsync(period, accountId, ct);

        return new CashflowOverview(
            period.From,
            period.To,
            CashflowTotals.From(report.Total),
            report.PreviousYear is { } previous ? CashflowTotals.From(previous) : null,
            report.FixedExpenses,
            report.VariableExpenses,
            Math.Round(report.AverageExpenses, 2),
            report.Months.Select(CashflowMonth.From).ToList(),
            CategoryAmount.From(expenses),
            CategoryAmount.From(income),
            CounterpartyAmount.TopPayees(masked),
            CounterpartyAmount.TopPayers(masked));
    }

    private async Task<List<MaskedTransaction>> MaskedRegularTransactionsAsync(ReportPeriod period, int? accountId, CancellationToken ct)
    {
        var filter = new TransactionFilter { Range = new DateRange(period.From, period.To), AccountId = accountId };
        return (await transactions.QueryAsync(filter, ct)).Items
            .Where(t => t.Kind == TransactionKind.Regular)
            .Select(masker.Mask)
            .ToList();
    }
}
