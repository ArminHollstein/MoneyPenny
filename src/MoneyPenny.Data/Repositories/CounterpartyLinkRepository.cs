using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Counterparties;

namespace MoneyPenny.Data.Repositories;

internal sealed class CounterpartyLinkRepository(MoneyPennyDbContext db) : ICounterpartyLinkRepository
{
    public Task<CounterpartyLink?> FindAsync(string key, CancellationToken ct = default) =>
        db.CounterpartyLinks.FirstOrDefaultAsync(l => l.Key == key, ct);

    public void Add(CounterpartyLink link) => db.CounterpartyLinks.Add(link);

    public void Remove(CounterpartyLink link) => db.CounterpartyLinks.Remove(link);
}
