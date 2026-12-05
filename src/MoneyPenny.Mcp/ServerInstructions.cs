namespace MoneyPenny.Mcp;

internal static class ServerInstructions
{
    public const string Text =
        "Lesezugriff auf die lokale, verschlüsselte MoneyPenny-Datenbank des Nutzers (private Finanzverwaltung). "
        + "Alle Werkzeuge sind schreibgeschützt. Beim ersten Aufruf bestätigt der Nutzer den Zugriff per Windows Hello; "
        + "bricht er ab, meldet das Werkzeug das, und ein späterer Aufruf fragt erneut. "
        + "Beträge sind in der Währung des Kontos angegeben, Ausgaben einzelner Buchungen negativ; cashflow_report nennt Ausgaben als positive Summen, article_spending Einkäufe laut Kassenbon ebenso.";
}
