using System.ComponentModel;
using ModelContextProtocol;
using ModelContextProtocol.Server;
using MoneyPenny.Application.Banking;
using MoneyPenny.Application.Reports;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Mcp.Masking;
using MoneyPenny.Mcp.Resolving;

namespace MoneyPenny.Mcp.Tools;

[McpServerToolType]
internal sealed class RecurringTools(
    DatabaseAccess database,
    RecurringPaymentService recurring,
    AccountService accounts,
    TransactionService transactions,
    TransactionMasker masker,
    TimeProvider time)
{
    public const int DefaultLookbackYears = 3;
    public const int MaxLookbackYears = 10;
    public const int MaxPayments = 100;

    [McpServerTool(Name = "recurring_payments", Title = "Regelmäßige Zahlungen", ReadOnly = true, Destructive = false, OpenWorld = false)]
    [Description("Listet erkannte regelmäßige Zahlungen (Abos, Verträge, Daueraufträge, Gehalt) mit Rhythmus (Weekly, Monthly, "
                 + "Quarterly, HalfYearly, Yearly), Betrag, Monatsbetrag, letztem und nächstem Termin. Erkannt wird aus den "
                 + "Buchungen der letzten lookbackYears Jahre; beendete Zahlungen fehlen. Privatpersonen erscheinen als "
                 + "„Gegenseite #n“. MonthlyIncome und MonthlyExpenses summieren die Monatsbeträge aller Zahlungen. Ausgaben sind negativ.")]
    public async Task<RecurringPaymentsResult> RecurringPayments(
        [Description("Kontoname wie in list_accounts; ohne Angabe alle Konten.")] string? account = null,
        [Description("Rückblick in Jahren für die Erkennung (Standard 3, höchstens 10). Jahresbeiträge brauchen etwa drei Jahre.")]
        int lookbackYears = DefaultLookbackYears,
        CancellationToken ct = default)
    {
        if (lookbackYears is < 1 or > MaxLookbackYears)
        {
            throw new McpException($"lookbackYears muss zwischen 1 und {MaxLookbackYears} liegen.");
        }
        await database.EnsureOpenAsync(ct);

        var asOf = DateOnly.FromDateTime(time.GetLocalNow().DateTime);
        var from = asOf.AddYears(-lookbackYears);
        IReadOnlySet<int>? accountIds = account is null
            ? null
            : new HashSet<int> { AccountResolver.Resolve(await accounts.GetAllAsync(includeArchived: false, ct), account).Id };

        var detected = await recurring.DetectAsync(from, asOf, accountIds, ct: ct);
        var bookingTexts = await BookingTextsByTransactionAsync(detected.SelectMany(d => d.Payment.TransactionIds), ct);

        var overview = detected.Select(d => new RecurringPaymentOverview(
                MaskCounterparty(d.Payment.Counterparty, d.Payment.TransactionIds.Select(id => bookingTexts.GetValueOrDefault(id))).Text,
                d.AccountName,
                d.Payment.Interval.ToString(),
                d.Payment.Amount,
                d.Payment.MonthlyAmount,
                d.Payment.LastDate,
                d.Payment.NextDate,
                d.Payment.Occurrences,
                d.CategoryPath))
            .ToList();
        return RecurringPaymentsResult.Of(from, asOf, overview, MaxPayments);
    }

    /// <summary>
    /// Der Buchungstext steht nicht an der erkannten Zahlung, entscheidet aber über Firma oder Person (Lastschrift). Eine
    /// Firma, sobald eine der zugehörigen Buchungen als Firma gilt – sonst wäre das Ergebnis vom Zufall der letzten Buchung abhängig.
    /// </summary>
    private MaskedName MaskCounterparty(string counterparty, IEnumerable<string?> bookingTexts)
    {
        var results = bookingTexts.Distinct().Select(text => masker.MaskName(counterparty, text)).ToList();
        return results.FirstOrDefault(r => r.PersonName is null) ?? results.FirstOrDefault() ?? masker.MaskName(counterparty, null);
    }

    private async Task<Dictionary<int, string?>> BookingTextsByTransactionAsync(IEnumerable<int> ids, CancellationToken ct)
    {
        var wanted = ids.ToHashSet();
        if (wanted.Count == 0)
        {
            return [];
        }
        var items = (await transactions.QueryAsync(new TransactionFilter { Range = DateRange.All, Ids = wanted }, ct)).Items;
        return items.ToDictionary(i => i.Id, i => i.BookingText);
    }
}
