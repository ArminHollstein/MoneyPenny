using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Mcp.Tools;

/// <summary>Reconciliation mit dem Kontoauszug: <see cref="Difference"/> ungleich 0 heißt, es fehlen oder doppeln Buchungen.</summary>
internal sealed record ReconciliationOverview(DateOnly Date, decimal StatementBalance, decimal Difference);

/// <summary>
/// Konto für <c>list_accounts</c>. <see cref="Balance"/> ist der Stand einschließlich Vormerkungen, <see cref="PendingAmount"/>
/// deren Summe, <see cref="BookedBalance"/> der Stand ohne sie wie auf dem Kontoauszug. Bewusst ohne IBAN, Vertragsnummer und
/// Notizen: Sie würden den Nutzer bzw. den Vertrag identifizieren.
/// </summary>
internal sealed record AccountOverview(
    string Name,
    string? Bank,
    string Type,
    string Currency,
    decimal Balance,
    decimal PendingAmount,
    decimal BookedBalance,
    bool IsLiability,
    bool IsPension,
    bool IsArchived,
    DateOnly OpeningDate,
    DateOnly? ImportedUntil,
    decimal? InterestRatePercent,
    DateOnly? MaturityDate,
    ReconciliationOverview? LastReconciliation)
{
    public static AccountOverview From(AccountSummary summary)
    {
        var account = summary.Account;
        return new AccountOverview(
            account.Name,
            account.Bank?.Name,
            account.Type.ToString(),
            account.Currency,
            summary.Balance,
            summary.PendingAmount,
            summary.BookedBalance,
            account.IsLiability,
            account.Type.IsPension(),
            account.IsArchived,
            account.OpeningDate,
            summary.ImportedUntil,
            account.InterestRate,
            account.MaturityDate,
            summary.LastReconciliation is { } r ? new ReconciliationOverview(r.Date, r.StatementBalance, r.Difference) : null);
    }
}
