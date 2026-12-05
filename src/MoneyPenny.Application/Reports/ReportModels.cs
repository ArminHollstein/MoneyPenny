using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Budgeting;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Reports;

/// <param name="PreviousYear">Vorjahreszeitraum; leer, wenn die Buchungen nicht so weit zurückreichen (sonst wäre der Vergleich verzerrt).</param>
/// <summary>Buchungen ohne Kategorie im Zeitraum – sie zählen als variable Ausgaben und verzerren Fixkosten und Kategorien.</summary>
/// <summary>Vormerkungen im Zeitraum: Sie zählen in Auswertungen mit, sind von der Bank aber noch nicht gebucht.</summary>
public sealed record PendingSummary(IReadOnlyList<int> TransactionIds, decimal Amount)
{
    public int Count => TransactionIds.Count;
}

public sealed record UncategorizedSummary(int Count, decimal Expenses, decimal TotalExpenses)
{
    public decimal? ExpenseShare => TotalExpenses == 0 ? null : Expenses / TotalExpenses;
}

public sealed record CashflowReport(
    IReadOnlyList<MonthlyCashflow> Months,
    CashflowSummary Total,
    decimal FixedExpenses,
    CashflowSummary? PreviousYear,
    IReadOnlyList<CounterpartyTotal> TopPayees,
    IReadOnlyList<CounterpartyTotal> TopPayers)
{
    public decimal VariableExpenses => Total.Expenses - FixedExpenses;
    public decimal? FixedShare => Total.Expenses == 0 ? null : FixedExpenses / Total.Expenses;
    public decimal AverageExpenses => Months.Count == 0 ? 0 : Total.Expenses / Months.Count;
}

public sealed record CategoryCrumb(int Id, string Name);

/// <summary>Kategorien einer Ebene; <see cref="Path"/> führt von der obersten Ebene zur betrachteten Elternkategorie.</summary>
public sealed record CategoryBreakdownReport(IReadOnlyList<CategoryShare> Shares, IReadOnlyList<CategoryCrumb> Path)
{
    public decimal Total => Shares.Sum(s => s.Amount);
}

/// <summary>Stände eines Kontos oder Depots (<see cref="AccountType"/> leer) zu den Stichtagen; Kredite negativ.</summary>
/// <param name="Start">Stand am Vortag des Zeitraums – Ausgangspunkt für die Veränderung.</param>
public sealed record WealthSeries(string Name, AccountType? AccountType, string? Color, decimal Start, IReadOnlyList<decimal> Values)
{
    public bool IsDepot => AccountType is null;

    /// <summary>Stand am Ende des Zeitraums.</summary>
    public decimal End => Values.Count == 0 ? 0 : Values[^1];
}

public sealed record AssetClassValue(AssetClass AssetClass, decimal Value);

/// <param name="Dates">Stichtage: täglich (<paramref name="IsDaily"/>) oder je Monatsende, der letzte ist das Ende des Zeitraums.</param>
/// <param name="SecuritiesByAssetClass">Wertpapiere am Ende des Zeitraums nach Anlageklasse.</param>
public sealed record WealthReport(
    IReadOnlyList<DateOnly> Dates,
    bool IsDaily,
    IReadOnlyList<WealthSeries> Series,
    IReadOnlyList<AssetClassValue> SecuritiesByAssetClass)
{
    public IReadOnlyList<decimal> NetWorth { get; } =
        Enumerable.Range(0, Dates.Count).Select(i => Series.Sum(s => s.Values[i])).ToList();

    public decimal StartNetWorth => Series.Sum(s => s.Start);

    public decimal EndNetWorth => NetWorth.Count == 0 ? 0 : NetWorth[^1];

    /// <summary>Veränderung vom Vortag des Zeitraums bis zu seinem Ende.</summary>
    public decimal Change => EndNetWorth - StartNetWorth;
}

/// <param name="HasTransactions">Es gibt überhaupt Depot-Transaktionen – sonst erklärt die Seite, wie man welche erfasst.</param>
/// <param name="History">Depotwert und Einstand zu den Stichtagen (siehe <see cref="WealthReport.Dates"/>).</param>
/// <param name="Change">Veränderung im Zeitraum; <c>null</c>, wenn er in der Zukunft liegt.</param>
/// <param name="Dividends">Dividenden der Kalenderjahre, die der Zeitraum berührt.</param>
/// <param name="DividendForecast">Erwartete Dividenden der nächsten zwölf Monate ab heute – unabhängig vom Zeitraum.</param>
public sealed record DepotReport(
    bool HasTransactions,
    IReadOnlyList<DepotValuePoint> History,
    bool IsDaily,
    DepotChange? Change,
    IReadOnlyList<DividendYear> Dividends,
    decimal DividendsInPeriod,
    decimal DividendForecast)
{
    public static DepotReport Empty { get; } = new(false, [], false, null, [], 0, 0);

    /// <summary>Zeitgewichtete Rendite im Zeitraum; <c>null</c> bei lückenhafter Kurshistorie oder ohne Bestand.</summary>
    public TimeWeightedReturnResult? TimeWeighted { get; init; }
}

/// <param name="IsSaving">Erkannt aus Umbuchungen oder Wertpapierkäufen (Dauerauftrag aufs Tagesgeld, Sparplan).</param>
public sealed record RecurringPaymentView(RecurringPayment Payment, string AccountName, string? CategoryPath, string? Color,
    bool IsSaving = false);

public sealed record BudgetDraft(int? Id, int CategoryId, decimal MonthlyAmount, DateOnly ValidFrom, DateOnly? ValidTo);

public sealed record BudgetView(BudgetStatus Status, string CategoryPath, string? Color);

/// <summary>Durchschnittlicher Monatsüberschuss und die Anzahl Monate, aus denen er gerechnet ist.</summary>
public sealed record AverageSavings(decimal Monthly, int Months);

public sealed record PreciousMetalSaleView(PreciousMetalSale Sale, string SecurityName, string DepotName);

/// <summary>Steuer-Jahresübersicht: steuerrelevante Kategorien, Kapitalerträge, Freistellungsaufträge und Edelmetall-Verkäufe.</summary>
/// <param name="InterestCategoryId">Systemkategorie „Zinsen“ – für „Buchungen anzeigen“.</param>
public sealed record TaxYearReport(
    int Year,
    IReadOnlyList<TaxCategoryTotal> Categories,
    CapitalIncomeSummary CapitalIncome,
    int? InterestCategoryId,
    IReadOnlyList<TaxExemptionView> Exemptions,
    IReadOnlyList<PreciousMetalSaleView> PreciousMetalSales)
{
    /// <summary>Summe der steuerpflichtigen Gewinne und Verluste aus Edelmetall-Verkäufen innerhalb der Haltefrist.</summary>
    public decimal PreciousMetalTaxableGain => PreciousMetalSales.Sum(s => s.Sale.TaxableGain);
}
