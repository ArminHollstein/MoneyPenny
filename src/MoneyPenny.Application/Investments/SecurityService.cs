using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments;

/// <summary>Wertpapiere und ihre manuell erfassten Kurse.</summary>
public sealed class SecurityService(IUnitOfWorkFactory uowFactory)
{
    public async Task<IReadOnlyList<Security>> GetAllAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Investments.GetSecuritiesAsync(ct);
    }

    public async Task<Security?> GetAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Investments.FindSecurityAsync(id, ct);
    }

    public async Task<int> SaveAsync(SecurityDraft draft, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(draft.Name))
        {
            throw new DomainException("Bitte einen Namen angeben.");
        }
        var isPreciousMetal = draft.Type == SecurityType.PreciousMetal;
        if (isPreciousMetal)
        {
            ValidatePreciousMetal(draft);
        }
        // Physische Barren und Münzen haben keine Kennungen – ISIN, WKN und Symbol bleiben leer.
        ValidateTer(draft.TerPercent);
        var isin = isPreciousMetal ? "" : NormalizeIsin(draft.Isin);
        var wkn = isPreciousMetal ? null : NormalizeWkn(draft.Wkn);

        await using var uow = uowFactory.Create();
        if (isin.Length > 0 && await uow.Investments.FindSecurityByIsinAsync(isin, ct) is { } existing && existing.Id != draft.Id)
        {
            throw new DomainException($"Ein Wertpapier mit der ISIN {isin} gibt es bereits: „{existing.Name}“.");
        }

        var security = draft.Id is { } id
            ? await uow.Investments.FindSecurityAsync(id, ct) ?? throw new DomainException("Das Wertpapier existiert nicht mehr.")
            : new Security();
        security.Name = draft.Name.Trim();
        security.Isin = isin;
        security.Wkn = wkn;
        security.Type = draft.Type;
        security.AssetClass = draft.AssetClass;
        security.DistributionPolicy = draft.DistributionPolicy;
        security.Currency = draft.Currency.Trim().ToUpperInvariant();
        security.Symbol = isPreciousMetal || string.IsNullOrWhiteSpace(draft.Symbol) ? null : draft.Symbol.Trim();
        security.Metal = isPreciousMetal ? draft.Metal : null;
        security.FineWeightGrams = isPreciousMetal ? draft.FineWeightGrams : null;
        security.TerPercent = security.CanHaveTer ? draft.TerPercent : null;
        if (draft.Id is null)
        {
            uow.Investments.AddSecurity(security);
        }
        await uow.SaveChangesAsync(ct);
        return security.Id;
    }

    private static string NormalizeIsin(string input) => Isin.TryNormalize(input, out var isin)
        ? isin
        : throw new DomainException("Die ISIN ist ungültig (12 Zeichen, Prüfziffer stimmt nicht).");

    private static string? NormalizeWkn(string? input)
    {
        var wkn = string.IsNullOrWhiteSpace(input) ? null : input.Trim().ToUpperInvariant();
        return wkn is { Length: not 6 } ? throw new DomainException("Die WKN hat sechs Zeichen.") : wkn;
    }

    private static void ValidateTer(decimal? terPercent)
    {
        if (terPercent is < 0 or > 10)
        {
            throw new DomainException("Die laufenden Kosten (TER) liegen zwischen 0 und 10 Prozent pro Jahr.");
        }
    }

    private static void ValidatePreciousMetal(SecurityDraft draft)
    {
        if (draft.Metal is null)
        {
            throw new DomainException("Bitte das Metall auswählen (Gold oder Silber).");
        }
        if (draft.FineWeightGrams is not > 0)
        {
            throw new DomainException("Bitte ein Feingewicht größer 0 Gramm angeben.");
        }
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Investments.FindSecurityAsync(id, ct) is not { } security)
        {
            return;
        }
        if (await uow.Investments.SecurityInUseAsync(id, ct))
        {
            throw new DomainException($"„{security.Name}“ wird in Transaktionen oder Sparplänen verwendet.");
        }
        uow.Investments.RemoveSecurity(security);
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>Jeweils letzter Kurs bis <paramref name="asOf"/> je Wertpapier.</summary>
    public async Task<IReadOnlyDictionary<int, SecurityPrice>> GetLatestPricesAsync(DateOnly asOf, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Investments.GetLatestPricesAsync(asOf, ct);
    }

    public async Task<IReadOnlyList<SecurityPrice>> GetPricesAsync(int securityId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Investments.GetPricesAsync(securityId, ct);
    }

    /// <summary>Speichert einen Kurs; ein vorhandener Kurs derselben Quelle und desselben Tages wird überschrieben.</summary>
    public async Task SavePriceAsync(int securityId, DateOnly date, decimal price, PriceSource source = PriceSource.Manual,
        CancellationToken ct = default)
    {
        if (price <= 0)
        {
            throw new DomainException("Der Kurs muss größer als 0 sein.");
        }
        await using var uow = uowFactory.Create();
        var security = await uow.Investments.FindSecurityAsync(securityId, ct) ?? throw new DomainException("Das Wertpapier existiert nicht mehr.");
        var entry = await uow.Investments.FindPriceAsync(securityId, date, source, ct);
        if (entry is null)
        {
            entry = new SecurityPrice { SecurityId = securityId, Date = date, Source = source, Currency = security.Currency };
            uow.Investments.AddPrice(entry);
        }
        entry.Price = price;
        await uow.SaveChangesAsync(ct);
    }

    public async Task DeletePriceAsync(int priceId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Investments.FindPriceAsync(priceId, ct) is { } price)
        {
            uow.Investments.RemovePrice(price);
            await uow.SaveChangesAsync(ct);
        }
    }
}
