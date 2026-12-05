using Microsoft.Extensions.Logging;
using MoneyPenny.Application.Transactions;

namespace MoneyPenny.App.Infrastructure;

/// <summary>
/// Weist auf Vormerkungen hin, die ein Import längst hätte buchen müssen – beim Start und nach jedem Import.
/// Nichts wird automatisch gelöscht oder bestätigt; „Anzeigen“ führt zu den Buchungen.
/// </summary>
public sealed class PendingReminder(TransactionService transactions, DialogService dialogs, AppNavigator navigator, ILogger<PendingReminder> log)
{
    public async Task CheckAsync()
    {
        try
        {
            var overdue = await transactions.GetOverduePendingIdsAsync();
            if (overdue.Count == 0)
            {
                return;
            }
            dialogs.ShowInfo("Vormerkungen nicht gebucht",
                $"{overdue.Count} Vormerkung(en) tauchen in den importierten Kontoauszügen nicht auf. Storniert, bar bezahlt oder anders "
                + "gebucht? Im Editor „Vorgemerkt“ ausschalten oder die Vormerkung löschen.",
                navigator.ShowTransactionsAction(overdue, $"{overdue.Count} nicht gebuchte Vormerkung(en)"));
        }
        catch (Exception ex)
        {
            // Ein Hinweis darf weder den Start noch den Import scheitern lassen.
            log.LogWarning(ex, "Prüfung auf nicht gebuchte Vormerkungen fehlgeschlagen");
        }
    }
}
