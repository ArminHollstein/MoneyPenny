using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.Application.Banking;

public sealed record BankDraft(int? Id, string Name, string? Bic, string? Color);

public sealed class BankService(IUnitOfWorkFactory uowFactory)
{
    public async Task<IReadOnlyList<Bank>> GetAllAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Banks.GetAllAsync(ct);
    }

    public async Task<int> SaveAsync(BankDraft draft, CancellationToken ct = default)
    {
        var name = draft.Name.Trim();
        if (name.Length == 0)
        {
            throw new DomainException("Bitte einen Namen für die Bank angeben.");
        }

        await using var uow = uowFactory.Create();
        var bank = draft.Id is { } id
            ? await uow.Banks.FindAsync(id, ct) ?? throw new DomainException("Die Bank existiert nicht mehr.")
            : new Bank();

        bank.Name = name;
        bank.Bic = string.IsNullOrWhiteSpace(draft.Bic) ? null : draft.Bic.Trim().ToUpperInvariant();
        bank.Color = draft.Color;
        if (draft.Id is null)
        {
            uow.Banks.Add(bank);
        }

        await uow.SaveChangesAsync(ct);
        return bank.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var bank = await uow.Banks.FindAsync(id, ct);
        if (bank is null)
        {
            return;
        }
        if (await uow.Banks.IsInUseAsync(id, ct))
        {
            throw new DomainException($"„{bank.Name}“ wird noch von Konten oder Depots verwendet.");
        }

        uow.Banks.Remove(bank);
        await uow.SaveChangesAsync(ct);
    }
}
