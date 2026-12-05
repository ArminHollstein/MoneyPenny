using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Import.Prices;

/// <summary>Tageskurse eines Instruments anhand seiner Kennung (ISIN bzw. bei L&amp;S auch die Kennung eines Spotkurses).</summary>
public interface IDailyPriceSource
{
    /// <summary>Ein Kurs je Tag, aufsteigend; leer, wenn die Quelle die Kennung nicht kennt oder nicht erreichbar ist.</summary>
    Task<IReadOnlyList<PricePoint>> GetDailyAsync(string isin, CancellationToken ct = default);
}
