namespace MoneyPenny.App.Infrastructure;

/// <summary>Einheitliche Rückmeldung nach dem Speichern einer Regel – egal, ob aus einer Buchung oder von der Regelseite.</summary>
public static class RuleMessages
{
    public static string Saved(int categorizedCount) =>
        categorizedCount == 0 ? "Regel gespeichert." : $"Regel gespeichert, {categorizedCount} Buchung(en) kategorisiert.";

    public static string HistoryText(int categorizedCount) =>
        $"{categorizedCount} per neuer Regel kategorisierte Buchung(en) von {DateTime.Now:HH:mm} Uhr";
}
