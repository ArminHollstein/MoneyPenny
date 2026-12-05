using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

/// <summary>Kennzahlen der Positionen einer Art (Aktien, ETFs, …) – für die Gruppenzeile der Positionsliste.</summary>
public sealed record PositionGroup(int Count, decimal MarketValue, decimal CostBasis, decimal UnrealizedGain)
{
    public decimal? UnrealizedGainPercent => CostBasis == 0 ? null : UnrealizedGain / CostBasis;

    /// <summary>Anteil am Depotwert; <c>null</c>, solange der Depotwert nicht positiv ist.</summary>
    public decimal? ShareOf(decimal depotValue) => depotValue > 0 ? MarketValue / depotValue : null;

    /// <summary>Summiert die Positionen; Positionen ohne Kurs zählen mit dem Einstand und bleiben beim Gewinn außen vor.</summary>
    public static PositionGroup Of(IEnumerable<PositionView> positions)
    {
        var list = positions.ToList();
        return new PositionGroup(
            list.Count,
            list.Sum(p => p.MarketValue),
            list.Sum(p => p.State.CostBasis),
            list.Sum(p => p.UnrealizedGain ?? 0m));
    }
}
