using MoneyPenny.Application.Abstractions;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.Application.Investments.Documents;

/// <summary>
/// Import von Bankbelegen ins Depot: Belege lesen, Vorschau mit Dubletten-, Konto- und Bestandsabgleich bauen,
/// danach Wertpapiere anlegen, Transaktionen buchen (vorhandene Bankbuchungen werden verknüpft) und Kurse übernehmen.
/// </summary>
public sealed class SecurityDocumentImportService(
    IUnitOfWorkFactory uowFactory,
    ISecurityDocumentReader reader,
    SecurityService securities,
    SecurityTransactionService transactions)
{
    /// <summary>Depot, dessen Nummer in einem der Belege steht – sonst <c>null</c>.</summary>
    public async Task<int?> SuggestDepotAsync(IReadOnlyList<DocumentFile> files, CancellationToken ct = default)
    {
        var numbers = files.Select(f => reader.Read(f.Content).DepotNumber).OfType<string>().ToHashSet();
        if (numbers.Count == 0)
        {
            return null;
        }
        await using var uow = uowFactory.Create();
        return (await uow.Investments.GetDepotsAsync(includeArchived: false, ct))
            .FirstOrDefault(d => d.DepotNumber is { } n && numbers.Contains(new string(n.Where(char.IsDigit).ToArray())))?.Id;
    }

    public async Task<DocumentImportPreview> PreviewAsync(int depotId, IReadOnlyList<DocumentFile> files, CancellationToken ct = default)
    {
        var documents = files.Select(f => (File: f, Document: reader.Read(f.Content))).ToList();

        await using var uow = uowFactory.Create();
        var depot = await uow.Investments.FindDepotAsync(depotId, ct) ?? throw new DomainException("Bitte ein Depot auswählen.");
        var existing = await uow.Investments.GetTransactionsAsync(depotId, ct);
        // Physische Edelmetalle haben keine ISIN und kommen auf Belegen nicht vor.
        var known = (await uow.Investments.GetSecuritiesAsync(ct)).Where(s => s.Isin.Length > 0).ToDictionary(s => s.Isin, s => s.Id);

        var previews = BuildTransactionPreviews(documents, existing, known);
        previews = await MatchCashBookingsAsync(uow, depot.SettlementAccountId, previews, ct);

        var holdings = documents
            .Where(d => d.Document.Kind == SecurityDocumentKind.DepotStatement && d.Document.Date is not null)
            .SelectMany(d => d.Document.Holdings.Select(h =>
            {
                var securityId = known.TryGetValue(h.Security.Isin, out var id) ? id : (int?)null;
                var booked = securityId is { } sid ? PortfolioCalculator.QuantityAt(existing, sid, d.Document.Date!.Value) : 0;
                return new HoldingPreview(d.File.FileName, d.Document.Date!.Value, h, securityId, booked);
            }))
            .ToList();

        var summaries = documents
            .Select(d => new DocumentSummary(d.File.FileName, d.Document.Kind, d.Document.Title, d.Document.Date, d.Document.Warnings))
            .ToList();
        return new DocumentImportPreview(depotId, summaries, previews, holdings);
    }

    public async Task<DocumentImportResult> ImportAsync(DocumentImportPreview preview, IReadOnlyCollection<int> transactionKeys, bool importPrices,
        CancellationToken ct = default)
    {
        var selected = preview.Transactions.Where(t => t.CanImport && transactionKeys.Contains(t.Key))
            .OrderBy(t => t.Data.Date).ThenBy(t => t.Key).ToList();
        var errors = new List<string>();

        var (securityIds, created) = await EnsureSecuritiesAsync(selected, errors, ct);
        var plans = await SavingsPlansAsync(preview.DepotId, ct);

        int imported = 0, linked = 0, prices = 0;
        foreach (var entry in selected)
        {
            if (!securityIds.TryGetValue(entry.Data.Security.Isin, out var securityId))
            {
                continue;
            }
            try
            {
                await transactions.SaveAsync(ToDraft(preview.DepotId, entry, securityId, plans), ct);
                imported++;
                linked += entry.CashMatch is null ? 0 : 1;
                if (entry.Data.Type is SecurityTransactionType.Buy or SecurityTransactionType.Sell)
                {
                    await securities.SavePriceAsync(securityId, entry.Data.Date, entry.Data.Price, PriceSource.Import, ct);
                    prices++;
                }
            }
            catch (DomainException e)
            {
                errors.Add($"{entry.FileName}: {e.Message}");
            }
        }

        if (importPrices)
        {
            foreach (var holding in preview.Holdings.Where(h => h.CanImportPrice))
            {
                await securities.SavePriceAsync(holding.SecurityId!.Value, holding.Date, holding.Data.Price!.Value, PriceSource.Import, ct);
                prices++;
            }
        }

        return new DocumentImportResult(imported, linked, created, prices, errors);
    }

    private static List<TransactionPreview> BuildTransactionPreviews(
        IEnumerable<(DocumentFile File, SecurityDocument Document)> documents,
        IReadOnlyCollection<SecurityTransaction> existing,
        IReadOnlyDictionary<string, int> known)
    {
        var seen = new HashSet<string>();
        var result = new List<TransactionPreview>();
        foreach (var (file, document) in documents)
        {
            foreach (var data in document.Transactions)
            {
                var securityId = known.TryGetValue(data.Security.Isin, out var id) ? id : (int?)null;
                var key = DuplicateKey(data.Type, data.Security.Isin, data.Date, data.Quantity, data.Amount);
                var isDuplicate = !seen.Add(key) || (securityId is { } sid && existing.Any(t =>
                    t.SecurityId == sid && DuplicateKey(t.Type, data.Security.Isin, t.Date, t.Quantity, t.Amount) == key));

                result.Add(new TransactionPreview(
                    result.Count,
                    file.FileName,
                    data,
                    isDuplicate ? DocumentEntryStatus.Duplicate : DocumentEntryStatus.New,
                    securityId,
                    securityId is null ? SecurityClassification.Guess($"{data.Security.Name} {data.Security.Details}") : null,
                    null,
                    ToEntity(data).CashAmount));
            }
        }
        return result;
    }

    /// <summary>Dubletten-Schlüssel: Handel über die Stückzahl, Erträge und Steuern über den Betrag.</summary>
    private static string DuplicateKey(SecurityTransactionType type, string isin, DateOnly date, decimal quantity, decimal amount) =>
        type is SecurityTransactionType.Dividend or SecurityTransactionType.AdvanceLumpSum
            ? $"{type}|{isin}|{date:yyyyMMdd}|{amount:0.00}"
            : $"{type}|{isin}|{date:yyyyMMdd}|{quantity:0.########}";

    private static async Task<List<TransactionPreview>> MatchCashBookingsAsync(IUnitOfWork uow, int accountId,
        List<TransactionPreview> previews, CancellationToken ct)
    {
        var probes = previews.Where(p => p.CanImport && p.CashAmount is not null)
            .Select(p => new CashBookingProbe(p.Key, p.Data.Date, p.CashAmount!.Value))
            .ToList();
        if (probes.Count == 0)
        {
            return previews;
        }

        var range = new DateRange(probes.Min(p => p.Date).AddDays(-CashBookingMatcher.MaxDaysApart),
            probes.Max(p => p.Date).AddDays(CashBookingMatcher.MaxDaysApart));
        var matches = CashBookingMatcher.Match(probes, await uow.Transactions.GetUnlinkedCashBookingsAsync(accountId, range, ct));
        return previews.Select(p => matches.TryGetValue(p.Key, out var match) ? p with { CashMatch = match } : p).ToList();
    }

    /// <summary>
    /// Legt unbekannte Wertpapiere an; liefert die Id je ISIN und die Zahl neu angelegter. Scheitert eines,
    /// fehlen seine Transaktionen im Ergebnis und der Grund steht in <paramref name="errors"/>.
    /// </summary>
    private async Task<(Dictionary<string, int> Ids, int Created)> EnsureSecuritiesAsync(IReadOnlyList<TransactionPreview> selected,
        List<string> errors, CancellationToken ct)
    {
        var ids = selected.Where(s => s.SecurityId is not null).GroupBy(s => s.Data.Security.Isin)
            .ToDictionary(g => g.Key, g => g.First().SecurityId!.Value);
        var created = 0;
        foreach (var entry in selected.Where(s => s.SecurityId is null).GroupBy(s => s.Data.Security.Isin).Select(g => g.First()))
        {
            var security = entry.Data.Security;
            var guess = entry.NewSecurity ?? SecurityClassification.Guess(security.Name);
            try
            {
                ids[security.Isin] = await securities.SaveAsync(new SecurityDraft(null, security.Name, security.Isin, security.Wkn,
                    guess.Type, guess.AssetClass, guess.DistributionPolicy, "EUR", null), ct);
                created++;
            }
            catch (DomainException e)
            {
                errors.Add($"{security.Name}: {e.Message}");
            }
        }
        return (ids, created);
    }

    private async Task<Dictionary<int, int>> SavingsPlansAsync(int depotId, CancellationToken ct)
    {
        await using var uow = uowFactory.Create();
        return (await uow.Investments.GetSavingsPlansAsync(depotId, ct))
            .GroupBy(p => p.SecurityId)
            .ToDictionary(g => g.Key, g => g.OrderByDescending(p => p.IsActive).First().Id);
    }

    private static SecurityTransactionDraft ToDraft(int depotId, TransactionPreview entry, int securityId, IReadOnlyDictionary<int, int> plans)
    {
        var d = entry.Data;
        var notes = SecurityTransactionNotes.FromDocument(d.IsSavingsPlan, d.OrderNumber, entry.FileName);
        return new SecurityTransactionDraft(null, depotId, securityId, d.Type, d.Date, d.Quantity, d.Price, d.Amount, d.Fees, d.Taxes,
            null, d.ExemptionUsed, notes,
            SavingsPlanId: d.IsSavingsPlan && plans.TryGetValue(securityId, out var plan) ? plan : null,
            LinkCashTransactionId: entry.CashMatch?.TransactionId);
    }

    /// <summary>Für die Berechnung des Geldflusses nach denselben Regeln wie beim Speichern.</summary>
    private static SecurityTransaction ToEntity(DocumentTransaction d) => new()
    {
        Type = d.Type,
        Quantity = d.Quantity,
        Price = d.Price,
        Amount = d.Amount,
        Fees = d.Fees,
        Taxes = d.Taxes,
    };
}
