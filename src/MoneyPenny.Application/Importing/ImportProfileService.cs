using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Application.Importing;

public sealed class ImportProfileService(IUnitOfWorkFactory uowFactory, IStatementParser parser)
{
    public async Task<IReadOnlyList<ImportProfile>> GetAllAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Imports.GetProfilesAsync(ct))
            .OrderByDescending(p => p.IsBuiltIn).ThenBy(p => p.Name, StringComparer.CurrentCultureIgnoreCase).ToList();
    }

    public async Task<int> SaveAsync(int? id, string name, CsvLayout layout, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(name))
        {
            throw new DomainException("Bitte einen Namen für das Profil angeben.");
        }
        Validate(layout);

        await using var uow = uowFactory.Create();
        var profile = id is { } existing
            ? await uow.Imports.FindProfileAsync(existing, ct) ?? throw new DomainException("Das Profil existiert nicht mehr.")
            : new ImportProfile();
        if (profile.IsBuiltIn)
        {
            throw new DomainException("Mitgelieferte Profile werden von MoneyPenny gepflegt und können nicht geändert werden. Speichere eine Kopie.");
        }

        profile.Name = name.Trim();
        layout.ApplyTo(profile);
        if (id is null)
        {
            uow.Imports.AddProfile(profile);
        }
        await uow.SaveChangesAsync(ct);
        return profile.Id;
    }

    public async Task DeleteAsync(int id, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        if (await uow.Imports.FindProfileAsync(id, ct) is not { } profile)
        {
            return;
        }
        if (profile.IsBuiltIn)
        {
            throw new DomainException("Mitgelieferte Profile können nicht gelöscht werden.");
        }
        uow.Imports.RemoveProfile(profile);
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>Kopfzeile und erste Zeilen einer Datei, um im Profil-Editor die Spalten zuzuordnen.</summary>
    public RawStatementPreview ReadRaw(byte[] content, CsvLayout layout) => parser.ReadRaw(content, layout);

    /// <summary>Probelauf: Wie viele Zeilen lassen sich mit diesem Layout lesen, und mit welchem Fehler?</summary>
    public ParsedStatement TryParse(byte[] content, CsvLayout layout) => parser.Parse(content, layout);

    private static void Validate(CsvLayout layout)
    {
        var columns = layout.Columns;
        if (columns.BookingDate is null)
        {
            throw new DomainException("Bitte die Spalte für das Buchungsdatum zuordnen.");
        }
        var hasAmount = layout.AmountMode == AmountMode.SingleSigned
            ? columns.Amount is not null
            : columns.Debit is not null || columns.Credit is not null;
        if (!hasAmount)
        {
            throw new DomainException("Bitte die Spalte(n) für den Betrag zuordnen.");
        }
        if (string.IsNullOrEmpty(layout.Delimiter))
        {
            throw new DomainException("Bitte ein Trennzeichen angeben.");
        }
    }
}
