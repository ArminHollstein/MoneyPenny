using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Importing;

/// <summary>Alles, was für die Vorschau aus der Datenbank gebraucht wird.</summary>
public sealed record ImportContext(
    Account Account,
    IReadOnlyList<ExistingBooking> ExistingBookings,
    IReadOnlyList<CategoryRule> Rules,
    IReadOnlyList<TransferCandidate> TransferCandidates,
    IReadOnlyDictionary<int, string> AccountNames)
{
    /// <summary>Gemerkte Korrekturen beschädigter Wörter.</summary>
    public IReadOnlyCollection<Replacement> Replacements { get; init; } = [];

    /// <summary>Texte vorhandener Buchungen als Wortschatz für Korrekturvorschläge.</summary>
    public IReadOnlyList<string> VocabularyTexts { get; init; } = [];

    /// <summary>Buchungen von Depot-Transaktionen auf diesem Konto, die noch auf ihre Zeile im Kontoauszug warten.</summary>
    public IReadOnlyList<CashBookingCandidate> DepotBookings { get; init; } = [];

    /// <summary>Verknüpfte Umbuchungsseiten dieses Kontos ohne Bankdaten, die eine Zeile ergänzen kann.</summary>
    public IReadOnlyList<CashBookingCandidate> TransferSides { get; init; } = [];

    /// <summary>Kategorie-Vorschläge aus dem Verlauf; ohne Suggester gibt es nur Regel-Treffer.</summary>
    public CategorySuggester? Suggester { get; init; }

    /// <summary>Vormerkungen des Kontos, die eine neue Zeile buchen kann.</summary>
    public IReadOnlyList<PendingCandidate> PendingBookings { get; init; } = [];

    public PendingMatcherOptions PendingOptions { get; init; } = PendingMatcherOptions.Default;

    /// <summary>
    /// Erkennt Überweisungen auf eigene Konten an der IBAN und Beiträge zu Vorsorgeverträgen an der Vertragsnummer; ohne
    /// Detector nur Abgleich über Betrag und Datum.
    /// </summary>
    public TransferTargetDetector? TargetDetector { get; init; }
}

/// <summary>
/// Baut aus einer eingelesenen Datei die Importvorschau: Dubletten markieren, Kategorien per Regel vorschlagen,
/// Vormerkungen zuordnen, die eine Zeile bucht, Gegenbuchungen von Umbuchungen finden, Salden für Abgleich bzw. Anfangssaldo ableiten und beschädigte
/// Umlaute mit gemerkten Korrekturen reparieren.
/// </summary>
/// <remarks>
/// Fingerabdrücke entstehen aus dem Originaltext der Datei, angezeigt und gespeichert wird der reparierte Text.
/// So bleibt die Dublettenerkennung stabil, egal welche Korrekturen später dazukommen.
/// </remarks>
public static class ImportPreviewBuilder
{
    public static ImportPreview Build(string fileName, int? profileId, ParsedStatement statement, ImportContext context, ImportMapping? mapping)
    {
        var accountId = context.Account.Id;
        var valid = statement.Rows.Where(r => r.IsValid).ToList();
        var sources = valid.Select(ToSource).ToList();
        var hashes = ImportFingerprint.ComputeAll(accountId, sources);
        var legacyHashes = ImportFingerprint.ComputeAllLegacy(accountId, sources);

        var detector = new DuplicateDetector(context.ExistingBookings);
        var rules = new CategoryRuleEngine(context.Rules);
        var statuses = detector.ClassifyAll(sources.Select((s, i) => new DuplicateProbe(hashes[i], legacyHashes[i], s)).ToList())
            .Select(ToStatus).ToList();

        var depotBookings = MatchDepotBookings(valid, statuses, context.DepotBookings);
        var transferSides = MatchTransferSides(valid, statuses, depotBookings, context.TransferSides);
        foreach (var i in transferSides.Keys)
        {
            statuses[i] = ImportRowStatus.TransferSide;
        }
        var pendingBookings = MatchPendingBookings(valid, statuses, depotBookings, context);
        var (transfers, counterparts) = MatchTransfers(valid, statuses, pendingBookings, context);

        var rows = new List<ImportPreviewRow>();
        var validIndex = 0;
        foreach (var raw in statement.Rows)
        {
            var row = Repair(raw, context.Replacements);
            if (!row.IsValid)
            {
                rows.Add(InvalidRow(rows.Count, row));
                continue;
            }

            var i = validIndex++;
            if (depotBookings.TryGetValue(i, out var depotBooking))
            {
                rows.Add(new ImportPreviewRow(rows.Count, row.LineNumber, ImportRowStatus.DepotBooking, null, row.BookingDate!.Value,
                    row.ValueDate, row.Amount!.Value, row.Counterparty, row.Purpose, row.BookingText, row.CounterpartyIban, row.Balance,
                    hashes[i], null, null, null, row.Notes) { LegacyHash = legacyHashes[i], DepotBookingId = depotBooking.TransactionId });
                continue;
            }
            if (transferSides.TryGetValue(i, out var transferSide))
            {
                rows.Add(new ImportPreviewRow(rows.Count, row.LineNumber, ImportRowStatus.TransferSide, null, row.BookingDate!.Value,
                    row.ValueDate, row.Amount!.Value, row.Counterparty, row.Purpose, row.BookingText, row.CounterpartyIban, row.Balance,
                    hashes[i], null, null, null, row.Notes) { LegacyHash = legacyHashes[i], TransferSideId = transferSide.TransactionId });
                continue;
            }

            var transfer = transfers.TryGetValue(i, out var candidate)
                ? new TransferSuggestion(candidate.TransactionId, candidate.AccountId,
                    context.AccountNames.GetValueOrDefault(candidate.AccountId, "?"), candidate.BookingDate)
                : null;
            var counterpart = counterparts.TryGetValue(i, out var targetId)
                ? new CounterpartSuggestion(targetId, context.AccountNames.GetValueOrDefault(targetId, "?"))
                : null;
            var isTransfer = transfer is not null || counterpart is not null;
            var rule = isTransfer ? null : rules.FindMatchingRule(ToTransaction(accountId, row));
            var history = !isTransfer && rule is null && statuses[i] != ImportRowStatus.Duplicate
                ? context.Suggester?.Suggest(ToFacts(row))
                : null;

            rows.Add(new ImportPreviewRow(rows.Count, row.LineNumber, statuses[i], null, row.BookingDate!.Value, row.ValueDate,
                row.Amount!.Value, row.Counterparty, row.Purpose, row.BookingText, row.CounterpartyIban, row.Balance,
                hashes[i], rule?.CategoryId ?? history?.CategoryId, rule?.Name, transfer, row.Notes)
            {
                LegacyHash = legacyHashes[i],
                HistorySuggestion = history,
                Pending = pendingBookings.TryGetValue(i, out var pending) ? ToSuggestion(pending) : null,
                Counterpart = counterpart,
            });
        }

        var balanceRows = valid.Where(r => r.Balance is not null)
            .Select(r => new BalanceRow(r.BookingDate!.Value, r.Amount!.Value, r.Balance!.Value)).ToList();
        var balances = StatementBalances.Analyze(balanceRows);
        // Auch die Kopfzeile gehört dazu: "Empf�nger" steht oft nur dort.
        var damagedWords = UmlautRepair.Analyze(
            rows.SelectMany(r => new[] { r.Counterparty, r.Purpose, r.BookingText, r.Notes }).Concat(mapping?.DisplayHeader ?? []),
            context.VocabularyTexts);

        return new ImportPreview(fileName, accountId, profileId, statement.EncodingName, rows,
            balances?.Closing, balances?.Opening, context.ExistingBookings.Count == 0, mapping, statement.HasDamagedCharacters)
        {
            DamagedWords = damagedWords,
            AccountOpening = new DatedBalance(context.Account.OpeningDate, context.Account.OpeningBalance),
            FileBalanceBeforeAccountOpening = StatementBalances.BalanceBefore(balanceRows, context.Account.OpeningDate),
        };
    }

    /// <summary>
    /// Gegenbuchungen von Umbuchungen. Zeilen, deren Gegen-IBAN oder Verwendungszweck ein anderes eigenes Konto nennt, suchen
    /// ihre Gegenbuchung nur dort; fehlt sie, wird eine Gegenbuchung angelegt (<c>counterparts</c>: Zeile → Zielkonto). Die
    /// übrigen Zeilen werden wie bisher allein über Betrag und Datum zugeordnet. Jede vorhandene Buchung wird höchstens einmal vergeben.
    /// Zeilen, die eine Vormerkung buchen, werden nur Umbuchung, wenn sie ein eigenes Konto nennen – die gebuchte Vormerkung
    /// wird dann zur Umbuchung.
    /// </summary>
    private static (IReadOnlyDictionary<int, TransferCandidate> Transfers, IReadOnlyDictionary<int, int> Counterparts) MatchTransfers(
        IReadOnlyList<StatementRow> valid, IReadOnlyList<ImportRowStatus> statuses, IReadOnlyDictionary<int, PendingMatch> pendingBookings,
        ImportContext context)
    {
        var accountId = context.Account.Id;
        var probes = valid.Select((r, i) => (r, i))
            .Where(x => statuses[x.i] is ImportRowStatus.New or ImportRowStatus.PossibleDuplicate)
            .Select(x => (Probe: new TransferProbe(x.i, accountId, x.r.BookingDate!.Value, x.r.Amount!.Value),
                Target: context.TargetDetector?.FindTarget(accountId, x.r.CounterpartyIban, x.r.Purpose, x.r.Amount!.Value)))
            .Where(p => p.Target is not null || !pendingBookings.ContainsKey(p.Probe.Key))
            .ToList();

        var transfers = new Dictionary<int, TransferCandidate>();
        var counterparts = new Dictionary<int, int>();
        foreach (var group in probes.Where(p => p.Target is not null).GroupBy(p => p.Target!.Value))
        {
            var matched = TransferMatcher.Match(group.Select(p => p.Probe), Unused(context.TransferCandidates.Where(c => c.AccountId == group.Key)));
            foreach (var (probe, _) in group)
            {
                if (matched.TryGetValue(probe.Key, out var candidate))
                {
                    transfers[probe.Key] = candidate;
                }
                else if (probe.Amount != 0)
                {
                    counterparts[probe.Key] = group.Key;
                }
            }
        }

        foreach (var (key, candidate) in TransferMatcher.Match(probes.Where(p => p.Target is null).Select(p => p.Probe),
                     Unused(context.TransferCandidates)))
        {
            transfers[key] = candidate;
        }
        return (transfers, counterparts);

        IEnumerable<TransferCandidate> Unused(IEnumerable<TransferCandidate> candidates) =>
            candidates.Where(c => transfers.Values.All(t => t.TransactionId != c.TransactionId)).ToList();
    }

    /// <summary>
    /// Zeilen, die eine schon erfasste Umbuchungsseite ohne Bankdaten ergänzen (gleicher Betrag, wenige Tage Abstand) – etwa eine
    /// von Hand angelegte Umbuchung, deren Abbuchung jetzt per Kontoauszug kommt. Auch mögliche Dubletten zählen: Sie sind
    /// genau diese Buchung.
    /// </summary>
    private static IReadOnlyDictionary<int, CashBookingCandidate> MatchTransferSides(IReadOnlyList<StatementRow> valid,
        IReadOnlyList<ImportRowStatus> statuses, IReadOnlyDictionary<int, CashBookingCandidate> depotBookings,
        IReadOnlyList<CashBookingCandidate> transferSides) =>
        transferSides.Count == 0
            ? new Dictionary<int, CashBookingCandidate>()
            : CashBookingMatcher.Match(
                valid.Select((r, i) => (r, i))
                    .Where(x => statuses[x.i] is ImportRowStatus.New or ImportRowStatus.PossibleDuplicate && !depotBookings.ContainsKey(x.i))
                    .Select(x => new CashBookingProbe(x.i, x.r.BookingDate!.Value, x.r.Amount!.Value)),
                transferSides);

    /// <summary>Neue Zeilen, die zu einer schon vorhandenen Depot-Buchung gehören (gleicher Betrag, wenige Tage Abstand).</summary>
    private static IReadOnlyDictionary<int, CashBookingCandidate> MatchDepotBookings(IReadOnlyList<StatementRow> valid,
        IReadOnlyList<ImportRowStatus> statuses, IReadOnlyList<CashBookingCandidate> depotBookings) =>
        depotBookings.Count == 0
            ? new Dictionary<int, CashBookingCandidate>()
            : CashBookingMatcher.Match(
                valid.Select((r, i) => (r, i))
                    .Where(x => statuses[x.i] == ImportRowStatus.New)
                    .Select(x => new CashBookingProbe(x.i, x.r.BookingDate!.Value, x.r.Amount!.Value)),
                depotBookings);

    /// <summary>
    /// Neue Zeilen, die eine Vormerkung buchen – nicht Dubletten oder Ergänzungen von Depot-Buchungen. Verglichen wird mit
    /// dem reparierten Empfänger, wie ihn auch der Nutzer sieht.
    /// </summary>
    private static IReadOnlyDictionary<int, PendingMatch> MatchPendingBookings(IReadOnlyList<StatementRow> valid,
        IReadOnlyList<ImportRowStatus> statuses, IReadOnlyDictionary<int, CashBookingCandidate> depotBookings, ImportContext context) =>
        context.PendingBookings.Count == 0
            ? new Dictionary<int, PendingMatch>()
            : new PendingMatcher(context.PendingOptions).Match(
                valid.Select((r, i) => (r, i))
                    .Where(x => statuses[x.i] == ImportRowStatus.New && !depotBookings.ContainsKey(x.i))
                    .Select(x => new PendingProbe(x.i, x.r.BookingDate!.Value, x.r.Amount!.Value,
                        UmlautRepair.Apply(x.r.Counterparty, context.Replacements))),
                context.PendingBookings);

    private static PendingSuggestion ToSuggestion(PendingMatch match) =>
        new(match.Pending.TransactionId, match.Pending.BookingDate, match.Pending.Amount, match.Pending.Counterparty, match.Deviation,
            match.Kind == PendingMatchKind.Late);

    private static StatementRow Repair(StatementRow row, IReadOnlyCollection<Replacement> replacements) =>
        replacements.Count == 0
            ? row
            : row with
            {
                Counterparty = UmlautRepair.Apply(row.Counterparty, replacements),
                Purpose = UmlautRepair.Apply(row.Purpose, replacements),
                BookingText = row.BookingText is null ? null : UmlautRepair.Apply(row.BookingText, replacements),
                Notes = row.Notes is null ? null : UmlautRepair.Apply(row.Notes, replacements),
            };

    private static FingerprintSource ToSource(StatementRow r) =>
        new(r.BookingDate!.Value, r.Amount!.Value, r.Counterparty, r.Purpose);

    private static ImportRowStatus ToStatus(DuplicateStatus status) => status switch
    {
        DuplicateStatus.Duplicate => ImportRowStatus.Duplicate,
        DuplicateStatus.PossibleDuplicate => ImportRowStatus.PossibleDuplicate,
        _ => ImportRowStatus.New,
    };

    private static Transaction ToTransaction(int accountId, StatementRow r)
    {
        var t = Transaction.Create(accountId, r.BookingDate!.Value, r.Amount!.Value, r.Counterparty, r.Purpose);
        t.BookingText = r.BookingText;
        t.CounterpartyIban = r.CounterpartyIban;
        return t;
    }

    private static BookingFacts ToFacts(StatementRow r) =>
        new(r.BookingDate!.Value, r.Amount!.Value, r.Counterparty, r.CounterpartyIban, r.Purpose, r.BookingText);

    private static ImportPreviewRow InvalidRow(int index, StatementRow r) =>
        new(index, r.LineNumber, ImportRowStatus.Invalid, r.Error, r.BookingDate ?? default, r.ValueDate, r.Amount ?? 0,
            r.Counterparty, r.Purpose, r.BookingText, r.CounterpartyIban, r.Balance, "", null, null, null);
}
