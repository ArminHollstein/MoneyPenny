namespace MoneyPenny.App.Infrastructure.Receipts;

public enum ReceiptScanOutcome
{
    Cancelled,
    Saved,

    /// <summary>Datei aus dem Bon-Ordner als „kein Kassenbon“ markiert – sie wird nicht mehr angeboten.</summary>
    Ignored,
}

/// <summary>Ergebnis des Bon-Dialogs: was geschah, die Meldung dazu und die aufgeteilte bzw. vorgemerkte Buchung.</summary>
public sealed record ReceiptScanResult(ReceiptScanOutcome Outcome, string Message, int? TransactionId);

/// <summary>
/// Kassenbon übernehmen – per Ablegen einer Datei oder aus dem überwachten Bon-Ordner: Dialog öffnen und danach melden, mit
/// „Anzeigen“ zur aufgeteilten bzw. vorgemerkten Buchung.
/// </summary>
public sealed class ReceiptScanner(EditorLauncher editors, DialogService dialogs, AppNavigator navigator)
{
    public const string FileFilter = "Kassenbons (Foto oder PDF)|*.jpg;*.jpeg;*.png;*.heic;*.heif;*.pdf|Alle Dateien|*.*";

    /// <param name="fromInbox">Aus dem Bon-Ordner: Der Dialog bietet zusätzlich „Kein Kassenbon – ignorieren“.</param>
    public async Task<ReceiptScanOutcome> ScanAsync(string path, bool fromInbox = false)
    {
        var result = await editors.ScanReceiptAsync(path, fromInbox);
        if (result.Outcome != ReceiptScanOutcome.Cancelled)
        {
            dialogs.ShowSuccess(result.Message,
                result.TransactionId is { } id ? navigator.ShowTransactionsAction([id], "Buchung zum Kassenbon") : null);
        }
        return result.Outcome;
    }
}
