using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Import.Receipts;

/// <summary>
/// Händlerformat eines Kassenbons (Strategy): woran der Bon zu erkennen ist und welche Wörter Summe, Rabatt, Pfand und
/// Nebenzeilen kennzeichnen. Der Ablauf steckt in <see cref="ReceiptParser"/>; ein Format ergänzt nur sein Vokabular.
/// Alle Wörter in Vergleichsschreibweise (<see cref="ReceiptVocabulary.Normalize"/>), verglichen als ganze Wörter.
/// </summary>
public abstract class ReceiptLayout
{
    public abstract string Name { get; }

    /// <summary>Erkennt den Händler am Text des Bons; das allgemeine Format passt immer.</summary>
    public abstract bool Matches(IReadOnlyList<string> foldedLines);

    /// <summary>Anzeigename des Händlers; <c>null</c> = aus dem Kopf des Bons nehmen.</summary>
    public virtual string? MerchantName => Name;

    /// <summary>Kennzeichnet die zu zahlende Summe. Längere Wendungen zuerst.</summary>
    public virtual IReadOnlyList<string> TotalLabels => ReceiptVocabulary.TotalLabels;

    /// <summary>Rabatt unter einem Artikel – wird eine eigene Position, die zur Position darüber zählt.</summary>
    public virtual IReadOnlyList<string> DiscountLabels => ReceiptVocabulary.DiscountLabels;

    public virtual IReadOnlyList<string> DepositLabels => ReceiptVocabulary.DepositLabels;

    /// <summary>Zeilen ohne Ware: Zwischensumme, Steuer, Zahlart, Kopf und Fuß des Bons.</summary>
    public virtual IReadOnlyList<string> NoiseLabels => ReceiptVocabulary.NoiseLabels;
}

/// <summary>Für jeden Händler ohne eigenes Format: Händlername aus dem Kopf des Bons.</summary>
public sealed class GenericReceiptLayout : ReceiptLayout
{
    public override string Name => "Allgemein";
    public override string? MerchantName => null;
    public override bool Matches(IReadOnlyList<string> foldedLines) => true;
}

/// <summary>
/// Händlerformat aus einem <see cref="ReceiptProfile"/> – mitgeliefert oder in der App angelegt. Erkannt an einem der
/// Erkennungswörter; die Wortlisten ergänzen den Standard, Summenwörter ersetzen ihn, wenn angegeben.
/// </summary>
public sealed class ProfileReceiptLayout(ReceiptProfile profile) : ReceiptLayout
{
    public override string Name => profile.Name;

    public override bool Matches(IReadOnlyList<string> foldedLines) =>
        foldedLines.Any(line => profile.Keywords.Any(k => ReceiptWords.ContainsWord(line, k)));

    public override IReadOnlyList<string> TotalLabels { get; } =
        profile.TotalLabels.Count > 0 ? profile.TotalLabels : ReceiptVocabulary.TotalLabels;

    public override IReadOnlyList<string> DiscountLabels { get; } = [.. ReceiptVocabulary.DiscountLabels, .. profile.DiscountLabels];

    public override IReadOnlyList<string> DepositLabels { get; } = [.. ReceiptVocabulary.DepositLabels, .. profile.DepositLabels];

    public override IReadOnlyList<string> NoiseLabels { get; } = [.. ReceiptVocabulary.NoiseLabels, .. profile.NoiseLabels];
}
