using MoneyPenny.Domain.Common;

namespace MoneyPenny.Domain.Investments;

public class Security : Entity
{
    public string Name { get; set; } = "";
    public string Isin { get; set; } = "";
    public string? Wkn { get; set; }
    public SecurityType Type { get; set; }
    public AssetClass AssetClass { get; set; }
    public DistributionPolicy DistributionPolicy { get; set; }
    public string Currency { get; set; } = "EUR";

    /// <summary>Kürzel für eine automatische Kursquelle (z. B. Börsenticker).</summary>
    public string? Symbol { get; set; }

    /// <summary>Nur bei <see cref="SecurityType.PreciousMetal"/>: Metall des Barrens bzw. der Münze.</summary>
    public Metal? Metal { get; set; }

    /// <summary>Nur bei <see cref="SecurityType.PreciousMetal"/>: Feingewicht je Stück in Gramm.</summary>
    public decimal? FineWeightGrams { get; set; }

    /// <summary>Laufende Kosten (Gesamtkostenquote) in Prozent pro Jahr, z. B. 0,2 für 0,2 %; bei Fonds, ETFs und ETCs, sonst leer.</summary>
    public decimal? TerPercent { get; set; }

    public bool IsPreciousMetal => Type == SecurityType.PreciousMetal;

    /// <summary>Nur Fonds, ETFs und ETCs haben eine Gesamtkostenquote.</summary>
    public bool CanHaveTer => Type is SecurityType.Etf or SecurityType.Fund or SecurityType.Etc;
}

/// <summary>Umrechnungen für physische Edelmetalle: Spotkurse gelten je Feinunze, Bestände in Stück × Feingewicht.</summary>
public static class PreciousMetals
{
    /// <summary>Eine Feinunze (troy ounce) in Gramm.</summary>
    public const decimal TroyOunceGrams = 31.1034768m;

    /// <summary>Preis je Barren/Münze aus dem Kurs je Feinunze, auf vier Nachkommastellen gerundet.</summary>
    public static decimal PricePerPiece(decimal pricePerOunce, decimal fineWeightGrams) =>
        Math.Round(pricePerOunce * fineWeightGrams / TroyOunceGrams, 4, MidpointRounding.AwayFromZero);

    public static decimal GramsToOunces(decimal grams) => grams / TroyOunceGrams;
}

public class SecurityPrice : Entity
{
    public int SecurityId { get; set; }
    public DateOnly Date { get; set; }
    public decimal Price { get; set; }
    public string Currency { get; set; } = "EUR";
    public PriceSource Source { get; set; }
}

/// <summary>ISIN nach ISO 6166: zwei Buchstaben Länderkennung, neun alphanumerische Zeichen, eine Prüfziffer (Luhn).</summary>
public static class Isin
{
    public static bool TryNormalize(string? input, out string isin)
    {
        isin = new string((input ?? "").Where(c => !char.IsWhiteSpace(c)).ToArray()).ToUpperInvariant();
        return isin.Length == 12
               && char.IsAsciiLetterUpper(isin[0]) && char.IsAsciiLetterUpper(isin[1])
               && isin.All(char.IsAsciiLetterOrDigit)
               && char.IsAsciiDigit(isin[11])
               && HasValidCheckDigit(isin);
    }

    private static bool HasValidCheckDigit(string isin)
    {
        // Buchstaben werden zu Zahlen (A=10 … Z=35), danach Luhn über die ganze Ziffernfolge.
        var digits = string.Concat(isin.Select(c => char.IsAsciiDigit(c) ? c.ToString() : (c - 'A' + 10).ToString()));
        var sum = 0;
        for (var i = 0; i < digits.Length; i++)
        {
            var d = digits[digits.Length - 1 - i] - '0';
            if (i % 2 == 1)
            {
                d *= 2;
                if (d > 9) d -= 9;
            }
            sum += d;
        }
        return sum % 10 == 0;
    }
}
