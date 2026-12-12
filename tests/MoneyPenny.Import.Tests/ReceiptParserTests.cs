using MoneyPenny.Application.Receipts;
using MoneyPenny.Domain.Receipts;
using MoneyPenny.Import.Receipts;

namespace MoneyPenny.Import.Tests;

/// <summary>
/// Erfundene Bons nach dem üblichen Aufbau deutscher Kassenbons – keine Werte aus echten Belegen. „|“ steht für den
/// Spaltenabstand, den die Zeilenbildung zwischen Artikel und Preis setzt.
/// </summary>
public class ReceiptParserTests
{
    private static readonly ReceiptParser Parser = new();

    private static ReceiptDraft Parse(params string[] lines) =>
        Parser.Parse(new ReceiptText(lines.Select(l => l.Replace("|", TextLineBuilder.ColumnGap)).ToList(), ReceiptTextSource.Ocr));

    private static (string, decimal) Line(DraftItem item) => (item.Text, item.Amount);

    [Fact]
    public void Lidl_WeightGoodsQuantityDiscountAndDeposit()
    {
        var draft = Parse(
            "LIDL",
            "Musterstraße 1",
            "12345 Musterstadt",
            "EUR",
            "Bio Bananen|1,29 A",
            "H-Milch 1,5% 1L|0,99 A",
            "Joghurt Natur|1,98 A",
            "2 x 0,99",
            "Lidl Plus Rabatt|-0,30",
            "Tomaten",
            "0,512 kg x 2,49 EUR/kg|1,27 A",
            "Pfand 0,25 EUR|0,25 B",
            "----------",
            "zu zahlen|5,48",
            "Kartenzahlung|5,48",
            "MwSt-Satz  MwSt  Netto  Brutto",
            "A 7 %  0,34  4,89  5,23",
            "28.11.26 14:23  Filiale 1234");

        Assert.Equal(("Lidl", "Lidl", new DateOnly(2026, 11, 28), (decimal?)5.48m), (draft.Merchant, draft.Layout, draft.PurchaseDate, draft.Total));
        Assert.Equal(
            [("Bio Bananen", 1.29m), ("H-Milch 1,5% 1L", 0.99m), ("Joghurt Natur", 1.98m), ("Lidl Plus Rabatt", -0.30m), ("Tomaten", 1.27m),
                ("Pfand 0,25 EUR", 0.25m)],
            draft.Items.Select(Line));
        Assert.Equal((2m, (decimal?)0.99m), (draft.Items[2].Quantity!.Value, draft.Items[2].UnitPrice));
        Assert.Equal(DraftItemKind.Discount, draft.Items[3].Kind);
        Assert.False(draft.Items[3].IsUncertain);
        Assert.Equal((0.512m, (decimal?)2.49m), (draft.Items[4].Quantity!.Value, draft.Items[4].UnitPrice));
        Assert.Equal(DraftItemKind.Deposit, draft.Items[5].Kind);
        Assert.True(draft.IsBalanced);
        Assert.Empty(draft.Warnings);
    }

    [Fact]
    public void LidlAppReceipt_ToleratesOcrLookalikes_AndIgnoresTheVatSummary()
    {
        // Aufbau wie der Bon aus der Lidl-Plus-App; Händler nur im Fuß erkennbar, Verwechslungen wie von der Windows-OCR.
        var draft = Parse(
            "Musterstraße 1",
            "12345 Musterstadt",
            "EUR",
            "Bananen lose|o, 73 A",
            "0,500 kg x 1,46|EUR/kg",
            "Äpfel grün|O 94 A",
            "Feta|l, 99 A",
            "Preisvorteil|¯ O 20",
            "Brötchen|o, 35 x|4|1,40 A",
            "Lidl Plus Rabatt|-0,30",
            "Zu zahlen|4 , 56",
            "Kreditkarte|4,56",
            "MWST%|MWST|+|Netto|=|Brutto",
            "A 7 %|0,30|4,26|4,56",
            "Summe|0,30|4,26|4,56",
            "26.11.26 18:02",
            "www.lidl.de");

        Assert.Equal(("Lidl", (decimal?)4.56m, new DateOnly(2026, 11, 26)), (draft.Layout, draft.Total, draft.PurchaseDate));
        Assert.Equal(
            [("Bananen lose", 0.73m), ("Äpfel grün", 0.94m), ("Feta", 1.99m), ("Preisvorteil", -0.20m), ("Brötchen", 1.40m),
                ("Lidl Plus Rabatt", -0.30m)],
            draft.Items.Select(Line));
        Assert.Equal((0.5m, (decimal?)1.46m), (draft.Items[0].Quantity!.Value, draft.Items[0].UnitPrice));
        Assert.Equal((4m, (decimal?)0.35m), (draft.Items[4].Quantity!.Value, draft.Items[4].UnitPrice));
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public void VatSummaryLine_IsNoTotal()
    {
        var draft = Parse("LIDL", "Milch|1,09 A", "Zu zahlen", "MWST%|MWST|Netto|Brutto", "Summe|0,07|1,02|1,09");

        Assert.Null(draft.Total);
    }

    [Theory]
    [InlineData("Milch|o, 73 A", "Milch", 0.73)]
    [InlineData("Milch|O,49 A", "Milch", 0.49)]
    [InlineData("Milch|l, 99 A", "Milch", 1.99)]
    [InlineData("Milch|I,39", "Milch", 1.39)]
    [InlineData("Milch|1 99 A", "Milch", 1.99)]
    [InlineData("Milch|O 94 A", "Milch", 0.94)]
    [InlineData("Rabatt|¯ O 24", "Rabatt", -0.24)]
    [InlineData("Rabatt|– 0,24", "Rabatt", -0.24)]
    [InlineData("Milch|12 , 34", "Milch", 12.34)]
    [InlineData("Olivenöl 1L|4,99 A", "Olivenöl 1L", 4.99)]
    [InlineData("Ilex Tee|2,49 A", "Ilex Tee", 2.49)]
    public void RepairOcr_FixesLookalikesInAmounts_ButNotInNames(string line, string text, decimal amount)
    {
        var parsed = ReceiptWords.TryAmount(ReceiptWords.RepairOcr(line.Replace("|", TextLineBuilder.ColumnGap)));

        Assert.Equal((text, amount), (parsed!.Value.Text, parsed.Value.Amount));
    }

    [Fact]
    public void Combined_TakesMissingDigitsLineByLineFromOtherReadings()
    {
        // Je Lesart fehlen andere Nachkommastellen; gleichnamige Rabattzeilen werden der Reihe nach zugeordnet.
        var draft = Parser.ParseCombined([
            Text("LIDL", "Apfel|1,", "Tee|2,", "Preisvorteil|¯|24", "Käse|3,49 A", "Preisvorteil|-0,10", "Zu zahlen|6,51"),
            Text("LIDL", "Apfel|1, 17 A", "Tee|2,", "Preisvorteil|-0,24", "Käse|3,49 A", "Preisvorteil|-0,10", "Zu zahlen|6,51"),
            Text("LIDL", "Apfel|1,", "Tee|2, 19 A", "Preisvorteil|¯", "Käse|3,49 A", "Preisvorteil|-0,10", "Zu zahlen|6,51"),
        ]);

        Assert.Equal([("Apfel", 1.17m), ("Tee", 2.19m), ("Preisvorteil", -0.24m), ("Käse", 3.49m), ("Preisvorteil", -0.10m)],
            draft.Items.Select(Line));
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public void Combined_LeavesNamesWithoutPriceAlone_WhenNoReadingHasOne()
    {
        string[] lines = ["LIDL", "Tomaten", "0,512 kg x 2,49 EUR/kg|1,27 A", "Milch|0,99 A", "zu zahlen|2,26"];

        var combined = Parser.ParseCombined([Text(lines), Text(lines)]);

        Assert.Equal(Parse(lines).Items, combined.Items);
        Assert.True(combined.IsBalanced);
    }

    private static ReceiptText Text(params string[] lines) =>
        new(lines.Select(l => l.Replace("|", TextLineBuilder.ColumnGap)).ToList(), ReceiptTextSource.Ocr);

    [Fact]
    public void Discount_IsItsOwnPosition_OnlyBelowAnItem()
    {
        var draft = Parse("ALDI", "-0,50", "Milch|1,09 A", "-0,20", "Summe|0,39");

        Assert.Equal([("", -0.50m), ("Milch", 1.09m), ("Rabatt", -0.20m)], draft.Items.Select(Line));
        Assert.Equal([DraftItemKind.Article, DraftItemKind.Article, DraftItemKind.Discount], draft.Items.Select(i => i.Kind));
        Assert.True(draft.Items[0].IsUncertain);
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public void OwnProfile_WinsOverTheBuiltInOne_WithTheSameKeyword()
    {
        var own = ReceiptProfile.Create("Lidl Filiale 7", ["LIDL"], totalLabels: ["Betrag"]);
        var text = new ReceiptText(["LIDL", "Milch  1,09 A", "Betrag  1,09"], ReceiptTextSource.Ocr);

        var builtIn = Parser.Parse(text);
        var withOwn = Parser.Parse(text, [own]);

        Assert.Equal(("Lidl", (decimal?)null), (builtIn.Layout, builtIn.Total));
        Assert.Equal(("Lidl Filiale 7", "Lidl Filiale 7", (decimal?)1.09m), (withOwn.Layout, withOwn.Merchant, withOwn.Total));
        Assert.True(withOwn.IsBalanced);
    }

    [Fact]
    public void Aldi_QuantityLineBeforeItem_AndEmptiesReturn()
    {
        var draft = Parse(
            "ALDI SÜD",
            "Musterweg 5, Musterstadt",
            "EUR",
            "2 x 0,89",
            "Brötchen|1,78 A",
            "Kaffee gemahlen 500g|4,99 A",
            "Leergut|-0,75 B",
            "Summe|6,02",
            "Geg. Kartenzahlung|6,02",
            "28.11.2026 09:15");

        Assert.Equal(("Aldi", (decimal?)6.02m), (draft.Merchant, draft.Total));
        Assert.Equal([("Brötchen", 1.78m), ("Kaffee gemahlen 500g", 4.99m), ("Leergut", -0.75m)], draft.Items.Select(Line));
        Assert.Equal(2m, draft.Items[0].Quantity);
        Assert.Equal(DraftItemKind.Deposit, draft.Items[2].Kind);
        Assert.False(draft.Items[2].IsUncertain);
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public void Edeka_CouponSubtotalAndDatePreferredWithTime()
    {
        var draft = Parse(
            "EDEKA Muster",
            "Musterplatz 3",
            "MHD-Aktion bis 01.12.26",
            "Apfel Elstar|2,49 A",
            "Butter|2,19 A",
            "Coupon|-0,50",
            "Zwischensumme|4,18",
            "Pfand|0,25 B",
            "SUMME EUR|4,43",
            "Posten: 3",
            "Bar|5,00",
            "Rückgeld|0,57",
            "Datum 28.11.26  Uhrzeit 18:02");

        Assert.Equal(("Edeka", new DateOnly(2026, 11, 28), (decimal?)4.43m), (draft.Merchant, draft.PurchaseDate, draft.Total));
        Assert.Equal([("Apfel Elstar", 2.49m), ("Butter", 2.19m), ("Coupon", -0.50m), ("Pfand", 0.25m)], draft.Items.Select(Line));
        Assert.Equal(DraftItemKind.Discount, draft.Items[2].Kind);
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public void OtherMerchant_UsesNameFromHeader()
    {
        var draft = Parse(
            "Bäckerei Musterkorn",
            "Hauptstraße 7",
            "Tel. 01234 56789",
            "Roggenbrot|3,40",
            "Croissant|1,20",
            "GESAMT|4,60 €",
            "29.11.2026 08:01");

        Assert.Equal(("Bäckerei Musterkorn", "Allgemein"), (draft.Merchant, draft.Layout));
        Assert.Equal([("Roggenbrot", 3.40m), ("Croissant", 1.20m)], draft.Items.Select(Line));
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public void ToleratesOcrQuirks_SpaceAfterCommaAndTrailingMinus()
    {
        var draft = Parse("ALDI", "Bananen|2, 38 A", "Pfand|0,25-", "Summe|2,13");

        Assert.Equal([("Bananen", 2.38m), ("Pfand", -0.25m)], draft.Items.Select(Line));
        Assert.True(draft.IsBalanced);
    }

    [Fact]
    public void Mismatch_IsReportedWithBothSums()
    {
        var draft = Parse("ALDI", "Milch|2,38", "Bananen|3,47", "Summe|6,94", "28.11.26 10:00");

        Assert.Equal(1.09m, draft.Difference);
        Assert.Equal(["Die Positionen ergeben 5,85 €, der Bon nennt 6,94 € – fehlt eine Zeile oder ist ein Preis falsch erkannt?"],
            draft.Warnings);
    }

    [Fact]
    public void MissingTotalAndDate_AreReported_AndAllLinesCount()
    {
        var draft = Parse("Kiosk Beispiel", "Zeitung|2,50", "Kaugummi|1,20");

        Assert.Null(draft.Total);
        Assert.Equal(2, draft.Items.Count);
        Assert.Contains("Keine Summe gefunden – bitte die Summe laut Bon eintragen.", draft.Warnings);
        Assert.Contains("Kein Kaufdatum gefunden.", draft.Warnings);
    }

    [Fact]
    public void UnreadableOrImplausibleLines_AreMarkedUncertain()
    {
        var draft = Parse("ALDI", "|||  1,20", "Wasser|99,00", "Summe|3,00");

        Assert.True(draft.Items[0].IsUncertain);
        Assert.True(draft.Items[1].IsUncertain);
    }

    [Fact]
    public void SingleLineWithoutPrice_BetweenItems_GetsTheMissingAmountAsUncertain()
    {
        var draft = Parse("ALDI", "Milch|1,09 A", "Kaffee gemahlen", "Bananen|2,38 A", "Summe|8,46", "28.11.26 10:00");

        Assert.Equal([("Milch", 1.09m), ("Kaffee gemahlen", 4.99m), ("Bananen", 2.38m)], draft.Items.Select(Line));
        Assert.True(draft.Items[1] is { IsUncertain: true, AmountFromTotal: true });
        Assert.True(draft.IsBalanced);
        Assert.Equal(["Für „Kaffee gemahlen“ war kein Preis zu lesen – eingesetzt ist die Differenz zur Summe (4,99 €). Bitte prüfen."],
            draft.Warnings);
    }

    [Fact]
    public void SeveralLinesWithoutPrice_AreOnlyReported()
    {
        var draft = Parse("ALDI", "Milch|1,09 A", "Kaffee", "Bananen|2,38 A", "Tee", "Summe|9,00", "28.11.26 10:00");

        Assert.Equal(2, draft.Items.Count);
        Assert.Contains("2 Zeilen ohne Preis zwischen den Positionen – dort fehlen vermutlich Preise.", draft.Warnings);
    }

    [Fact]
    public void LineWithoutPrice_IsIgnoredWhenTheSumAlreadyFits_AndHeaderLinesNeverCount()
    {
        // Zweizeiliger Artikelname bei aufgehender Summe; der Kopf („Musterweg 5“) steht vor der ersten Position.
        var fits = Parse("ALDI", "Musterweg 5", "Milch|1,09 A", "Kaffee gemahlen", "Bohnen|4,99 A", "Summe|6,08");
        var header = Parse("ALDI", "Musterweg 5", "Milch|1,09 A", "Summe|3,00");

        Assert.Equal(2, fits.Items.Count);
        Assert.True(fits.IsBalanced);
        Assert.Single(header.Items);
        Assert.False(header.IsBalanced);
    }

    [Theory]
    [InlineData("Datum: 28,11.2026", 2026, 11, 28)]
    [InlineData("28.11,2026 18:02", 2026, 11, 28)]
    [InlineData("28.11.26", 2026, 11, 28)]
    public void Date_ToleratesCommaReadInsteadOfDot(string line, int year, int month, int day)
    {
        Assert.Equal(new DateOnly(year, month, day), Parse("ALDI", "Milch|1,09", "Summe|1,09", line).PurchaseDate);
    }

    [Fact]
    public void Date_PrefersTseTimestamp_InGermanTime_OverPrintedDateAndAdvertising()
    {
        // Aufbau wie bei Lidl: TSE-Zeitstempel in UTC, Kaufzeit (hier falsch gelesen) und darunter Werbung mit Zeitspanne.
        var draft = Parse("LIDL", "Milch|1,09 A", "Zu zahlen|1,09",
            "2026-11-07T23:30:12.000Z", "2026-11-07T23:30:20.000Z", "0815 123456/78 07.1l.26 00:30",
            "Großer Musterverkauf vom 30.11. bis 05.12.2026");

        Assert.Equal(new DateOnly(2026, 11, 8), draft.PurchaseDate);
    }

    [Theory]
    [InlineData("Aktion vom 30.11. bis 05.12.2026")]
    [InlineData("Gültig bis 31.12.2026")]
    public void Date_IgnoresDateRanges(string advertising)
    {
        Assert.Equal(new DateOnly(2026, 11, 7), Parse("ALDI", "Milch|1,09", "Summe|1,09", "07.11.26", advertising).PurchaseDate);
        Assert.Null(Parse("ALDI", "Milch|1,09", "Summe|1,09", advertising).PurchaseDate);
    }

    [Fact]
    public void Date_DoesNotMistakeAmountsForDates()
    {
        Assert.Null(Parse("ALDI", "Milch|1,09", "Summe|1,09", "12,34 5,67").PurchaseDate);
    }

    [Fact]
    public void Draft_RemembersTheTextSource()
    {
        Assert.Equal(ReceiptTextSource.Ocr, Parse("ALDI", "Summe|1,00").Source);
    }

    private static (string, decimal, decimal?, decimal?) Full(DraftItem item) => (item.Text, item.Amount, item.Quantity, item.UnitPrice);

    [Theory]
    [InlineData("Kochkäse 1,99 € x 3|5,97 A")]
    [InlineData("Kochkäse 1,99 x 3|5,97")]
    [InlineData("Kochkäse 3 x 1,99|5,97 A")]
    [InlineData("Kochkäse 3 Stk x 1,99 €|5,97")]
    [InlineData("Kochkäse 3 x|1,99 A")]
    [InlineData("Kochkäse 1,99 € x 3")]
    public void QuantityInTheArticleLine_BecomesQuantityAndUnitPrice(string line)
    {
        var draft = Parse("ALDI", "Milch|1,09 A", line, "Summe|7,06");

        Assert.Equal(("Kochkäse", 5.97m, (decimal?)3m, (decimal?)1.99m), Full(draft.Items[1]));
        Assert.True(draft.IsBalanced);
    }

    [Theory]
    [InlineData("Wasser 6x1,5L|0,89 A", "Wasser 6x1,5L")]          // Packungsgröße, kein Preis
    [InlineData("Saft 2 x 1,00|2,49 A", "Saft 2 x 1,00")]          // Produkt passt nicht zum Zeilenbetrag
    [InlineData("Brötchen 4 Stk|1,16 A", "Brötchen 4 Stk")]
    public void NumbersThatAreNoQuantity_StayInTheName(string line, string text)
    {
        var item = Parse("ALDI", line, "Summe|9,99").Items[0];

        Assert.Equal(text, item.Text);
        Assert.Null(item.Quantity);
    }

    [Fact]
    public void WeightInTheLine_IsRecognizedToo()
    {
        var item = Parse("ALDI", "Bananen 2,49 x 0,512|1,27", "Summe|1,27").Items[0];

        Assert.Equal(("Bananen", 1.27m, (decimal?)0.512m, (decimal?)2.49m), Full(item));
    }

    [Fact]
    public void EmptyText_GivesEmptyDraftWithWarnings()
    {
        var draft = Parser.Parse(new ReceiptText([], ReceiptTextSource.Ocr));

        Assert.Empty(draft.Items);
        Assert.Contains("Keine Positionen erkannt.", draft.Warnings);
    }
}
