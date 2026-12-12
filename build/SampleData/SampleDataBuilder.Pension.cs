using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.SampleData;

/// <summary>Riester-Vertrag mit monatlichen Beiträgen vom Girokonto und einer Standmitteilung je Jahr.</summary>
internal sealed partial class SampleDataBuilder
{
    private const string RiesterContract = "RV-2019-4471";
    private const decimal RiesterContribution = 100m;

    private Account _riester = null!;

    /// <summary>
    /// Anfangsstand laut Mitteilung zum Beginn der Beispieldaten, danach 100 € im Monat als Umbuchung (Vertragsnummer im
    /// Verwendungszweck, wie sie die Erkennung beim Import findet). Zum Jahresende je eine Standmitteilung mit Zulage und
    /// Erträgen; die Differenz steht wie in der App als Wertentwicklung auf dem Konto.
    /// </summary>
    private void AddPensionContract()
    {
        var provider = new Bank { Name = "Beispiel Lebensversicherung", Color = "#7C6FD8" };
        Db.Banks.Add(provider);
        _riester = NewAccount("Riester-Rente", provider, AccountType.Riester, null, 8000m, "#7C6FD8", 7);
        _riester.ContractNumber = RiesterContract;
        _riester.MaturityDate = new DateOnly(Today.Year + 30, 3, 1);
        Db.Accounts.Add(_riester);
        Db.SaveChanges();   // Umbuchungen brauchen die Id des Vertrags

        var contributions = new List<BalanceEntry>();
        for (var month = _start.AddMonths(1); month <= Today; month = month.AddMonths(1))
        {
            AddTransfer(_checking, _riester, month, RiesterContribution, $"Riester-Beitrag Vertrag {RiesterContract}");
            contributions.Add(new BalanceEntry(0, month, RiesterContribution));
        }

        var statements = YearEndStatements(contributions);
        foreach (var statement in statements)
        {
            Db.BalanceCheckpoints.Add(new BalanceCheckpoint
            {
                AccountId = _riester.Id, Date = statement.Date, StatementBalance = statement.Value,
                Source = CheckpointSource.Manual, Note = PensionService.CheckpointNote,
            });
        }
        foreach (var valuation in PensionStatements.Valuations(_riester, contributions, statements))
        {
            Db.Transactions.Add(Transaction.Create(_riester.Id, valuation.Date, valuation.Amount, PensionService.Counterparty,
                $"Wertentwicklung laut Standmitteilung vom {valuation.Date:dd.MM.yyyy}", kind: TransactionKind.Valuation));
        }
    }

    /// <summary>Wert zum 31.12. jedes abgeschlossenen Jahres: bisheriger Stand plus 2,5 % Ertrag und 175 € Grundzulage.</summary>
    private List<PensionStatement> YearEndStatements(IReadOnlyList<BalanceEntry> contributions)
    {
        var statements = new List<PensionStatement>();
        var value = _riester.OpeningBalance;
        var since = _start;
        for (var year = _start.Year; year < Today.Year; year++)
        {
            var date = new DateOnly(year, 12, 31);
            value += contributions.Where(c => c.BookingDate >= since && c.BookingDate <= date).Sum(c => c.Amount);
            value = Math.Round(value * 1.025m + 175m, 2);
            statements.Add(new PensionStatement(date, value));
            since = date.AddDays(1);
        }
        return statements;
    }
}
