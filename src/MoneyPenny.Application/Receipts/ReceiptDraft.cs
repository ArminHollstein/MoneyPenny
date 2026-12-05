using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Application.Receipts;

public enum DraftItemKind
{
    Article,

    /// <summary>Pfand (positiv) oder Leergut-/Pfandrückgabe (negativ).</summary>
    Deposit,

    /// <summary>Rabatt zur Position darüber (negativ); eigene Position ohne Artikel, Kategorie wie die Position darüber.</summary>
    Discount,
}

/// <summary>
/// Eine erkannte Bonposition mit dem Betrag wie gedruckt; ein Rabatt ist eine eigene Position (<see cref="DraftItemKind.Discount"/>).
/// <see cref="IsUncertain"/>: kaum Text oder unplausibler Betrag – der Nutzer prüft.
/// </summary>
public sealed record DraftItem(string Text, decimal Amount, DraftItemKind Kind = DraftItemKind.Article)
{
    public decimal? Quantity { get; init; }
    public decimal? UnitPrice { get; init; }
    public bool IsUncertain { get; init; }

    /// <summary>Kein Preis lesbar; eingesetzt ist die Differenz zwischen Summe und übrigen Positionen.</summary>
    public bool AmountFromTotal { get; init; }
}

/// <summary>
/// Was der Parser aus dem Text eines Bons gelesen hat – ein Vorschlag, den der Nutzer im Bon-Dialog prüft.
/// <see cref="Layout"/> nennt das verwendete Händlerformat (oder „Allgemein“).
/// </summary>
public sealed record ReceiptDraft(string Merchant, string Layout, DateOnly? PurchaseDate, decimal? Total, IReadOnlyList<DraftItem> Items)
{
    public decimal ItemsTotal => Items.Sum(i => i.Amount);

    /// <summary>Summe laut Bon minus Summe der Positionen; <c>null</c> ohne erkannte Summe.</summary>
    public decimal? Difference => Total - ItemsTotal;

    public bool IsBalanced => Difference == 0;

    /// <summary>Woher der Text stammt – Textebene des PDFs oder eigene Texterkennung.</summary>
    public ReceiptTextSource Source { get; init; }

    public const string NoDateWarning = "Kein Kaufdatum gefunden.";

    /// <summary>Hinweise für den Nutzer, z. B. „Keine Summe gefunden“.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}

/// <summary>Macht aus dem Text eines Bons einen Vorschlag mit Händler, Datum, Positionen und Summe.</summary>
public interface IReceiptParser
{
    /// <param name="ownProfiles">In der App angelegte Händlerformate; sie haben Vorrang vor den mitgelieferten.</param>
    ReceiptDraft Parse(ReceiptText text, IReadOnlyList<ReceiptProfile>? ownProfiles = null);

    /// <summary>
    /// Mehrere Lesarten desselben Bons (erste zuerst) Zeile für Zeile zusammenführen: Fehlt in der ersten Lesart der Preis einer
    /// Zeile, kommt er aus einer anderen, die dieselbe Zeile vollständig gelesen hat. Danach wie <see cref="Parse"/>.
    /// </summary>
    ReceiptDraft ParseCombined(IReadOnlyList<ReceiptText> readings, IReadOnlyList<ReceiptProfile>? ownProfiles = null);
}
