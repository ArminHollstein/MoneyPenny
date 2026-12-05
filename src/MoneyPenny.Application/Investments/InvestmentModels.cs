using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

public sealed record DepotDraft(int? Id, string Name, int? BankId, string? DepotNumber, int SettlementAccountId);

public sealed record SecurityDraft(
    int? Id,
    string Name,
    string Isin,
    string? Wkn,
    SecurityType Type,
    AssetClass AssetClass,
    DistributionPolicy DistributionPolicy,
    string Currency,
    string? Symbol,
    Metal? Metal = null,
    decimal? FineWeightGrams = null,
    decimal? TerPercent = null);

public sealed record SecurityTransactionDraft(
    int? Id,
    int DepotId,
    int? SecurityId,
    SecurityTransactionType Type,
    DateOnly Date,
    decimal Quantity,
    decimal Price,
    decimal Amount,
    decimal Fees,
    decimal Taxes,
    decimal? SplitRatio,
    decimal? ExemptionUsed,
    string? Notes,
    int? SavingsPlanId = null,
    int? LinkCashTransactionId = null);

public sealed record SavingsPlanDraft(
    int? Id,
    int DepotId,
    int SecurityId,
    decimal Amount,
    RecurrenceInterval Interval,
    int DayOfMonth,
    DateOnly StartDate,
    DateOnly? EndDate,
    bool IsActive);

/// <summary>Bewertete Position: Bestand, letzter Kurs und daraus abgeleitete Kennzahlen.</summary>
public sealed record PositionView(Security Security, PositionState State, decimal? Price, DateOnly? PriceDate)
{
    public bool HasPrice => Price is not null;
    public decimal MarketValue => Price is { } p ? State.MarketValue(p) : State.CostBasis;
    public decimal? UnrealizedGain => Price is { } p ? State.UnrealizedGain(p) : null;
    public decimal? UnrealizedGainPercent => Price is { } p ? State.UnrealizedGainPercent(p) : null;

    /// <summary>Der Kurs davor (meist der vorige Handelstag) – für die Veränderung nach dem Aktualisieren.</summary>
    public PricePoint? PreviousPrice { get; init; }

    /// <summary>Nur bei physischen Edelmetallen: wie viel des Bestands schon länger als ein Jahr gehalten wird.</summary>
    public TaxFreeStatus? TaxFree { get; init; }

    public string Subtitle => PreciousMetalText.Subtitle(Security, State.Quantity, TaxFree);
    public string? SubtitleToolTip => PreciousMetalText.TaxToolTip(Security, TaxFree);

    public decimal? ChangeSincePrevious => Price is { } p && PreviousPrice is { Price: not 0 } previous ? (p - previous.Price) / previous.Price : null;

    /// <summary>Wert zum vorigen Kurs; ohne vorigen Kurs der aktuelle Wert, damit die Summe nur echte Veränderungen enthält.</summary>
    public decimal PreviousMarketValue => PreviousPrice is { } previous ? State.MarketValue(previous.Price) : MarketValue;
}

/// <summary>Kauf, Verkauf oder Ein-/Auslieferung als Punkt im Kursverlauf.</summary>
public sealed record PriceChartTrade(DateOnly Date, decimal Price, decimal Quantity, SecurityTransactionType Type)
{
    public bool IsBuy => Type is SecurityTransactionType.Buy or SecurityTransactionType.DeliveryIn;
}

/// <summary>Kursverlauf einer Position: Tageskurse (aufsteigend) und die eigenen Transaktionen.</summary>
public sealed record PriceChartData(IReadOnlyList<PricePoint> Prices, IReadOnlyList<PriceChartTrade> Trades);

/// <summary>Kennzahlen eines Depots zum Stichtag.</summary>
public sealed record DepotSummary(
    Depot Depot,
    IReadOnlyList<PositionView> Positions,
    decimal MarketValue,
    decimal CostBasis,
    decimal UnrealizedGain,
    decimal RealizedGain,
    decimal Dividends,
    decimal DividendsThisYear,
    decimal Fees,
    decimal Taxes,
    decimal? Irr,
    decimal? SimpleReturn)
{
    /// <summary>Datum der jüngsten aus einem Beleg importierten Transaktion; <c>null</c>, wenn noch keine importiert wurde.</summary>
    public DateOnly? DocumentsUntil { get; init; }

    /// <summary>Zeitgewichtete Rendite seit der ersten Transaktion; <c>null</c> bei lückenhafter Kurshistorie.</summary>
    public TimeWeightedReturnResult? TimeWeighted { get; init; }

    /// <summary>Laufende Kosten pro Jahr in Euro: Wert × TER je Position, nur für Positionen mit erfasster TER.</summary>
    public decimal AnnualTerCosts => Positions.Where(p => p.Security.TerPercent is not null)
        .Sum(p => p.MarketValue * p.Security.TerPercent!.Value / 100);

    /// <summary>Fonds, ETFs und ETCs im Bestand, bei denen noch keine TER erfasst ist – die Kosten sind dann unvollständig.</summary>
    public int PositionsWithoutTer => Positions.Count(p => p.Security.CanHaveTer && p.Security.TerPercent is null);

    public bool HasTerCosts => Positions.Any(p => p.Security.TerPercent is not null);

    /// <summary>Positionen ohne Kurs werden mit dem Einstand bewertet.</summary>
    public int PositionsWithoutPrice => Positions.Count(p => !p.HasPrice);

    public decimal? UnrealizedGainPercent => CostBasis == 0 ? null : UnrealizedGain / CostBasis;

    public decimal PreviousMarketValue => Positions.Sum(p => p.PreviousMarketValue);
}

/// <param name="Skipped">Als „nicht ausgeführt“ markierte Termine der letzten 12 Monate.</param>
public sealed record SavingsPlanView(SavingsPlan Plan, IReadOnlyList<OpenExecution> OpenExecutions, IReadOnlyList<DateOnly> Skipped)
{
    public IReadOnlyList<DateOnly> OpenDueDates => OpenExecutions.Select(e => e.DueDate).ToList();
}

public sealed record TaxExemptionView(int BankId, string BankName, int Year, decimal Amount, decimal Used)
{
    public decimal Remaining => Amount - Used;
}

/// <summary>Depot-Transaktion hinter einer Kontobuchung – zum Nachfragen, bevor beides gelöscht wird.</summary>
public sealed record LinkedDepotTransaction(int Id, SecurityTransactionType Type, DateOnly Date, string? SecurityName, string DepotName);
