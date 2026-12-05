namespace MoneyPenny.Mcp.Tools;

/// <summary>Eine erkannte regelmäßige Zahlung; die Gegenseite ist maskiert wie bei den Buchungen.</summary>
internal sealed record RecurringPaymentOverview(
    string Counterparty,
    string Account,
    string Interval,
    decimal Amount,
    decimal MonthlyAmount,
    DateOnly LastDate,
    DateOnly NextDate,
    int Occurrences,
    string? Category);

/// <summary>
/// <see cref="MonthlyIncome"/> und <see cref="MonthlyExpenses"/> summieren die Monatsbeträge aller erkannten Zahlungen,
/// auch wenn <see cref="Payments"/> wegen des Limits gekürzt ist.
/// </summary>
internal sealed record RecurringPaymentsResult(
    DateOnly From,
    DateOnly AsOf,
    int Count,
    bool Truncated,
    decimal MonthlyIncome,
    decimal MonthlyExpenses,
    IReadOnlyList<RecurringPaymentOverview> Payments)
{
    public static RecurringPaymentsResult Of(DateOnly from, DateOnly asOf, IReadOnlyList<RecurringPaymentOverview> all, int limit)
    {
        var shown = all.OrderByDescending(p => Math.Abs(p.MonthlyAmount)).Take(limit).ToList();
        return new RecurringPaymentsResult(
            from, asOf, all.Count, all.Count > shown.Count,
            all.Where(p => p.Amount > 0).Sum(p => p.MonthlyAmount),
            all.Where(p => p.Amount < 0).Sum(p => p.MonthlyAmount),
            shown);
    }
}
