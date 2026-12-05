namespace MoneyPenny.Application.Investments;

/// <summary>
/// Feste Bestandteile der Notiz einer Depot-Transaktion: Der Beleg-Import schreibt
/// "Sparplan · Order 123 · Beleg datei.pdf", eine Sparplan-Ausführung von Hand "Sparplan".
/// </summary>
public static class SecurityTransactionNotes
{
    public const string SavingsPlan = "Sparplan";
    private const string Separator = " · ";
    private const string DocumentPrefix = "Beleg ";

    public static string FromDocument(bool isSavingsPlan, string? orderNumber, string fileName) =>
        string.Join(Separator, new[]
        {
            isSavingsPlan ? SavingsPlan : null,
            orderNumber is null ? null : $"Order {orderNumber}",
            DocumentPrefix + fileName,
        }.OfType<string>());

    /// <summary>Dateiname des Belegs, aus dem die Transaktion importiert wurde; <c>null</c> bei Erfassung von Hand.</summary>
    public static string? DocumentFileName(string? notes) =>
        Parts(notes).FirstOrDefault(p => p.StartsWith(DocumentPrefix, StringComparison.Ordinal))?[DocumentPrefix.Length..];

    /// <summary>Laut Notiz eine Sparplan-Ausführung (aus dem Beleg oder über den Sparplan angelegt).</summary>
    public static bool IsSavingsPlan(string? notes) => Parts(notes).FirstOrDefault() == SavingsPlan;

    private static string[] Parts(string? notes) =>
        (notes ?? "").Split(Separator, StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries);
}
