using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Import.Pdf;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Import.Tests;

/// <summary>
/// Belegzeilen im Layout des ING Direkt-Depots (so, wie der PDF-Leser sie zusammensetzt) – alle Werte erfunden.
/// </summary>
public class IngDocumentParserTests
{
    private const string Footer = "ING-DiBa AG · Theodor-Heuss-Allee 2 · 60486 Frankfurt am Main";

    private static SecurityDocument Parse(params string[] lines) => IngSecurityDocumentReader.Parse([.. lines, Footer]);

    [Fact]
    public void SavingsPlanBuy_WithFractionalShares()
    {
        var doc = Parse(
            "Depotinhaber: Erika Musterfrau",
            "Direkt-Depot Nr.: 5512345678",
            "Datum: 16.11.2026",
            "Wertpapierabrechnung Kauf aus Sparplan",
            "Ordernummer 123456789.001",
            "ISIN (WKN) IE00B6R52259 (A1JMDF)",
            "Wertpapierbezeichnung iShsV-MSCI All Cnt.Wld UC.ETF",
            "Registered Shares USD (Acc) oN",
            "Nominale Stück 2,36975",
            "Kurs EUR 42,2199",
            "Handelsplatz Xetra",
            "Ausführungstag / -zeit 16.11.2026 um 09:05:13 Uhr",
            "Kurswert EUR 100,05",
            "Zwischensumme EUR 100,05",
            "Endbetrag zu Ihren Lasten EUR 100,05",
            "Abrechnungs-IBAN DE00 0000 0000 0000 0000 00",
            "Valuta 18.11.2026");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((SecurityDocumentKind.Buy, "Kauf aus Sparplan", "5512345678"), (doc.Kind, doc.Title, doc.DepotNumber));
        Assert.Equal((SecurityTransactionType.Buy, "IE00B6R52259", "A1JMDF"), (t.Type, t.Security.Isin, t.Security.Wkn));
        Assert.Equal(("iShsV-MSCI All Cnt.Wld UC.ETF", "Registered Shares USD (Acc) oN"), (t.Security.Name, t.Security.Details));
        Assert.Equal((2.36975m, 42.2199m, 0m, -100.05m), (t.Quantity, t.Price, t.Fees, t.CashAmount));
        Assert.Equal((new DateOnly(2026, 11, 16), new DateOnly(2026, 11, 18), "123456789.001", true),
            (t.Date, t.ValueDate, t.OrderNumber, t.IsSavingsPlan));
        Assert.Empty(doc.Warnings);
    }

    [Fact]
    public void Buy_WithCommission_AndWholeShares()
    {
        var doc = Parse(
            "Wertpapierabrechnung Kauf",
            "ISIN (WKN) DE0007037129 (703712)",
            "Wertpapierbezeichnung RWE AG",
            "Inhaber-Aktien o.N.",
            "Nominale Stück 30",
            "Kurs EUR 35,12",
            "Ausführungstag / -zeit 17.10.2025 um 12:28:34 Uhr",
            "Kurswert EUR 1.053,60",
            "Provision EUR 4,90",
            "Handelsplatzgebühr EUR 1,50",
            "Endbetrag zu Ihren Lasten EUR 1.060,00",
            "Valuta 21.10.2025");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((30m, 35.12m, 6.40m, -1060.00m, false), (t.Quantity, t.Price, t.Fees, t.CashAmount, t.IsSavingsPlan));
        Assert.Empty(doc.Warnings);
    }

    [Fact]
    public void Buy_WarnsWhenTotalDoesNotAddUp()
    {
        var doc = Parse(
            "Wertpapierabrechnung Kauf",
            "ISIN (WKN) DE0007037129 (703712)",
            "Wertpapierbezeichnung RWE AG",
            "Nominale Stück 10",
            "Kurs EUR 35,00",
            "Ausführungstag / -zeit 17.10.2025 um 12:28:34 Uhr",
            "Kurswert EUR 350,00",
            "Endbetrag zu Ihren Lasten EUR 359,90");

        Assert.Single(doc.Transactions);
        Assert.Contains(doc.Warnings, w => w.StartsWith("Endbetrag laut Beleg -359,90 €, berechnet -350,00 €"));
    }

    [Fact]
    public void Sell_WithTaxesAndExemption()
    {
        var doc = Parse(
            "Wertpapierabrechnung Verkauf",
            "ISIN (WKN) DE000A0D6554 (A0D655)",
            "Wertpapierbezeichnung Nordex SE",
            "Nominale Stück 50",
            "Kurs EUR 12,40",
            "Ausführungstag / -zeit 03.03.2026 um 10:00:00 Uhr",
            "Kurswert EUR 620,00",
            "Provision EUR 4,90",
            "Kapitalertragsteuer 25,00 % auf 80,00 EUR EUR 20,00",
            "Solidaritätszuschlag 5,50 % auf 20,00 EUR EUR 1,10",
            "Mit Sparer-Pauschbetrag verrechnet EUR -40,00",
            "Endbetrag zu Ihren Gunsten EUR 594,00");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((SecurityTransactionType.Sell, 4.90m, 21.10m, 40.00m, 594.00m), (t.Type, t.Fees, t.Taxes, t.ExemptionUsed, t.CashAmount));
        Assert.Empty(doc.Warnings);
    }

    [Fact]
    public void Dividend_InForeignCurrency_WithWithholdingTax()
    {
        var doc = Parse(
            "Dividendengutschrift",
            "ISIN (WKN) US0378331005 (865985)",
            "Wertpapierbezeichnung Apple Inc.",
            "Registered Shares o.N.",
            "Nominale Stück 20",
            "Ex-Tag 10.02.2026",
            "Zahltag 13.02.2026",
            "Ertragsausschüttung per Stück 0,26 USD",
            "Devisenkurs EUR / USD 1,0400",
            "Brutto USD 5,20",
            "Brutto EUR 5,00",
            "QuSt 15,00 % auf 5,00 EUR EUR 0,75",
            "Kapitalertragsteuer 25,00 % auf 5,00 EUR EUR 0,50",
            "Solidaritätszuschlag 5,50 % auf 0,50 EUR EUR 0,02",
            "Gesamtbetrag zu Ihren Gunsten EUR 3,73");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((SecurityDocumentKind.Dividend, SecurityTransactionType.Dividend), (doc.Kind, t.Type));
        Assert.Equal((5.00m, 1.27m, 3.73m, new DateOnly(2026, 2, 13)), (t.Amount, t.Taxes, t.CashAmount, t.Date));
        Assert.Empty(doc.Warnings);
    }

    [Fact]
    public void Distribution_DerivesTaxesFromNetAmount_WhenNoTaxLines()
    {
        var doc = Parse(
            "Ausschüttung",
            "ISIN (WKN) IE00B1TXK627 (A0MM0S)",
            "Wertpapierbezeichnung iShsII-Global Water UCITS ETF",
            "Nominale Stück 40",
            "Zahltag 27.03.2026",
            "Brutto EUR 10,00",
            "Gesamtbetrag zu Ihren Gunsten EUR 8,15");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((10.00m, 1.85m), (t.Amount, t.Taxes));
    }

    [Fact]
    public void AdvanceLumpSum_WithTax()
    {
        var doc = Parse(
            "Vorabpauschale",
            "ISIN (WKN) IE00B1TXK627 (A0MM0S)",
            "Wertpapierbezeichnung iShsII-Global Water UCITS ETF",
            "Nominale Stück 40",
            "Vorabpauschale per Stück 1,25 EUR",
            "Ex-Tag 02.01.2026",
            "Zahltag 02.01.2026",
            "Gesamtbetrag zu Ihren Lasten EUR 9,23",
            "Vorabpauschale gem. § 18 InvStG 50,00 EUR",
            "abzgl. Teilfreistellungsbetrag 30,00 % 15,00 EUR",
            "Kapitalertragsteuer 25,00 % auf 35,00 EUR 8,75 EUR",
            "Solidaritätszuschlag 5,50 % auf 8,75 EUR 0,48 EUR");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((SecurityTransactionType.AdvanceLumpSum, 50.00m, 9.23m, -9.23m), (t.Type, t.Amount, t.Taxes, t.CashAmount));
    }

    [Fact]
    public void AdvanceLumpSum_CoveredByExemption_HasNoCashFlow()
    {
        var doc = Parse(
            "Vorabpauschale",
            "ISIN (WKN) IE00B1TXK627 (A0MM0S)",
            "Nominale Stück 40",
            "Zahltag 02.01.2026",
            "Gesamtbetrag zu Ihren Gunsten EUR 0,00",
            "Vorabpauschale gem. § 18 InvStG 50,00 EUR",
            "Mit Sparer-Pauschbetrag verrechnet -35,00 EUR");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((50m, 0m, 35m, (decimal?)null), (t.Amount, t.Taxes, t.ExemptionUsed, t.CashAmount));
    }

    [Fact]
    public void AdvanceLumpSum_ExemptionPrintedWithoutSign_IsStoredPositive()
    {
        var doc = Parse(
            "Vorabpauschale",
            "ISIN (WKN) IE00B1TXK627 (A0MM0S)",
            "Nominale Stück 40",
            "Zahltag 02.01.2026",
            "Gesamtbetrag zu Ihren Gunsten EUR 0,00",
            "Vorabpauschale gem. § 18 InvStG 50,00 EUR",
            "Mit Sparer-Pauschbetrag verrechnet 35,00 EUR");

        Assert.Equal(35m, Assert.Single(doc.Transactions).ExemptionUsed);
    }

    [Fact]
    public void DepotStatement_ReadsHoldingsWithPrices()
    {
        var doc = Parse(
            "Depotauszug per 31.03.2026",
            "Stücke/Nominale Wertpapier-Informationen Kurs Kurswert",
            "12 Stück RWE AG 35,12 EUR 421,44 EUR",
            "Inhaber-Aktien o.N.",
            "ISIN (WKN): DE0007037129 (703712)",
            "25,37415 Stück iShsV-MSCI ACWI UCITS ETF 46,29 EUR 1.174,57 EUR",
            "Registered Shares USD (Acc) oN",
            "ISIN (WKN): IE00B6R52259 (A1JMDF)",
            "Verwahrart: Wertpapierrechnung",
            "Anzahl Posten: 2 Gesamtkurswert 1.596,01 EUR");

        Assert.Equal((SecurityDocumentKind.DepotStatement, new DateOnly(2026, 3, 31)), (doc.Kind, doc.Date));
        Assert.Equal(
            [("DE0007037129", "RWE AG", 12m, 35.12m), ("IE00B6R52259", "iShsV-MSCI ACWI UCITS ETF", 25.37415m, 46.29m)],
            doc.Holdings.Select(h => (h.Security.Isin, h.Security.Name, h.Quantity, h.Price!.Value)));
        Assert.Empty(doc.Warnings);
    }

    [Fact]
    public void TransferIn_CreatesDeliveriesWithoutCostBasis()
    {
        var doc = Parse(
            "Übertrag Eingang",
            "Nominale / Stück Wertpapier-Informationen Schlusstag Auftragsnummer",
            "8 Stück Nordex SE 22.11.2023 987654321",
            "Inhaber-Aktien o.N.",
            "ISIN (WKN): DE000A0D6554 (A0D655)");

        var t = Assert.Single(doc.Transactions);
        Assert.Equal((SecurityTransactionType.DeliveryIn, "Nordex SE", 8m, 0m, new DateOnly(2023, 11, 22)),
            (t.Type, t.Security.Name, t.Quantity, t.Price, t.Date));
        Assert.Contains(doc.Warnings, w => w.Contains("Einstand"));
    }

    [Fact]
    public void CostReport_IsInformational() =>
        Assert.Equal(SecurityDocumentKind.Informational, Parse("Kostenaufstellung zu Ihrem Direkt-Depot für das Jahr 2025").Kind);

    [Fact]
    public void RedactedValues_YieldWarningsInsteadOfTransactions()
    {
        var doc = Parse(
            "Wertpapierabrechnung Kauf",
            "ISIN (WKN) IE00B6R52259 (A1JMDF)",
            "Nominale Stück",
            "Kurs EUR",
            "Ausführungstag / -zeit 17.10.2025 um 12:28:34 Uhr");

        Assert.Empty(doc.Transactions);
        Assert.Equal(["Stückzahl nicht lesbar.", "Kurs nicht lesbar."], doc.Warnings);
    }

    [Fact]
    public void OtherBanks_AreNotRecognized()
    {
        var doc = IngSecurityDocumentReader.Parse(["Wertpapierabrechnung Kauf", "Musterbank AG"]);
        Assert.Equal(SecurityDocumentKind.Unknown, doc.Kind);
    }

    [Theory]
    [InlineData("1.234,56", 1234.56)]
    [InlineData("12,50000", 12.5)]
    [InlineData("12.50000", 12.5)]
    [InlineData("42,2199", 42.2199)]
    [InlineData("12", 12.0)]
    [InlineData("1.000", 1000.0)]
    [InlineData("-3,17", -3.17)]
    public void GermanNumbers(string text, double expected) => Assert.Equal((decimal)expected, GermanNumber.Parse(text));
}
