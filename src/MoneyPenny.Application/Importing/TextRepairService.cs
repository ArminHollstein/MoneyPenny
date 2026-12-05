using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;

namespace MoneyPenny.Application.Importing;

[Flags]
public enum TextFields
{
    None = 0,
    Counterparty = 1,
    Purpose = 2,
    Notes = 4,
    All = Counterparty | Purpose | Notes,
}

/// <summary>Suchen und Ersetzen in Buchungen; <see cref="TransactionIds"/> = null bedeutet alle Buchungen.</summary>
public sealed record TextReplaceRequest(string Search, string Replace, TextFields Fields, bool MatchCase, IReadOnlyCollection<int>? TransactionIds);

/// <summary>
/// Korrigiert Texte von Buchungen: allgemeines Suchen und Ersetzen sowie die Reparatur beschädigter Umlaute (�).
/// Korrekturen beschädigter Wörter werden gemerkt und bei künftigen Importen automatisch angewandt.
/// </summary>
public sealed class TextRepairService(IUnitOfWorkFactory uowFactory)
{
    /// <summary>Beschädigte Wörter in allen vorhandenen Buchungen, mit Vorschlägen aus dem eigenen Wortschatz.</summary>
    public async Task<IReadOnlyList<DamagedWord>> FindDamagedWordsAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var texts = await uow.Transactions.GetAllTextsAsync(ct);
        return UmlautRepair.Analyze(texts, texts);
    }

    /// <summary>Merkt Korrekturen für künftige Importe (vorhandene Einträge mit gleichem Suchtext werden überschrieben).</summary>
    public async Task RememberAsync(IReadOnlyCollection<Replacement> replacements, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        await RememberAsync(uow, replacements, ct);
        await uow.SaveChangesAsync(ct);
    }

    /// <summary>Wendet Korrekturen beschädigter Wörter auf alle Buchungen an; liefert die Zahl geänderter Buchungen.</summary>
    public async Task<int> RepairTransactionsAsync(IReadOnlyCollection<Replacement> replacements, bool remember, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var transactions = await uow.Transactions.QueryAsync(null, DateRange.All, ct);
        var changed = 0;
        foreach (var t in transactions)
        {
            var before = (t.Counterparty, t.Purpose, t.Notes, t.BookingText);
            t.Counterparty = UmlautRepair.Apply(t.Counterparty, replacements);
            t.Purpose = UmlautRepair.Apply(t.Purpose, replacements);
            t.Notes = t.Notes is null ? null : UmlautRepair.Apply(t.Notes, replacements);
            t.BookingText = t.BookingText is null ? null : UmlautRepair.Apply(t.BookingText, replacements);
            if (before != (t.Counterparty, t.Purpose, t.Notes, t.BookingText))
            {
                changed++;
            }
        }
        if (remember)
        {
            await RememberAsync(uow, replacements, ct);
        }
        await uow.SaveChangesAsync(ct);
        return changed;
    }

    public async Task<int> CountMatchesAsync(TextReplaceRequest request, CancellationToken ct = default)
    {
        Validate(request);
        await using var uow = uowFactory.Create();
        return (await LoadAsync(uow, request, ct)).Count(t => Fields(t, request.Fields).Any(v => Contains(v, request)));
    }

    /// <summary>Ersetzt Text in den gewählten Feldern; liefert die Zahl geänderter Buchungen.</summary>
    public async Task<int> ReplaceAsync(TextReplaceRequest request, CancellationToken ct = default)
    {
        Validate(request);
        await using var uow = uowFactory.Create();
        var comparison = request.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        string Apply(string value) => value.Replace(request.Search, request.Replace, comparison);

        var changed = 0;
        foreach (var t in await LoadAsync(uow, request, ct))
        {
            var before = (t.Counterparty, t.Purpose, t.Notes);
            if (request.Fields.HasFlag(TextFields.Counterparty)) t.Counterparty = Apply(t.Counterparty);
            if (request.Fields.HasFlag(TextFields.Purpose)) t.Purpose = Apply(t.Purpose);
            if (request.Fields.HasFlag(TextFields.Notes) && t.Notes is not null) t.Notes = Apply(t.Notes);
            if (before != (t.Counterparty, t.Purpose, t.Notes))
            {
                changed++;
            }
        }
        await uow.SaveChangesAsync(ct);
        return changed;
    }

    private static async Task RememberAsync(IUnitOfWork uow, IReadOnlyCollection<Replacement> replacements, CancellationToken ct)
    {
        var existing = (await uow.Imports.GetReplacementsAsync(ct)).ToDictionary(r => r.Search, StringComparer.Ordinal);
        foreach (var r in replacements.Where(r => r.Search.Length > 0 && r.Replace.Length > 0 && r.Search != r.Replace))
        {
            if (existing.TryGetValue(r.Search, out var stored))
            {
                stored.Replacement = r.Replace;
            }
            else
            {
                var added = new TextReplacement { Search = r.Search, Replacement = r.Replace, CreatedAt = DateTime.Now };
                uow.Imports.AddReplacement(added);
                existing[r.Search] = added;
            }
        }
    }

    private static async Task<List<Domain.Transactions.Transaction>> LoadAsync(IUnitOfWork uow, TextReplaceRequest request, CancellationToken ct)
    {
        var all = await uow.Transactions.QueryAsync(null, DateRange.All, ct);
        if (request.TransactionIds is null)
        {
            return all;
        }
        var ids = request.TransactionIds.ToHashSet();
        return all.Where(t => ids.Contains(t.Id)).ToList();
    }

    private static IEnumerable<string> Fields(Domain.Transactions.Transaction t, TextFields fields)
    {
        if (fields.HasFlag(TextFields.Counterparty)) yield return t.Counterparty;
        if (fields.HasFlag(TextFields.Purpose)) yield return t.Purpose;
        if (fields.HasFlag(TextFields.Notes) && t.Notes is not null) yield return t.Notes;
    }

    private static bool Contains(string value, TextReplaceRequest request) =>
        value.Contains(request.Search, request.MatchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase);

    private static void Validate(TextReplaceRequest request)
    {
        if (string.IsNullOrEmpty(request.Search))
        {
            throw new DomainException("Bitte einen Suchtext angeben.");
        }
        if (request.Fields == TextFields.None)
        {
            throw new DomainException("Bitte mindestens ein Feld auswählen.");
        }
    }
}
