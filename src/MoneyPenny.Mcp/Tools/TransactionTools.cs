using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Mcp.Resolving;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class TransactionTools(
    DatabaseAccess database,
    TransactionService transactions,
    AccountService accounts,
    CategoryService categories,
    TransactionMasker masker,
    TimeProvider time)
{
    public const int DefaultDays = 90;
    public const int DefaultLimit = 50;
    public const int MaxLimit = 200;

    [McpServerTool(Name = "search_transactions", Title = "Buchungen suchen", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Sucht Buchungen, neueste zuerst. Ohne from/to: die letzten 90 Tage. Datenschutz: Privatpersonen erscheinen "
                 + "als „Gegenseite #n“ (pro Sitzung gleichbleibend), IBANs gekürzt, lange Nummern im Verwendungszweck als *, "
                 + "Vertragsnummern eigener Vorsorgeverträge als [Vertrag]. "
                 + "Count, TotalInflow (Summe der positiven Beträge) und TotalOutflow (Summe der negativen, also ein negativer Wert) "
                 + "gelten für alle Treffer, auch wenn die Liste wegen limit gekürzt ist (Truncated). Umbuchungen, "
                 + "Wertpapierhandel und Wertentwicklungen (Kind Valuation) sind darin nicht enthalten. "
                 + "Erstattungen sind NICHT mit Ausgaben verrechnet; für Ausgaben je "
                 + "Zeitraum oder Kategorie (wie in der App) cashflow_report verwenden. IsPending = true: Vormerkung, also "
                 + "feststehend, aber von der Bank noch nicht gebucht.")]
    public async Task<TransactionSearchResult> SearchTransactions(
        [Description("Erster Tag, Format JJJJ-MM-TT.")] DateOnly? from = null,
        [Description("Letzter Tag, Format JJJJ-MM-TT.")] DateOnly? to = null,
        [Description("Kontoname wie in list_accounts.")] string? account = null,
        [Description("Kategorie als Pfad oder Name wie in list_categories; schließt Unterkategorien ein.")] string? category = null,
        [Description("income, expense, transfer, securitytrade oder valuation (Wertentwicklung eines Vorsorgevertrags laut Standmitteilung).")] string? type = null,
        [Description("Mindestbetrag ohne Vorzeichen.")] decimal? minAmount = null,
        [Description("Höchstbetrag ohne Vorzeichen.")] decimal? maxAmount = null,
        [Description("Wörter, die alle im sichtbaren Text vorkommen müssen (Gegenseite, Verwendungszweck, Kategorie, "
                     + "Buchungstext, Tags). Einfacher Text, keine Platzhalter oder regulären Ausdrücke.")] string? text = null,
        [Description("Nur Buchungen ohne Kategorie.")] bool onlyUncategorized = false,
        [Description("Höchstzahl zurückgegebener Buchungen (Standard 50, höchstens 200).")] int limit = DefaultLimit,
        [Description("true: nur Vormerkungen, false: nur gebuchte Buchungen, weglassen: beide.")] bool? pending = null,
        CancellationToken ct = default)
    {
        var range = ResolveRange(from, to);
        var effectiveLimit = ResolveLimit(limit);
        await database.EnsureOpenAsync(ct);

        var filter = new TransactionFilter
        {
            Range = range,
            AccountId = account is null ? null : AccountResolver.Resolve(await accounts.GetAllAsync(includeArchived: true, ct), account).Id,
            CategoryId = category is null ? null : CategoryResolver.Resolve(await categories.GetHierarchyAsync(ct), category).Id,
            Type = ParseType(type),
            MinAmount = minAmount,
            MaxAmount = maxAmount,
            OnlyUncategorized = onlyUncategorized,
        };

        // Die Textsuche läuft bewusst erst nach der Maskierung, siehe MaskedTextFilter.
        var terms = MaskedTextFilter.Terms(text);
        var matches = (await transactions.QueryAsync(filter, ct)).Items
            .Where(t => pending is null || t.IsPending == pending)
            .Select(masker.Mask)
            .Where(t => MaskedTextFilter.Matches(t, terms))
            .ToList();
        return TransactionSearchResult.Of(range.From, range.To, matches, effectiveLimit);
    }

    private DateRange ResolveRange(DateOnly? from, DateOnly? to)
    {
        if (from is null && to is null)
        {
            var today = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
            return new DateRange(today.AddDays(-DefaultDays), today);
        }
        if (from > to)
        {
            throw new McpException($"from ({from:yyyy-MM-dd}) liegt nach to ({to:yyyy-MM-dd}).");
        }
        return new DateRange(from, to);
    }

    private static int ResolveLimit(int limit) =>
        limit < 1 ? throw new McpException("limit muss mindestens 1 sein.") : Math.Min(limit, MaxLimit);

    private static TransactionType? ParseType(string? type) =>
        type is null ? null
        : Enum.TryParse<TransactionType>(type.Trim(), ignoreCase: true, out var parsed) && Enum.IsDefined(parsed) ? parsed
        : throw new McpException($"Unbekannter type „{type}“. Erlaubt: income, expense, transfer, securitytrade, valuation.");
}
