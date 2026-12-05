using System.ComponentModel;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Banking;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class AccountTools(DatabaseAccess database, AccountService accounts)
{
    [McpServerTool(Name = "list_accounts", Title = "Konten auflisten", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Listet die Konten mit Saldo (Balance, einschließlich Vormerkungen), Summe der Vormerkungen (PendingAmount: "
                 + "bezahlte, von der Bank noch nicht verarbeitete Beträge, Ausgaben negativ, in Balance enthalten) und gebuchtem "
                 + "Saldo ohne Vormerkungen wie auf dem Kontoauszug (BookedBalance), Bank, Kontotyp (z. B. Checking, Savings, CreditCard, Loan), "
                 + "Währung, letzter importierter Buchung und letztem Abgleich mit dem Kontoauszug. Verbindlichkeiten (Kredite) "
                 + "haben IsLiability = true. InterestRatePercent ist der Zinssatz in Prozent pro Jahr (3,5 bedeutet 3,5 %). Enthält keine IBAN.")]
    public async Task<IReadOnlyList<AccountOverview>> ListAccounts(
        [Description("Auch archivierte Konten einschließen (Standard: nein).")] bool includeArchived = false,
        CancellationToken ct = default)
    {
        await database.EnsureOpenAsync(ct);
        var summaries = await accounts.GetSummariesAsync(includeArchived, ct);
        return summaries.Select(AccountOverview.From).ToList();
    }
}
