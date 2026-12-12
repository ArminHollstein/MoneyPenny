namespace MoneyPenny.Domain.Transactions;

public enum TransactionKind
{
    /// <summary>Echte Einnahme oder Ausgabe.</summary>
    Regular,

    /// <summary>Umbuchung zwischen eigenen Konten – neutral in Einnahmen/Ausgaben.</summary>
    Transfer,

    /// <summary>Kauf/Verkauf von Wertpapieren über das Verrechnungskonto – Vermögenstausch, neutral.</summary>
    SecurityTrade,

    /// <summary>
    /// Wertentwicklung eines Vertrags laut Standmitteilung (Erträge, Zulagen, Beiträge des Arbeitgebers): ändert den Kontostand,
    /// ist aber weder Einnahme noch Ausgabe und keine Umbuchung.
    /// </summary>
    Valuation,
}
