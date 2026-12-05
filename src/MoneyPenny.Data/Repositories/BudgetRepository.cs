using Microsoft.EntityFrameworkCore;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Data.Persistence;
using MoneyPenny.Domain.Budgeting;

namespace MoneyPenny.Data.Repositories;

internal sealed class BudgetRepository(MoneyPennyDbContext db) : IBudgetRepository
{
    public Task<List<Budget>> GetAllAsync(CancellationToken ct = default) =>
        db.Budgets.Include(b => b.Category).ToListAsync(ct);

    public Task<Budget?> FindAsync(int id, CancellationToken ct = default) =>
        db.Budgets.FirstOrDefaultAsync(b => b.Id == id, ct);

    public void Add(Budget budget) => db.Budgets.Add(budget);

    public void Remove(Budget budget) => db.Budgets.Remove(budget);
}
