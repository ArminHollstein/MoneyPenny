using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Counterparties;

namespace MoneyPenny.Application.Counterparties;

public sealed class CounterpartyLinkService(IUnitOfWorkFactory uowFactory)
{
    public async Task<string?> GetUrlAsync(string counterparty, CancellationToken ct = default)
    {
        var key = CounterpartyWeb.KeyOf(counterparty);
        if (key.Length == 0)
        {
            return null;
        }

        await using var uow = uowFactory.Create();
        return (await uow.CounterpartyLinks.FindAsync(key, ct))?.Url;
    }

    /// <summary>Speichert die Website des Empfängers; eine leere Eingabe entfernt sie.</summary>
    public async Task SaveAsync(string counterparty, string? url, CancellationToken ct = default)
    {
        var key = CounterpartyWeb.KeyOf(counterparty);
        if (key.Length == 0)
        {
            throw new DomainException("Die Buchung hat keinen Empfänger.");
        }

        await using var uow = uowFactory.Create();
        var existing = await uow.CounterpartyLinks.FindAsync(key, ct);
        if (string.IsNullOrWhiteSpace(url))
        {
            if (existing is not null)
            {
                uow.CounterpartyLinks.Remove(existing);
                await uow.SaveChangesAsync(ct);
            }
            return;
        }
        if (!CounterpartyWeb.TryNormalizeUrl(url, out var normalized))
        {
            throw new DomainException("Bitte eine gültige Webadresse angeben, z. B. https://www.beispiel.de.");
        }

        if (existing is null)
        {
            uow.CounterpartyLinks.Add(new CounterpartyLink { Key = key, Url = normalized });
        }
        else
        {
            existing.Url = normalized;
        }
        await uow.SaveChangesAsync(ct);
    }
}
