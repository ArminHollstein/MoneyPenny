using MoneyPenny.Import.Pdf.Ing;
using UglyToad.PdfPig.Content;
using UglyToad.PdfPig.Core;
using UglyToad.PdfPig.Fonts.Standard14Fonts;
using UglyToad.PdfPig.Writer;

namespace MoneyPenny.Import.Tests;

/// <summary>PDF-Kontoauszüge im Layout der ING (so, wie der PDF-Leser die Zeilen liefert) – alle Werte erfunden.</summary>
public class IngAccountStatementTests
{
    private const string Footer = "ING-DiBa AG · Theodor-Heuss-Allee 2 · 60486 Frankfurt am Main";

    private static StatementLine L(string text, string? amount = null) => new(text, amount);

    private static IReadOnlyList<StatementLine> CheckingHeader(int page) =>
    [
        L("Datum 31.10.2026"),
        L("Alter Saldo 1.000,00 Euro"),
        L("Neuer Saldo 1.155,10 Euro"),
        L("IBAN DE12 5001 0517 1234 5678 90"),
        L($"Seite {page} von 2"),
        L("Girokonto Nummer 1234567890"),
        L("Kontoauszug Oktober 2026"),
        L("Buchung Buchung / Verwendungszweck Betrag (EUR)"),
        L("Valuta"),
    ];

    [Fact]
    public void Checking_ReadsBookingsAcrossPages_WithRunningBalance()
    {
        var page1 = CheckingHeader(1).Concat(
        [
            L("01.10.2026 Lastschrift VISA BAECKEREI MUSTER", "-4,90"),
            L("30.09.2026 NR XXXX 1234 BAECKEREI MUSTER KAUFUMSATZ 29.09"),
            L("ARN 1234567890"),
            L("02.10.2026 Gutschrift Erika Musterfrau", "200,00"),
            L("02.10.2026 Miete Oktober 2026 Betrag 12,50 anteilig"),
            L(Footer),
            L("Kunden-Nr. 1234 · BIC INGDDEFFXXX"),
        ]);
        var page2 = CheckingHeader(2).Concat(
        [
            L("05.10.2026 Lastschrift Stadtwerke Musterstadt", "-40,00"),
            L("05.10.2026 Abschlag Strom"),
            L("Mandat: M-123"),
            L("Referenz: R-456"),
            L("31.10.2026 Abschluss", "0,00"),
            L("31.10.2026"),
            L("Neuer Saldo", "1.155,10"),
            L("Abschluss für Konto 1234567890"),
            L("01.10.2026 bis 31.10.2026 Zins 0,25 % 0,00"),
        ]);

        var statement = IngAccountStatementReader.Parse([page1.ToList(), page2.ToList()]);

        var account = Assert.Single(statement!.Accounts);
        Assert.Equal("DE12500105171234567890", account.Iban);
        Assert.All(account.Rows, r => Assert.True(r.IsValid, r.Error));
        Assert.Equal([-4.90m, 200.00m, -40.00m, 0m], account.Rows.Select(r => r.Amount!.Value));
        Assert.Equal([995.10m, 1195.10m, 1155.10m, 1155.10m], account.Rows.Select(r => r.Balance!.Value));

        var card = account.Rows[0];
        Assert.Equal(new DateOnly(2026, 10, 1), card.BookingDate);
        Assert.Equal(new DateOnly(2026, 9, 30), card.ValueDate);
        Assert.Equal("Lastschrift", card.BookingText);
        Assert.Equal("VISA BAECKEREI MUSTER", card.Counterparty);
        Assert.Equal("NR XXXX 1234 BAECKEREI MUSTER KAUFUMSATZ 29.09 ARN 1234567890", card.Purpose);

        // Zahl im Verwendungszweck ist kein Betrag; Fußzeile ist kein Verwendungszweck.
        Assert.Equal("Miete Oktober 2026 Betrag 12,50 anteilig", account.Rows[1].Purpose);

        var debit = account.Rows[2];
        Assert.Equal("Abschlag Strom", debit.Purpose);
        Assert.Equal($"Mandat: M-123{Environment.NewLine}Referenz: R-456", debit.Notes);
        Assert.Equal("", account.Rows[3].Counterparty);
    }

    [Fact]
    public void Checking_ReportsMismatchWithClosingBalance()
    {
        var lines = CheckingHeader(1).Concat(
        [
            L("01.10.2026 Lastschrift VISA BAECKEREI MUSTER", "-4,90"),
            L("01.10.2026 Kaufumsatz"),
            L("Neuer Saldo", "1.155,10"),
            L(Footer),
        ]).ToList();

        var account = IngAccountStatementReader.Parse([lines])!.Accounts[0];

        var error = Assert.Single(account.Rows, r => !r.IsValid);
        Assert.Contains("995,10", error.Error);
        Assert.Contains("1.155,10", error.Error);
    }

    [Fact]
    public void Savings_ReadsEveryAccountOfTheStatement()
    {
        List<StatementLine> lines =
        [
            L("Datum 31.12.2026"),
            L("Kontoauszug 2026"),
            L("Valuta Vorgang Euro"),
            L("VL-Sparen Vertrag bis 31.12.2026"),
            L("IBAN DE12 5001 0517 1111 1111 11 / Kontonummer 1111111111"),
            L("30.12.2025 alter Saldo", "2.000,00"),
            L("27.01.2026 Sparleistung", "40,00"),
            L("31.12.2026 Zinsgutschrift", "1,50"),
            L("31.12.2026 neuer Saldo", "2.041,50"),
            L("VL-Sparen Vertrag bis 31.12.2032"),
            L("IBAN DE12 5001 0517 2222 2222 22 / Kontonummer 2222222222"),
            L("alter Saldo", "0,00"),
            L("24.02.2026 Sparleistung", "40,00"),
            L("31.12.2026 neuer Saldo", "40,00"),
            L("Hinweis zur Kapitalertragsteuer 2026"),
            L(Footer),
        ];

        var statement = IngAccountStatementReader.Parse([lines])!;

        Assert.Equal(["DE12500105171111111111", "DE12500105172222222222"], statement.Accounts.Select(a => a.Iban));
        var first = statement.Accounts[0];
        Assert.Equal([2040.00m, 2041.50m], first.Rows.Select(r => r.Balance!.Value));
        Assert.Equal("Zinsgutschrift", first.Rows[1].BookingText);
        Assert.Equal(new DateOnly(2026, 12, 31), first.Rows[1].ValueDate);
        var second = Assert.Single(statement.Accounts[1].Rows);
        Assert.Equal(40.00m, second.Balance);
    }

    [Fact]
    public void SecurityDocument_IsNoAccountStatement()
    {
        List<StatementLine> lines = [L("Wertpapierabrechnung Kauf"), L("ISIN (WKN) IE00B4L5Y983 (A0RPWH)"), L(Footer)];

        Assert.Null(IngAccountStatementReader.Parse([lines]));
    }

    [Fact]
    public void Read_SplitsAmountColumnByPosition()
    {
        var builder = new PdfDocumentBuilder();
        var font = builder.AddStandard14Font(Standard14Font.Helvetica);
        var page = builder.AddPage(PageSize.A4);
        void Text(string text, double x, double y) => page.AddText(text, 9, new PdfPoint(x, y), font);
        Text("Alter Saldo 100,00 Euro", 312, 640);
        Text("IBAN DE12 5001 0517 1234 5678 90", 312, 600);
        Text("Buchung Buchung / Verwendungszweck Betrag (EUR)", 71, 500);
        Text("01.10.2026 Gutschrift Erika Musterfrau", 71, 460);
        Text("25,00", 521, 460);
        Text("01.10.2026 Taschengeld 12,50 und 12,50", 71, 448);
        Text("Neuer Saldo", 142, 420);
        Text("125,00", 516, 420);
        Text("ING-DiBa AG", 69, 41);

        var account = new IngAccountStatementReader().Read(builder.Build())!.Accounts.Single();

        var row = Assert.Single(account.Rows);
        Assert.Equal(25.00m, row.Amount);
        Assert.Equal("Taschengeld 12,50 und 12,50", row.Purpose);
        Assert.Equal(125.00m, row.Balance);
    }
}
