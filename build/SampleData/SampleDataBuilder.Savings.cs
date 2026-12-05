using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Counterparties;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.SampleData;

/// <summary>Sparbrief und Festgeld, Steuerangaben, gespeicherte Websites und Notizen.</summary>
internal sealed partial class SampleDataBuilder
{
    private Account _certificate = null!, _fixedDeposit = null!;

    /// <summary>
    /// Sparbrief: vor gut einem Jahr per Umbuchung vom Tagesgeld befüllt, Zinsen jährlich. Festgeld: vor drei Wochen vom Girokonto
    /// überwiesen – nur die Abbuchung mit der Festgeld-IBAN ist da (wie bei Konten ohne eigenen Auszug), die Gegenbuchung schlägt
    /// „Umbuchungen finden“ vor.
    /// </summary>
    private void AddSavingsCertificate()
    {
        var bank = _checking.Bank!;
        _certificate = NewAccount("Sparbrief", bank, AccountType.FixedDeposit, "DE12500105170648489890", 0, "#B5651D", 5, interest: 3.0m);
        _fixedDeposit = NewAccount("Festgeld 6 Monate", bank, AccountType.FixedDeposit, "DE91100000000123456789", 0, "#D4A017", 6, interest: 2.8m);
        var funded = Day(Today.AddMonths(-14), 2);
        _certificate.MaturityDate = funded.AddYears(2);
        _fixedDeposit.OpeningDate = Today.AddDays(-25);
        _fixedDeposit.MaturityDate = Today.AddDays(-21).AddMonths(6);
        Db.Accounts.AddRange(_certificate, _fixedDeposit);
        Db.SaveChanges();   // Umbuchungen brauchen die Ids der Konten

        AddTransfer(_savings, _certificate, funded, 5000, "Anlage Sparbrief 2 Jahre");
        Add(_certificate, funded.AddYears(1), 150m, "ING", "Zinsen Sparbrief", "Zinsen");

        var toFixedDeposit = Add(_checking, Today.AddDays(-21), -3000m, "Max Beispiel", $"Anlage Festgeld {_fixedDeposit.Iban}", null);
        toFixedDeposit.CounterpartyIban = _fixedDeposit.Iban;
    }

    /// <summary>Freistellungsauftrag je Jahr, steuerrelevante Kategorien mit Spenden und Weiterbildung.</summary>
    private void AddTaxDetails()
    {
        for (var year = _start.Year; year <= Today.Year; year++)
        {
            Db.TaxExemptionOrders.Add(new TaxExemptionOrder { BankId = _checking.BankId!.Value, Year = year, Amount = 1000m });
        }
        _categories["Spenden"].IsTaxRelevant = true;
        _categories["Kurse"].IsTaxRelevant = true;
        for (var month = new DateOnly(_start.Year, 9, 1); month <= Today; month = month.AddYears(1))
        {
            Add(_checking, Day(month, 8), -Amount(80, 140), "Volkshochschule Beispielstadt", "Kursgebühr Englisch", "Kurse");
        }
    }

    private void AddWebsitesAndNotes()
    {
        Db.CounterpartyLinks.AddRange(
            new CounterpartyLink { Key = CounterpartyWeb.KeyOf("StreamFlix"), Url = "https://streamflix.example" },
            new CounterpartyLink { Key = CounterpartyWeb.KeyOf("FitZone Studio"), Url = "https://fitzone.example" });

        var tracked = Db.ChangeTracker.Entries<Domain.Transactions.Transaction>().Select(e => e.Entity).ToList();
        if (tracked.LastOrDefault(t => t.Counterparty == "Hotel Meerblick") is { } hotel)
        {
            hotel.Notes = "Ferienwohnung, 7 Nächte inkl. Endreinigung";
        }
        if (tracked.LastOrDefault(t => t.Counterparty == "Werkstatt Meier") is { } garage)
        {
            garage.Notes = "Inspektion mit Ölwechsel";
        }
    }
}
