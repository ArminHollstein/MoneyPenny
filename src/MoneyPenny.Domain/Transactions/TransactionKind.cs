namespace MoneyPenny.Domain.Transactions;

public enum TransactionKind
{
    /// <summary>Echte Einnahme oder Ausgabe.</summary>
    Regular,

    /// <summary>Umbuchung zwischen eigenen Konten – neutral in Einnahmen/Ausgaben.</summary>
    Transfer,

    /// <summary>Kauf/Verkauf von Wertpapieren über das Verrechnungskonto – Vermögenstausch, neutral.</summary>
    SecurityTrade,
}
