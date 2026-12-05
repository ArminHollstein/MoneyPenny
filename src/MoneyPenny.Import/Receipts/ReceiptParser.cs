using System.Globalization;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Import.Receipts;

/// <summary>
/// Liest aus dem Text eines Bons Händler, Datum, Positionen und Summe (Template Method: ein Ablauf für alle Händler, das
/// Vokabular aus dem passenden <see cref="ReceiptLayout"/>). Positionen stehen vor der Summenzeile; Zeilen danach (Zahlart,
/// Steuer) zählen nicht. Händlerformate: eigene (in der App angelegt) vor den mitgelieferten, sonst das allgemeine.
/// </summary>
public sealed class ReceiptParser : IReceiptParser
{
    private static readonly ReceiptLayout Generic = new GenericReceiptLayout();
    private static readonly IReadOnlyList<ReceiptLayout> BuiltIn = BuiltInReceiptProfiles.All.Select(p => new ProfileReceiptLayout(p)).ToList();
    private static readonly CultureInfo German = CultureInfo.GetCultureInfo("de-DE");

    /// <summary>Mehrere Lesarten desselben Bons zeilenweise zusammenführen (<see cref="ReceiptReadingMerger"/>) und auswerten.</summary>
    public ReceiptDraft ParseCombined(IReadOnlyList<ReceiptText> readings, IReadOnlyList<ReceiptProfile>? ownProfiles = null) =>
        Parse(ReceiptReadingMerger.Merge(readings), ownProfiles);

    public ReceiptDraft Parse(ReceiptText text, IReadOnlyList<ReceiptProfile>? ownProfiles = null)
    {
        var lines = text.Lines.Select(l => ReceiptWords.RepairOcr(l.Trim())).Where(l => l.Length > 0).ToList();
        var folded = lines.Select(ReceiptWords.Fold).ToList();
        var layout = Layouts(ownProfiles).FirstOrDefault(l => l.Matches(folded)) ?? Generic;

        var totalIndex = folded.FindIndex(l => IsTotal(layout, l));
        var total = totalIndex >= 0 ? ReceiptWords.TryAmount(lines[totalIndex])?.Amount : null;
        var collector = new ReceiptItemCollector(layout, total);
        for (var i = 0; i < (totalIndex >= 0 ? totalIndex : lines.Count); i++)
        {
            collector.Read(lines[i], folded[i]);
        }
        collector.Finish();

        var items = WithMissingPriceFromTotal(collector.Items, collector.Orphans, total);
        var draft = new ReceiptDraft(layout.MerchantName ?? MerchantFromHeader(layout, lines, folded), layout.Name,
            ReceiptWords.FindDate(lines), total, items) { Source = text.Source };
        return draft with { Warnings = Warnings(draft, collector.Orphans) };
    }

    /// <summary>Eigene Formate zuerst – ein eigenes mit demselben Erkennungswort hat Vorrang vor dem mitgelieferten.</summary>
    private static IEnumerable<ReceiptLayout> Layouts(IReadOnlyList<ReceiptProfile>? ownProfiles) =>
        (ownProfiles ?? []).Select(p => (ReceiptLayout)new ProfileReceiptLayout(p)).Concat(BuiltIn);

    /// <summary>
    /// Steht zwischen den Positionen genau eine Zeile ohne Preis und fehlt Geld zur Summe, war es fast immer ein Artikel, dessen
    /// Preis die Texterkennung nicht lesen konnte. Er bekommt die Differenz – als unsicher markiert, der Nutzer prüft.
    /// </summary>
    private static List<DraftItem> WithMissingPriceFromTotal(List<DraftItem> items, IReadOnlyList<OrphanLine> orphans, decimal? total)
    {
        var missing = total - items.Sum(i => i.Amount);
        if (missing is not > 0 || orphans.Count != 1)
        {
            return items;
        }
        var result = items.ToList();
        result.Insert(orphans[0].Index, new DraftItem(orphans[0].Text, missing.Value) { IsUncertain = true, AmountFromTotal = true });
        return result;
    }

    /// <summary>Summenwort mit genau einem Betrag – die Summenzeile der MwSt-Tabelle („Summe 2,95 42,10 45,05“) zählt nicht.</summary>
    private static bool IsTotal(ReceiptLayout layout, string folded) =>
        !ReceiptWords.ContainsAny(folded, layout.NoiseLabels) && ReceiptWords.ContainsAny(folded, layout.TotalLabels)
        && ReceiptWords.TryAmount(folded) is not null && !ReceiptWords.HasSeveralAmounts(folded);

    /// <summary>Erste Zeile oben mit Buchstaben, die keine Nebenzeile ist (meist der Name im Logo-Text).</summary>
    private static string MerchantFromHeader(ReceiptLayout layout, List<string> lines, List<string> folded) =>
        lines.Where((l, i) => i < 5 && ReceiptWords.HasLetters(l, 3) && !ReceiptWords.ContainsAny(folded[i], layout.NoiseLabels)
                              && ReceiptWords.TryAmount(l) is null)
            .Select(l => l.Replace(TextLineBuilder.ColumnGap, " "))
            .FirstOrDefault() ?? "";

    private static List<string> Warnings(ReceiptDraft draft, IReadOnlyList<OrphanLine> orphans)
    {
        var warnings = new List<string>();
        if (draft.Items.FirstOrDefault(i => i.AmountFromTotal) is { } estimated)
        {
            warnings.Add(string.Format(German,
                "Für „{0}“ war kein Preis zu lesen – eingesetzt ist die Differenz zur Summe ({1:N2} €). Bitte prüfen.",
                estimated.Text, estimated.Amount));
        }
        else if (orphans.Count > 1 && draft.Difference > 0)
        {
            warnings.Add($"{orphans.Count} Zeilen ohne Preis zwischen den Positionen – dort fehlen vermutlich Preise.");
        }
        if (draft.Total is not { } total)
        {
            warnings.Add("Keine Summe gefunden – bitte die Summe laut Bon eintragen.");
        }
        else if (!draft.IsBalanced)
        {
            warnings.Add(string.Format(German,
                "Die Positionen ergeben {0:N2} €, der Bon nennt {1:N2} € – fehlt eine Zeile oder ist ein Preis falsch erkannt?",
                draft.ItemsTotal, total));
        }
        if (draft.PurchaseDate is null)
        {
            warnings.Add(ReceiptDraft.NoDateWarning);
        }
        if (draft.Items.Count == 0)
        {
            warnings.Add("Keine Positionen erkannt.");
        }
        return warnings;
    }
}

/// <summary>Zeile mit Text, aber ohne Preis zwischen den Positionen; <see cref="Index"/> = Stelle in der Positionsliste.</summary>
internal readonly record struct OrphanLine(string Text, int Index);

/// <summary>
/// Sammelt die Positionen Zeile für Zeile. Merkt sich eine Zeile mit Namen ohne Betrag (Gewichtsware: Name, darunter
/// „0,512 kg x 2,49 EUR/kg 1,27“) und eine Mengenzeile, die vor ihrer Position steht. Ein Name, der keine Position wird,
/// zählt als <see cref="Orphans"/> – sofern er zwischen Positionen steht und nicht im Kopf des Bons.
/// </summary>
internal sealed class ReceiptItemCollector(ReceiptLayout layout, decimal? total)
{
    private string? _pendingName;
    private int? _pendingIndex;
    private QuantityLine? _pendingQuantity;

    public List<DraftItem> Items { get; } = [];
    public List<OrphanLine> Orphans { get; } = [];

    /// <summary>Ende des Positionsbereichs (Summenzeile): ein noch offener Name ohne Preis bleibt übrig.</summary>
    public void Finish() => ForgetPendingName();

    public void Read(string line, string folded)
    {
        if (ReceiptWords.ContainsAny(folded, layout.NoiseLabels))
        {
            return;
        }
        if (ReceiptWords.TryQuantity(line) is { } quantity)
        {
            ReadQuantity(quantity);
        }
        else if (ReceiptWords.TryAmount(line) is { } amount)
        {
            ReadAmount(amount);
        }
        else if (ReceiptWords.TryUnitTimesCountAtEnd(line) is { } inline)
        {
            var lineAmount = Math.Round(inline.Quantity * inline.UnitPrice, 2, MidpointRounding.AwayFromZero);
            Add(Item(inline.Text, lineAmount) with { Quantity = inline.Quantity, UnitPrice = inline.UnitPrice });
        }
        else if (ReceiptWords.HasLetters(line))
        {
            ForgetPendingName();
            _pendingName = line;
            _pendingIndex = Items.Count > 0 ? Items.Count : null;
        }
    }

    private void ForgetPendingName()
    {
        if (_pendingName is not null && _pendingIndex is { } index)
        {
            Orphans.Add(new OrphanLine(string.Join(' ', _pendingName.Split(' ', StringSplitOptions.RemoveEmptyEntries)), index));
        }
        _pendingName = null;
        _pendingIndex = null;
    }

    /// <summary>Mit Betrag: Position zum Namen darüber. Sonst Menge zur Position darüber – oder zur nächsten.</summary>
    private void ReadQuantity(QuantityLine quantity)
    {
        if (quantity.Amount is { } amount && _pendingName is not null)
        {
            var name = _pendingName;
            _pendingName = null;
            Add(Item(name, amount) with { Quantity = quantity.Quantity, UnitPrice = quantity.UnitPrice });
        }
        else if (Items.Count > 0 && Fits(quantity, Items[^1]))
        {
            Items[^1] = WithQuantity(Items[^1], quantity);
        }
        else
        {
            _pendingQuantity = quantity;
        }
    }

    private void ReadAmount(AmountLine line)
    {
        // Eine Zeile nur mit Betrag übernimmt keinen Namen von oben – das wäre oft der Kopf des Bons; sie bleibt unsicher.
        var name = line.Text;
        if (IsDiscount(ReceiptWords.Fold(name), line.Amount) && Items.Count > 0)
        {
            Add(new DraftItem(ReceiptWords.HasLetters(name) ? name : DiscountText, line.Amount, DraftItemKind.Discount));
            return;
        }

        Add(WithInlineQuantity(name, line.Amount) ?? WithPendingQuantity(Item(name, line.Amount)));
    }

    /// <summary>
    /// Menge in der Artikelzeile selbst: mit Zeilenbetrag („Kochkäse 1,99 € x 3 5,97“) oder ohne – dann ist der Betrag am Ende der
    /// Einzelpreis („Kochkäse 3 x 1,99“). Der Mengenteil verschwindet aus dem Text, damit der Artikelname sauber bleibt.
    /// </summary>
    private DraftItem? WithInlineQuantity(string name, decimal amount)
    {
        if (ReceiptWords.TryInlineQuantity(name, amount) is { } inline)
        {
            return Item(inline.Text, amount) with { Quantity = inline.Quantity, UnitPrice = inline.UnitPrice };
        }
        if (ReceiptWords.TryTrailingCount(name, amount) is { } trailing)
        {
            var lineAmount = Math.Round(trailing.Quantity * amount, 2, MidpointRounding.AwayFromZero);
            return Item(trailing.Text, lineAmount) with { Quantity = trailing.Quantity, UnitPrice = amount };
        }
        return null;
    }

    private DraftItem WithPendingQuantity(DraftItem item) =>
        _pendingQuantity is { } quantity && Fits(quantity, item) ? WithQuantity(item, quantity) : item;

    private void Add(DraftItem item)
    {
        ForgetPendingName();
        Items.Add(item);
        _pendingQuantity = null;
    }

    private DraftItem Item(string text, decimal amount)
    {
        var deposit = ReceiptWords.ContainsAny(ReceiptWords.Fold(text), layout.DepositLabels);
        return new DraftItem(text, amount, deposit ? DraftItemKind.Deposit : DraftItemKind.Article)
        {
            IsUncertain = !ReceiptWords.HasLetters(text) || amount == 0 || (amount < 0 && !deposit)
                          || (total is { } t && Math.Abs(amount) > Math.Abs(t)),
        };
    }

    /// <summary>Text einer Rabattzeile, die nur aus dem Betrag besteht.</summary>
    private const string DiscountText = "Rabatt";

    /// <summary>Rabattwort oder negativer Betrag, der kein Pfand ist (Leergut zählt als eigene Position).</summary>
    private bool IsDiscount(string foldedName, decimal amount) =>
        ReceiptWords.ContainsAny(foldedName, layout.DiscountLabels)
        || (amount < 0 && !ReceiptWords.ContainsAny(foldedName, layout.DepositLabels));

    /// <summary>Menge × Einzelpreis ergibt den Betrag der Position (auf den Cent, wie die Kasse rundet).</summary>
    private static bool Fits(QuantityLine quantity, DraftItem item) =>
        Math.Round(quantity.Quantity * quantity.UnitPrice, 2, MidpointRounding.AwayFromZero) == item.Amount;

    private static DraftItem WithQuantity(DraftItem item, QuantityLine quantity) =>
        item with { Quantity = quantity.Quantity, UnitPrice = quantity.UnitPrice };
}
