using MoneyPenny.Application.Banking;

namespace MoneyPenny.App.Infrastructure;

/// <summary>
/// Prüft nach dem Speichern, ob Buchungen vor dem Anfangsdatum ihres Kontos liegen. Solche Buchungen zählen still nicht zum
/// Kontostand (sie gelten als im Anfangssaldo enthalten); typisch bei einem neu angelegten Sparbrief, dessen Umbuchung mit
/// der Wertstellung davor datiert ist. Bietet an, das Anfangsdatum vorzuziehen.
/// </summary>
public sealed class OpeningDateGuard(AccountService accounts, DialogService dialogs)
{
    public async Task CheckAsync(IReadOnlyCollection<int> transactionIds)
    {
        foreach (var hint in await accounts.FindBeforeOpeningAsync(transactionIds))
        {
            var confirmed = await dialogs.ConfirmAsync("Buchung zählt nicht zum Kontostand", Message(hint),
                $"Anfangsdatum auf {hint.EarliestDate:dd.MM.yyyy} _vorziehen");
            if (confirmed)
            {
                await accounts.MoveOpeningDateAsync(hint.AccountId, hint.EarliestDate, hint.TransactionIds);
                dialogs.ShowSuccess($"Anfangsdatum von „{hint.AccountName}“ auf {hint.EarliestDate:dd.MM.yyyy} vorgezogen.");
            }
        }
    }

    private static string Message(BeforeOpeningHint hint) =>
        $"Die Buchung vom {hint.EarliestDate:dd.MM.yyyy} liegt vor dem Anfangsdatum von „{hint.AccountName}“ " +
        $"({hint.OpeningDate:dd.MM.yyyy}). Buchungen davor gelten als im Anfangssaldo enthalten und zählen nicht zum Kontostand.\n\n" +
        "Beim Vorziehen bleibt der Stand aller übrigen Buchungen gleich; nur diese Buchung kommt hinzu.";
}
