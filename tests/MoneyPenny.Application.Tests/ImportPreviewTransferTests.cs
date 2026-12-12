using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Tests;

/// <summary>Umbuchungen in der Importvorschau: per IBAN erkanntes Zielkonto, vorhandene oder anzulegende Gegenbuchung.</summary>
public class ImportPreviewTransferTests
{
    private const int Extra = 1, Savings = 2, Daily = 3;
    private const string ExtraIban = "DE89370400440532013000";
    private const string SavingsIban = "DE02120300000000202051";
    private static readonly DateOnly Day = new(2026, 11, 30);

    private static readonly Account[] Accounts =
    [
        new() { Id = Extra, Name = "Extra-Konto", Iban = ExtraIban, OpeningDate = new DateOnly(2026, 1, 1) },
        new() { Id = Savings, Name = "Sparbrief", Iban = SavingsIban, OpeningDate = new DateOnly(2026, 1, 1) },
        new() { Id = Daily, Name = "Tagesgeld", OpeningDate = new DateOnly(2026, 1, 1) },
    ];

    private static IReadOnlyList<ImportPreviewRow> Build(IReadOnlyList<TransferCandidate> candidates, IReadOnlyList<CategoryRule>? rules,
        params StatementRow[] rows)
    {
        var context = new ImportContext(Accounts[0], [], rules ?? [], candidates, Accounts.ToDictionary(a => a.Id, a => a.Name))
        {
            TargetDetector = new TransferTargetDetector(Accounts),
        };
        return ImportPreviewBuilder.Build("a.csv", null, new ParsedStatement("UTF-8", new Dictionary<string, string>(), [], rows, null),
            context, null).Rows;
    }

    private static StatementRow Line(decimal amount, string purpose, int line = 2) =>
        new(line, Day, Day.AddDays(-2), amount, "Muster", purpose, "Ueberweisung", null, null, null);

    private static readonly CategoryRule MusterRule = new()
    {
        Name = "Muster",
        CategoryId = 5,
        Conditions = [new RuleCondition { Field = RuleField.Counterparty, Operator = RuleOperator.Contains, Text = "Muster" }],
    };

    [Fact]
    public void OwnIbanWithoutCounterBooking_SuggestsCreatingTheCounterpart()
    {
        var row = Assert.Single(Build([], [MusterRule], Line(-10_000m, $"{ExtraIban} an {SavingsIban}")));

        Assert.Equal(new CounterpartSuggestion(Savings, "Sparbrief"), row.Counterpart);
        Assert.Null(row.Transfer);
        Assert.Null(row.SuggestedCategoryId);
    }

    [Fact]
    public void OwnIban_PrefersTheCounterBookingOnTheNamedAccount()
    {
        var onOtherAccount = new TransferCandidate(100, Daily, Day, 10_000m);
        var onSavings = new TransferCandidate(200, Savings, Day.AddDays(-2), 10_000m);

        var row = Assert.Single(Build([onOtherAccount, onSavings], null, Line(-10_000m, $"an {SavingsIban}")));

        Assert.Equal(200, row.Transfer!.TransactionId);
        Assert.Null(row.Counterpart);
    }

    [Fact]
    public void CounterBookingTakenByIbanRow_IsNotGivenToAnotherRow()
    {
        var onSavings = new TransferCandidate(200, Savings, Day, 500m);

        var rows = Build([onSavings], null, Line(-500m, "Monatsrate", line: 2), Line(-500m, $"an {SavingsIban}", line: 3));

        Assert.Null(rows[0].Transfer);
        Assert.Equal(200, rows[1].Transfer!.TransactionId);
    }

    [Fact]
    public void WithoutOwnIban_TransferIsStillFoundByAmountAndDate()
    {
        var row = Assert.Single(Build([new TransferCandidate(100, Daily, Day, 50m)], null, Line(-50m, "Sparen")));

        Assert.Equal(100, row.Transfer!.TransactionId);
        Assert.Null(row.Counterpart);
    }

    [Fact]
    public void WithoutOwnIbanOrCandidate_NothingIsSuggested()
    {
        var row = Assert.Single(Build([], null, Line(-50m, "Einkauf")));

        Assert.Null(row.Transfer);
        Assert.Null(row.Counterpart);
    }
}
