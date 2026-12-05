using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Domain.Reporting;

/// <summary>Summe einer steuerrelevanten Kategorie im Steuerjahr; Ausgaben positiv, Erstattungen mindern sie.</summary>
public sealed record TaxCategoryTotal(int CategoryId, string Path, string Color, CategoryDirection Direction, decimal Amount,
    IReadOnlyList<int> TransactionIds);

/// <summary>Kapitalerträge eines Jahres als Orientierung für die Anlage KAP – maßgeblich bleibt die Steuerbescheinigung der Bank.</summary>
/// <param name="Dividends">Ausschüttungen brutto.</param>
/// <param name="Interest">Zinsen laut Kontobuchungen (Kategorie „Zinsen“ und ihre Unterkategorien).</param>
/// <param name="RealizedGains">Veräußerungsgewinne aus Wertpapieren nach Durchschnittseinstand (die Bank rechnet FIFO), ohne Edelmetall.</param>
/// <param name="AdvanceLumpSum">Vorabpauschale (Bemessungsgrundlage).</param>
/// <param name="TaxesPaid">Einbehaltene Steuern abzüglich Erstattungen.</param>
public sealed record CapitalIncomeSummary(decimal Dividends, decimal Interest, decimal RealizedGains, decimal AdvanceLumpSum, decimal TaxesPaid)
{
    public decimal Total => Dividends + Interest + RealizedGains + AdvanceLumpSum;
}

/// <summary>Zahlen für die Steuer-Jahresübersicht. Eine Orientierung, keine Steuerberatung.</summary>
public static class TaxYearStatistics
{
    /// <summary>Buchungen in steuerrelevanten Kategorien (auch geerbt), je gebuchter Kategorie; Einnahmen zuerst, dann nach Betrag.</summary>
    public static IReadOnlyList<TaxCategoryTotal> CategoryTotals(IEnumerable<ReportEntry> entries, CategoryClassifier classifier)
    {
        var hierarchy = classifier.Hierarchy;
        return entries
            .Where(e => classifier.IsTaxRelevant(e.CategoryId))
            .GroupBy(e => e.CategoryId!.Value)
            .Select(g => new TaxCategoryTotal(g.Key, hierarchy.PathOf(g.Key), hierarchy.ColorOf(g.Key), hierarchy.Find(g.Key)!.Direction,
                g.Sum(classifier.ValueOf), g.Select(e => e.TransactionId).Distinct().ToList()))
            .Where(t => t.Amount != 0)
            .OrderBy(t => t.Direction == CategoryDirection.Income ? 0 : 1)
            .ThenByDescending(t => t.Amount)
            .ToList();
    }

    /// <param name="entries">Kontobuchungen des Jahres (für die Zinsen).</param>
    /// <param name="interestCategoryId">Systemkategorie „Zinsen“; ohne sie bleiben die Zinsen 0.</param>
    /// <param name="transactions">Alle Depot-Vorgänge (auch frühere Jahre – für den Einstand verkaufter Stücke).</param>
    /// <param name="isPreciousMetal">Physisches Edelmetall: Verkäufe sind private Veräußerungsgeschäfte, keine Kapitalerträge.</param>
    public static CapitalIncomeSummary CapitalIncome(int year, IEnumerable<ReportEntry> entries, CategoryClassifier classifier,
        int? interestCategoryId, IReadOnlyCollection<SecurityTransaction> transactions, Func<int, bool> isPreciousMetal)
    {
        var interestIds = interestCategoryId is { } id ? classifier.Hierarchy.SelfAndDescendantIds(id) : new HashSet<int>();
        var interest = entries.Where(e => e.Date.Year == year && e.CategoryId is { } c && interestIds.Contains(c)).Sum(classifier.ValueOf);
        var inYear = transactions.Where(t => t.Date.Year == year).ToList();

        return new CapitalIncomeSummary(
            inYear.Where(t => t.Type == SecurityTransactionType.Dividend).Sum(t => t.Amount),
            interest,
            RealizedGains(year, transactions.Where(t => t.SecurityId is { } s && !isPreciousMetal(s))),
            inYear.Where(t => t.Type == SecurityTransactionType.AdvanceLumpSum).Sum(t => t.Amount),
            inYear.Sum(TaxesOf));
    }

    /// <summary>Verkäufe physischer Edelmetalle im Jahr mit steuerpflichtigem Anteil (FIFO je Depot und Wertpapier).</summary>
    public static IReadOnlyList<PreciousMetalSale> PreciousMetalSales(int year, IEnumerable<SecurityTransaction> transactions,
        Func<int, bool> isPreciousMetal) =>
        transactions.Where(t => t.SecurityId is { } s && isPreciousMetal(s))
            .GroupBy(t => (t.DepotId, t.SecurityId))
            .SelectMany(PreciousMetalTaxFreedom.Sales)
            .Where(s => s.Sale.Date.Year == year)
            .OrderBy(s => s.Sale.Date)
            .ToList();

    /// <summary>Je Depot gerechnet, weil jedes Depot seinen eigenen Durchschnittseinstand hat.</summary>
    private static decimal RealizedGains(int year, IEnumerable<SecurityTransaction> transactions)
    {
        var endOfYear = new DateOnly(year, 12, 31);
        var endOfPreviousYear = endOfYear.AddYears(-1);
        return transactions.GroupBy(t => t.DepotId).Sum(depot =>
            PortfolioCalculator.Calculate(depot, endOfYear).Values.Sum(p => p.RealizedGain)
            - PortfolioCalculator.Calculate(depot, endOfPreviousYear).Values.Sum(p => p.RealizedGain));
    }

    private static decimal TaxesOf(SecurityTransaction t) => t.Type switch
    {
        SecurityTransactionType.Dividend or SecurityTransactionType.Sell or SecurityTransactionType.AdvanceLumpSum => t.Taxes,
        SecurityTransactionType.Tax => t.Amount,
        _ => 0,
    };
}
