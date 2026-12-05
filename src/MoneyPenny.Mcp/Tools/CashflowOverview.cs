using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Mcp.Masking;

namespace MoneyPenny.Mcp.Tools;

internal sealed record CashflowTotals(decimal Income, decimal Expenses, decimal Balance)
{
    public static CashflowTotals From(CashflowSummary summary) => new(summary.Income, summary.Expenses, summary.Balance);
}

internal sealed record CashflowMonth(string Month, decimal Income, decimal Expenses, decimal FixedExpenses, decimal VariableExpenses)
{
    public static CashflowMonth From(MonthlyCashflow month) => new(
        $"{month.Month:yyyy-MM}", month.Summary.Income, month.Summary.Expenses, month.FixedExpenses, month.VariableExpenses);
}

internal sealed record CategoryAmount(string Name, decimal Amount, decimal? PreviousYearAmount)
{
    public static IReadOnlyList<CategoryAmount> From(CategoryBreakdownReport report) =>
        report.Shares.Select(s => new CategoryAmount(s.Name, s.Amount, s.PreviousAmount)).ToList();
}

/// <summary>
/// Summe je Gegenseite, gebildet aus bereits maskierten Buchungen – nie aus <see cref="CashflowReport.TopPayees"/>, dort
/// stehen die Rohnamen.
/// </summary>
internal sealed record CounterpartyAmount(string Counterparty, decimal Amount, int Count)
{
    private const int MaxEntries = 10;

    public static IReadOnlyList<CounterpartyAmount> TopPayees(IEnumerable<MaskedTransaction> transactions) => Top(transactions, sign: -1);

    public static IReadOnlyList<CounterpartyAmount> TopPayers(IEnumerable<MaskedTransaction> transactions) => Top(transactions, sign: 1);

    private static List<CounterpartyAmount> Top(IEnumerable<MaskedTransaction> transactions, int sign) =>
        transactions.GroupBy(t => CounterpartyRanking.Normalize(t.Counterparty))
            .Select(g => new CounterpartyAmount(g.First().Counterparty, sign * g.Sum(t => t.Amount), g.Count()))
            .Where(c => c.Amount > 0)
            .OrderByDescending(c => c.Amount)
            .Take(MaxEntries)
            .ToList();
}

/// <summary>Ergebnis von <c>cashflow_report</c>; Ausgaben sind positive Summen.</summary>
internal sealed record CashflowOverview(
    DateOnly From,
    DateOnly To,
    CashflowTotals Total,
    CashflowTotals? PreviousYear,
    decimal FixedExpenses,
    decimal VariableExpenses,
    decimal AverageMonthlyExpenses,
    IReadOnlyList<CashflowMonth> Months,
    IReadOnlyList<CategoryAmount> ExpenseCategories,
    IReadOnlyList<CategoryAmount> IncomeCategories,
    IReadOnlyList<CounterpartyAmount> TopPayees,
    IReadOnlyList<CounterpartyAmount> TopPayers);
