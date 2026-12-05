using MoneyPenny.Domain.Categories;

namespace MoneyPenny.Domain.Transactions;

/// <summary>Ein kategorisierter Teilbetrag einer regulären Buchung.</summary>
public readonly record struct CashflowItem(decimal Amount, CategoryDirection? Direction);

public readonly record struct CashflowSummary(decimal Income, decimal Expenses)
{
    public decimal Balance => Income - Expenses;

    /// <summary>Anteil der Einnahmen, der übrig bleibt; <c>null</c> ohne Einnahmen.</summary>
    public decimal? SavingsRate => Income > 0 ? Math.Round(Balance / Income, 4) : null;
}

public static class CashflowCalculator
{
    /// <summary>
    /// Ordnet jeden Teilbetrag über die Richtung seiner Kategorie Einnahmen oder Ausgaben zu.
    /// Erstattungen in einer Ausgabenkategorie mindern so die Ausgaben, statt als Einnahme zu zählen.
    /// Unkategorisierte Beträge werden nach Vorzeichen zugeordnet.
    /// </summary>
    public static CashflowSummary Summarize(IEnumerable<CashflowItem> items)
    {
        decimal income = 0, expenses = 0;
        foreach (var item in items)
        {
            var direction = item.Direction ?? (item.Amount >= 0 ? CategoryDirection.Income : CategoryDirection.Expense);
            if (direction == CategoryDirection.Income)
            {
                income += item.Amount;
            }
            else
            {
                expenses -= item.Amount;
            }
        }
        return new CashflowSummary(income, expenses);
    }
}
