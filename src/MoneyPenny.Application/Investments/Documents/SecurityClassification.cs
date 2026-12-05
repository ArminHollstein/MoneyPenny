using System.Text.RegularExpressions;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments.Documents;

/// <summary>
/// Einordnung eines neuen Wertpapiers anhand seiner Bezeichnung auf dem Beleg, z. B. "iShsV-MSCI ACWI UCITS ETF
/// Registered Shares USD (Acc)". Nur ein Vorschlag – im Wertpapier jederzeit änderbar.
/// </summary>
public sealed record SecurityClassification(SecurityType Type, AssetClass AssetClass, DistributionPolicy DistributionPolicy)
{
    public static SecurityClassification Guess(string name)
    {
        var type = Regex.IsMatch(name, @"\bETC\b", RegexOptions.IgnoreCase) ? SecurityType.Etc
            : Contains(name, "ETF", "UCITS", "Xtrackers", "iShs", "Amundi", "Vanguard") ? SecurityType.Etf
            : Contains(name, "Fonds", "Fund", "Invest") ? SecurityType.Fund
            : Contains(name, "Anleihe", "Bond", "Schuldv", "Pfandbrief") ? SecurityType.Bond
            : SecurityType.Stock;

        var assetClass = Contains(name, "Bond", "Govt", "Anleihe", "Rent", "Treasury", "Aggregate") ? AssetClass.Bonds
            : Contains(name, "Real Estate", "Immobil", "REIT", "Property") ? AssetClass.RealEstate
            : Contains(name, "Gold", "Silver", "Commodit", "Rohstoff") ? AssetClass.Commodities
            : Contains(name, "Money Market", "Geldmarkt", "Overnight", "€STR") ? AssetClass.MoneyMarket
            : AssetClass.Equities;

        var policy = type is SecurityType.Stock or SecurityType.Bond or SecurityType.Etc ? DistributionPolicy.NotApplicable
            : Contains(name, "(Acc)", " Acc", " 1C", "thesaur", " C ") ? DistributionPolicy.Accumulating
            : Contains(name, "(Dist)", " Dis", "DLDIS", "ausschütt") ? DistributionPolicy.Distributing
            : DistributionPolicy.NotApplicable;

        return new SecurityClassification(type, assetClass, policy);
    }

    private static bool Contains(string name, params string[] parts) =>
        parts.Any(p => name.Contains(p, StringComparison.OrdinalIgnoreCase));
}
