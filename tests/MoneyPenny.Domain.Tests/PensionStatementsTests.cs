using MoneyPenny.Domain.Banking;

namespace MoneyPenny.Domain.Tests;

public class PensionStatementsTests
{
    private static readonly Account Riester = new()
    {
        Type = AccountType.Riester, OpeningBalance = 8000m, OpeningDate = new DateOnly(2026, 1, 1),
    };

    /// <summary>Zwölf Beiträge à 100 € am Monatsersten 2026.</summary>
    private static readonly IReadOnlyList<BalanceEntry> Contributions =
        Enumerable.Range(1, 12).Select(m => new BalanceEntry(m, new DateOnly(2026, m, 1), 100m)).ToList();

    [Fact]
    public void Statement_BooksDifferenceToOpeningPlusContributions()
    {
        // Beispiel aus dem Plan: 8.000 + 12 × 100 = 9.200, mitgeteilt 9.650 → Wertentwicklung +450.
        var valuations = PensionStatements.Valuations(Riester, Contributions, [new(new DateOnly(2026, 12, 31), 9650m)]);

        Assert.Equal([new PensionValuation(new DateOnly(2026, 12, 31), 450m)], valuations);
    }

    [Fact]
    public void LaterStatement_BuildsOnEarlierOne_AndOrderOfInputDoesNotMatter()
    {
        var valuations = PensionStatements.Valuations(Riester, Contributions,
            [new(new DateOnly(2026, 12, 31), 9650m), new(new DateOnly(2026, 6, 30), 8700m)]);

        // 30.06.: 8.000 + 6 × 100 = 8.600 → +100. 31.12.: 8.700 + 6 × 100 = 9.300 → +350.
        Assert.Equal([new PensionValuation(new DateOnly(2026, 6, 30), 100m), new PensionValuation(new DateOnly(2026, 12, 31), 350m)],
            valuations);
    }

    [Fact]
    public void StatementMatchingKnownValue_BooksNothing_AndLossIsNegative()
    {
        Assert.Empty(PensionStatements.Valuations(Riester, Contributions, [new(new DateOnly(2026, 12, 31), 9200m)]));
        Assert.Equal(-200m, Assert.Single(PensionStatements.Valuations(Riester, Contributions, [new(new DateOnly(2026, 12, 31), 9000m)])).Amount);
    }

    [Fact]
    public void PendingContribution_IsNotYetKnownToTheProvider()
    {
        var withPending = Contributions.Append(new BalanceEntry(99, new DateOnly(2026, 12, 30), 100m, IsPending: true));

        Assert.Equal(450m, Assert.Single(PensionStatements.Valuations(Riester, withPending, [new(new DateOnly(2026, 12, 31), 9650m)])).Amount);
    }
}
