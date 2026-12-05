namespace MoneyPenny.App.ViewModels;

public enum BreakdownRowKind
{
    /// <summary>Abschnittsüberschrift, fett, mit Abstand nach oben.</summary>
    Header,

    /// <summary>Normale Zeile: Text links, Betrag rechtsbündig.</summary>
    Item,

    /// <summary>Eingerückte Einzelzeile unter einer Summe, z. B. eine fällige Zahlung.</summary>
    SubItem,

    /// <summary>Ergebniszeile, fett.</summary>
    Total,

    /// <summary>Kleiner grauer Hinweis über die ganze Breite.</summary>
    Note,

    /// <summary>Erklärung direkt unter der Zeile davor: eingerückt, grau, umbrechend, ohne Abstand nach oben.</summary>
    Detail,
}

/// <summary>Eine Zeile in Kachel oder Tooltip: Text links, Betrag (schon formatiert) rechts.</summary>
public sealed record BreakdownRow(BreakdownRowKind Kind, string Label, string? Amount = null);
