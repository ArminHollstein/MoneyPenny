namespace MoneyPenny.Domain.Investments;

public enum SecurityType
{
    Stock,
    Etf,
    Fund,
    Bond,

    /// <summary>Exchange Traded Commodity, z. B. Xetra-Gold – hat eine ISIN wie ein Wertpapier.</summary>
    Etc,

    /// <summary>Physischer Barren oder Münze – ohne ISIN, bewertet über Feingewicht und Spotkurs.</summary>
    PreciousMetal,
}

public enum Metal
{
    Gold,
    Silver,
}

public enum AssetClass
{
    Equities,
    Bonds,
    RealEstate,
    Commodities,
    MoneyMarket,
    Mixed,
}

public enum DistributionPolicy
{
    NotApplicable,
    Distributing,
    Accumulating,
}

public enum SecurityTransactionType
{
    Buy,
    Sell,
    Dividend,
    Fee,
    Tax,
    AdvanceLumpSum,
    Split,
    DeliveryIn,
    DeliveryOut,
}

public enum PriceSource
{
    Manual,
    Import,
    Provider,
}
