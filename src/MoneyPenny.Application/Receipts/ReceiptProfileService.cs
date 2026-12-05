using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Receipts;

namespace MoneyPenny.Application.Receipts;

/// <summary>Händlerformat, wie der Nutzer es eingibt; leere Listen bedeuten „nur Standardwörter“.</summary>
public sealed record ReceiptProfileInput(
    string Name,
    IReadOnlyList<string> Keywords,
    IReadOnlyList<string> TotalLabels,
    IReadOnlyList<string> DiscountLabels,
    IReadOnlyList<string> DepositLabels,
    IReadOnlyList<string> NoiseLabels)
{
    /// <summary>Vorbelegung zum Anpassen eines vorhandenen (auch mitgelieferten) Formats.</summary>
    public static ReceiptProfileInput From(ReceiptProfile profile) => new(profile.Name, profile.Keywords, profile.TotalLabels,
        profile.DiscountLabels, profile.DepositLabels, profile.NoiseLabels);
}

/// <summary>
/// Pflege der Händlerformate für Kassenbons: eigene anlegen, ändern, löschen. Die mitgelieferten stehen nur im Code und
/// werden zum Anpassen kopiert; ein eigenes mit demselben Erkennungswort hat beim Einlesen Vorrang.
/// </summary>
public sealed class ReceiptProfileService(IUnitOfWorkFactory uowFactory)
{
    /// <summary>Eigene Formate (nach Namen), danach die mitgelieferten.</summary>
    public async Task<IReadOnlyList<ReceiptProfile>> GetAllAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return [.. await uow.Receipts.GetProfilesAsync(ct), .. BuiltInReceiptProfiles.All];
    }

    /// <summary>Legt ein Format an (<paramref name="id"/> = <c>null</c>) oder ändert es; liefert die Id.</summary>
    public async Task<int> SaveAsync(int? id, ReceiptProfileInput input, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var existing = await uow.Receipts.GetProfilesAsync(ct);
        if (existing.Any(p => p.Id != id && string.Equals(p.Name, input.Name.Trim(), StringComparison.CurrentCultureIgnoreCase)))
        {
            throw new DomainException($"Ein eigenes Format „{input.Name.Trim()}“ gibt es schon.");
        }

        ReceiptProfile profile;
        if (id is { } profileId)
        {
            profile = existing.FirstOrDefault(p => p.Id == profileId) ?? throw new DomainException("Das Format existiert nicht mehr.");
            profile.Update(input.Name, input.Keywords, input.TotalLabels, input.DiscountLabels, input.DepositLabels, input.NoiseLabels);
        }
        else
        {
            profile = ReceiptProfile.Create(input.Name, input.Keywords, input.TotalLabels, input.DiscountLabels, input.DepositLabels,
                input.NoiseLabels);
            uow.Receipts.AddProfile(profile);
        }
        await uow.SaveChangesAsync(ct);
        return profile.Id;
    }

    /// <summary>Gespeicherte Bons bleiben, wie sie sind; nur neue werden wieder mit den übrigen Formaten gelesen.</summary>
    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Receipts.FindProfileAsync(id, ct) is { } profile)
        {
            uow.Receipts.RemoveProfile(profile);
            await uow.SaveChangesAsync(ct);
        }
    }
}
