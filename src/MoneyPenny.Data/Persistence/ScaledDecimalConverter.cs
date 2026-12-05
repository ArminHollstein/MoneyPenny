using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace MoneyPenny.Data.Persistence;

/// <summary>
/// Speichert <see cref="decimal"/> als skalierte Ganzzahl. SQLite kennt keinen Decimal-Typ;
/// als INTEGER bleiben Summen und Sortierung in SQL exakt.
/// </summary>
public class ScaledDecimalConverter(int scale) : ValueConverter<decimal, long>(
    v => (long)Math.Round(v * Factor(scale), MidpointRounding.AwayFromZero),
    v => v / Factor(scale))
{
    public const int Money = 2;
    public const int Rate = 4;
    public const int Quantity = 8;

    private static decimal Factor(int scale) => (decimal)Math.Pow(10, scale);
}

public sealed class CentsConverter() : ScaledDecimalConverter(Money);
