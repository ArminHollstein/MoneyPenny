using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Transactions;

/// <summary>
/// Wann eine Buchung eine Einnahme, Ausgabe, Umbuchung, ein Wertpapierhandel oder eine Wertentwicklung ist – für den Filter „Art“ und die Suche
/// (<c>art:</c>). Einnahme und Ausgabe unterscheiden sich nur im Vorzeichen des Betrags: Geld kommt herein oder geht hinaus,
/// auch bei einer Erstattung. Anders als die Auswertungen schaut die Buchungsliste nicht auf die Kategorie.
/// </summary>
public static class TransactionTypeRule
{
    public static bool Matches(Transaction t, TransactionType type) => type switch
    {
        TransactionType.Transfer => t.Kind == TransactionKind.Transfer,
        TransactionType.SecurityTrade => t.Kind == TransactionKind.SecurityTrade,
        TransactionType.Valuation => t.Kind == TransactionKind.Valuation,
        TransactionType.Income => IsRegular(t) && t.Amount >= 0,
        TransactionType.Expense => IsRegular(t) && t.Amount < 0,
        _ => false,
    };

    private static bool IsRegular(Transaction t) => t.Kind == TransactionKind.Regular;
}
