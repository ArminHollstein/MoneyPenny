using System.Text;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;
using MoneyPenny.Import.Csv;
using MoneyPenny.Import.Pdf.Ing;

namespace MoneyPenny.Data.Tests;

public class ReconciliationDiagnosisTests
{
    private static readonly byte[] Csv = Encoding.UTF8.GetBytes(
        """
        Umsatzanzeige;Datei erstellt am: 16.11.2026 18:00

        IBAN;DE89 3704 0044 0532 0130 00
        Kontoname;Girokonto

        Buchung;Valuta;Auftraggeber/Empfänger;Buchungstext;Verwendungszweck;Saldo;Währung;Betrag;Währung
        05.11.2026;05.11.2026;Bäckerei Müller;Lastschrift;Kartenzahlung;1.923,10;EUR;-20,00;EUR
        03.11.2026;03.11.2026;Tankstelle;Lastschrift;Tanken;1.943,10;EUR;-56,90;EUR
        01.11.2026;01.11.2026;Musterfirma GmbH;Gehalt/Rente;Gehalt 11/2026;2.000,00;EUR;2.000,00;EUR
        """);

    private static async Task<(ImportService Service, ImportPreview Preview, int Giro)> PrepareAsync(TestDatabase db, bool withManualBooking)
    {
        var bankId = (await new BankService(db.Factory).GetAllAsync()).First().Id;
        var giro = await new AccountService(db.Factory).SaveAsync(new AccountDraft(
            null, "Girokonto", bankId, AccountType.Checking, "DE89370400440532013000", "EUR", 0m, new DateOnly(2026, 11, 1), null, null, null, null));
        if (withManualBooking)
        {
            await new TransactionService(db.Factory).SaveAsync(new TransactionDraft(null, giro, new DateOnly(2026, 11, 3), null, -56.90m,
                "Aral", null, "von Hand erfasst", null, null, [new SplitLine(-56.90m, null)], [], false));
        }
        var service = new ImportService(db.Factory, new CsvStatementParser(), new IngAccountStatementReader());
        var profile = (await service.DetectAsync(Csv)).Profile!;
        return (service, await service.PreviewAsync("umsatz.csv", Csv, profile.Id, giro), giro);
    }

    [Fact]
    public async Task ManualBookingInPeriod_IsNamedAsCause()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, preview, _) = await PrepareAsync(db, withManualBooking: true);

        var result = await service.ImportAsync(preview,
            preview.Rows.Where(r => r.SelectedByDefault).Select(r => new ImportDecision(r.Index, null, false)).ToList(),
            new ImportOptions(CreateCheckpoint: true, ApplyOpeningBalance: false));

        Assert.Equal(-56.90m, result.Reconciliation!.Value.Difference);
        var hint = Assert.Single(result.Hints, h => h.Explains);
        Assert.Contains("stammen nicht aus ihr", hint.Text);
    }

    [Fact]
    public async Task DeselectedRow_IsNamedAsCause()
    {
        await using var db = await TestDatabase.CreateAsync();
        var (service, preview, _) = await PrepareAsync(db, withManualBooking: false);
        var tankstelle = preview.Rows.Single(r => r.Counterparty == "Tankstelle").Index;

        var result = await service.ImportAsync(preview,
            preview.Rows.Where(r => r.Index != tankstelle).Select(r => new ImportDecision(r.Index, null, false)).ToList(),
            new ImportOptions(CreateCheckpoint: true, ApplyOpeningBalance: false));

        Assert.Equal(56.90m, result.Reconciliation!.Value.Difference);
        Assert.Contains("nicht übernommen", Assert.Single(result.Hints, h => h.Explains).Text);
        Assert.Contains("Ursache gefunden", ReconciliationDiagnosis.Describe(result.Hints));
    }
}
