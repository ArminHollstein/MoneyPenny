using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Banking;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Categorization;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Investments;
using MoneyPenny.Domain.Reporting;
using MoneyPenny.Domain.Rules;
using MoneyPenny.Domain.Transactions;

namespace MoneyPenny.Application.Importing;

public sealed class ImportService(IUnitOfWorkFactory uowFactory, IStatementParser parser, IPdfStatementReader pdfReader)
{
    /// <summary>
    /// Wählt das Profil, mit dem sich die meisten Zeilen lesen lassen, und das Konto anhand der IBAN –
    /// zuerst aus den Infozeilen der Datei, sonst aus dem Dateinamen.
    /// </summary>
    public async Task<ImportDetection> DetectAsync(byte[] content, string? fileName = null, CancellationToken ct = default)
    {
        if (StatementFile.IsPdf(content))
        {
            return await DetectPdfAsync(content, ct);
        }

        await using var uow = uowFactory.Create();
        var profiles = await uow.Imports.GetProfilesAsync(ct);

        var best = profiles
            .Select(p => (Profile: p, Statement: parser.Parse(content, CsvLayout.FromProfile(p))))
            .Where(x => x.Statement.HeaderFound)
            .OrderByDescending(x => x.Statement.Rows.Count(r => r.IsValid))
            .ThenByDescending(x => x.Profile.IsBuiltIn)
            .FirstOrDefault();

        if (best.Profile is null)
        {
            return new ImportDetection(null, null, null);
        }

        var accounts = await uow.Accounts.GetAllAsync(includeArchived: false, ct);
        var candidates = new[] { best.Statement.Iban }.Concat(StatementFileName.IbanCandidates(fileName)).OfType<string>().ToList();
        var account = candidates.Select(iban => accounts.FirstOrDefault(a => a.Iban == iban)).FirstOrDefault(a => a is not null);
        return new ImportDetection(best.Profile, account?.Id, account?.Iban ?? candidates.FirstOrDefault());
    }

    /// <summary>Jüngste importierte Buchung je Konto – Hinweis, ab welchem Datum der nächste Export nötig ist.</summary>
    public async Task<IReadOnlyDictionary<int, DateOnly>> GetImportedUntilAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Accounts.GetLastImportedBookingDatesAsync(ct);
    }

    public bool IsPdfStatement(byte[] content) => StatementFile.IsPdf(content) && pdfReader.Read(content) is not null;

    /// <summary>PDF-Kontoauszug: Konto über die IBAN eines der enthaltenen Konten; kein Profil nötig.</summary>
    private async Task<ImportDetection> DetectPdfAsync(byte[] content, CancellationToken ct)
    {
        if (pdfReader.Read(content) is not { } statement)
        {
            return new ImportDetection(null, null, null);
        }
        await using var uow = uowFactory.Create();
        var accounts = await uow.Accounts.GetAllAsync(includeArchived: false, ct);
        var ibans = statement.Accounts.Select(a => a.Iban).OfType<string>().ToList();
        var account = ibans.Select(iban => accounts.FirstOrDefault(a => a.Iban == iban)).FirstOrDefault(a => a is not null);
        return new ImportDetection(null, account?.Id, account?.Iban ?? ibans.FirstOrDefault()) { IsPdfStatement = true };
    }

    /// <summary>
    /// Erstellt die Importvorschau. Spaltenzuordnung: <paramref name="columnOverride"/> (vom Nutzer geändert),
    /// sonst die für diese Kopfzeile bestätigte, sonst die aus den Spaltennamen bzw. Positionen des Profils.
    /// </summary>
    public async Task<ImportPreview> PreviewAsync(string fileName, byte[] content, int profileId, int accountId,
        CsvColumns? columnOverride = null, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var profile = await uow.Imports.FindProfileAsync(profileId, ct) ?? throw new DomainException("Bitte ein Importprofil wählen.");
        var account = await uow.Accounts.FindAsync(accountId, ct) ?? throw new DomainException("Bitte ein Konto wählen.");

        var layout = CsvLayout.FromProfile(profile);
        var raw = parser.ReadRaw(content, layout, sampleRows: 1);
        if (raw.Header.Count == 0)
        {
            throw new DomainException($"In der Datei wurde keine passende Kopfzeile gefunden – passt das Profil „{profile.Name}“?");
        }

        var replacements = await LoadReplacementsAsync(uow, ct);
        var confirmed = ConfirmedMappings.Find(profile, raw.Header);
        var columns = columnOverride ?? confirmed ?? layout.ResolveColumns(raw.Header);
        var mapping = new ImportMapping(raw.Header,
            (raw.SampleRows.FirstOrDefault() ?? []).Select(v => UmlautRepair.Apply(v, replacements)).ToList(),
            columns, layout.AmountMode, IsConfirmed: confirmed is not null && confirmed == columns)
        {
            DisplayHeader = raw.Header.Select(h => UmlautRepair.Apply(h, replacements)).ToList(),
        };
        var statement = parser.Parse(content, layout with { Columns = columns, HeaderNames = null });
        return await BuildPreviewAsync(uow, fileName, profileId, account, statement, mapping, ct);
    }

    /// <summary>
    /// Importvorschau für einen PDF-Kontoauszug. Enthält er mehrere Konten (Sparkonten-Auszug), wird das gewählte
    /// Konto über die IBAN bestimmt; die übrigen nennt <see cref="ImportPreview.OtherIbansInFile"/>.
    /// </summary>
    public async Task<ImportPreview> PreviewPdfAsync(string fileName, byte[] content, int accountId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var account = await uow.Accounts.FindAsync(accountId, ct) ?? throw new DomainException("Bitte ein Konto wählen.");
        var statement = pdfReader.Read(content) ?? throw new DomainException("Das PDF ist kein bekannter Kontoauszug.");
        var section = SelectSection(statement, account);

        var parsed = new ParsedStatement("PDF", new Dictionary<string, string>(), [], section.Rows, section.Iban);
        var preview = await BuildPreviewAsync(uow, fileName, null, account, parsed, null, ct);
        return preview with { OtherIbansInFile = statement.Accounts.Where(a => a != section).Select(a => a.Iban).OfType<string>().ToList() };
    }

    private static PdfStatementAccount SelectSection(PdfStatement statement, Account account)
    {
        if (statement.Accounts.FirstOrDefault(a => a.Iban is not null && a.Iban == account.Iban) is { } matching)
        {
            return matching;
        }
        if (statement.Accounts.Count == 1)
        {
            return statement.Accounts[0];
        }
        var ibans = string.Join(", ", statement.Accounts.Select(a => a.Iban is null ? "?" : Iban.Format(a.Iban)));
        throw new DomainException($"Der Auszug enthält mehrere Konten ({ibans}) – keines hat die IBAN des gewählten Kontos.");
    }

    private async Task<ImportPreview> BuildPreviewAsync(IUnitOfWork uow, string fileName, int? profileId, Account account,
        ParsedStatement statement, ImportMapping? mapping, CancellationToken ct)
    {
        var accountId = account.Id;
        var replacements = await LoadReplacementsAsync(uow, ct);
        var dates = statement.Rows.Where(r => r.BookingDate is not null).Select(r => r.BookingDate!.Value).ToList();
        var range = dates.Count == 0
            ? DateRange.All
            : new DateRange(dates.Min().AddDays(-TransferMatcher.MaxDaysApart), dates.Max().AddDays(TransferMatcher.MaxDaysApart));

        var accounts = await uow.Accounts.GetAllAsync(includeArchived: true, ct);
        var context = new ImportContext(
            account,
            await uow.Transactions.GetExistingBookingsAsync(accountId, ct),
            await uow.Rules.GetAllAsync(ct),
            await uow.Transactions.GetUnlinkedTransferCandidatesAsync(accountId, range, ct),
            accounts.ToDictionary(a => a.Id, a => a.Name))
        {
            Replacements = replacements,
            VocabularyTexts = statement.HasDamagedCharacters ? await uow.Transactions.GetAllTextsAsync(ct) : [],
            TransferSides = await uow.Transactions.GetUnimportedTransferSidesAsync(accountId,
                new DateRange(range.From?.AddDays(-CashBookingMatcher.MaxDaysApart), range.To?.AddDays(CashBookingMatcher.MaxDaysApart)), ct),
            DepotBookings = await uow.Transactions.GetUnimportedDepotBookingsAsync(accountId,
                new DateRange(range.From?.AddDays(-CashBookingMatcher.MaxDaysApart), range.To?.AddDays(CashBookingMatcher.MaxDaysApart)), ct),
            Suggester = CategorySuggester.FromHistory(await uow.Transactions.GetCategorizedBookingsAsync(ct)),
            PendingBookings = await uow.Transactions.GetPendingCandidatesAsync(accountId, ct),
            TargetDetector = new TransferTargetDetector(accounts),
        };
        return ImportPreviewBuilder.Build(fileName, profileId, statement, context, mapping);
    }

    private static async Task<List<Replacement>> LoadReplacementsAsync(IUnitOfWork uow, CancellationToken ct) =>
        (await uow.Imports.GetReplacementsAsync(ct)).Select(r => new Replacement(r.Search, r.Replacement)).ToList();

    public async Task<ImportResult> ImportAsync(ImportPreview preview, IReadOnlyCollection<ImportDecision> decisions, ImportOptions options,
        CancellationToken ct = default)
    {
        if (decisions.Count == 0)
        {
            throw new DomainException("Es ist keine Buchung zum Importieren ausgewählt.");
        }

        await using var uow = uowFactory.Create();
        var account = await uow.Accounts.FindAsync(preview.AccountId, ct) ?? throw new DomainException("Das Konto existiert nicht mehr.");
        var knownHashes = (await uow.Transactions.GetExistingBookingsAsync(account.Id, ct))
            .Where(e => e.ImportHash is not null).Select(e => e.ImportHash!).ToHashSet();
        var accountWasEmpty = knownHashes.Count == 0 && !await uow.Accounts.HasTransactionsAsync(account.Id, ct);

        var batch = new ImportBatch
        {
            AccountId = account.Id,
            ImportProfileId = preview.ProfileId,
            FileName = preview.FileName,
            ImportedAt = DateTime.Now,
        };
        uow.Imports.AddBatch(batch);

        // Mit dem Import gilt die verwendete Spaltenzuordnung für diese Kopfzeile als bestätigt.
        if (preview is { ProfileId: { } profileId, Mapping: { } mapping } && await uow.Imports.FindProfileAsync(profileId, ct) is { } profile)
        {
            ConfirmedMappings.Confirm(profile, mapping.Header, mapping.Columns);
        }

        if (options.ApplyOpeningBalance && preview.OpeningBalance is { } opening
            && (accountWasEmpty || opening.Date < account.OpeningDate))
        {
            batch.ApplyOpening(account, opening);
        }

        var imported = 0;
        var linked = 0;
        var importedRows = new HashSet<int>();
        var created = new List<Transaction>();
        var completedDepotBookings = new List<int>();
        var bookedPending = new List<int>();
        var createdCounterparts = new List<(Transaction Booking, string AccountName)>();
        var completedTransferSides = new List<int>();
        foreach (var decision in decisions.OrderBy(d => d.RowIndex))
        {
            var row = preview.Rows[decision.RowIndex];
            if (!row.CanImport || (row.LegacyHash is { } legacy && knownHashes.Contains(legacy)) || !knownHashes.Add(row.Hash))
            {
                continue;
            }

            importedRows.Add(row.Index);
            if (row.DepotBookingId is { } depotBookingId && await TryCompleteDepotBookingAsync(uow, depotBookingId, row, batch, ct))
            {
                completedDepotBookings.Add(depotBookingId);
                imported++;
                continue;
            }
            if (row.TransferSideId is { } sideId && await TryCompleteTransferSideAsync(uow, sideId, row, batch, ct))
            {
                completedTransferSides.Add(sideId);
                imported++;
                continue;
            }
            Transaction transaction;
            if (decision.BookPending && row.Pending is { } pending
                && await TryBookPendingAsync(uow, account.Id, pending.TransactionId, row, batch, ct) is { } booked)
            {
                bookedPending.Add(pending.TransactionId);
                transaction = booked;
            }
            else
            {
                transaction = CreateTransaction(account.Id, row, decision.CategoryId, batch);
                uow.Transactions.Add(transaction);
                created.Add(transaction);
            }
            imported++;

            if (!decision.LinkTransfer || transaction.Kind != TransactionKind.Regular)
            {
                continue;
            }
            if (row.Transfer is { } suggestion && await TryLinkAsync(uow, transaction, suggestion, ct))
            {
                linked++;
            }
            else if (row.Counterpart is { } target
                     && await TryCreateCounterpartAsync(uow, transaction, account, target, batch, ct) is { } counterpart)
            {
                createdCounterparts.Add((counterpart, target.AccountName));
                linked++;
            }
        }
        batch.RowCount = imported;

        BalanceCheckpoint? checkpoint = null;
        if (options.CreateCheckpoint && preview.ClosingBalance is { } closing && closing.Date >= account.OpeningDate)
        {
            checkpoint = new BalanceCheckpoint
            {
                AccountId = account.Id,
                Date = closing.Date,
                StatementBalance = closing.Balance,
                Source = CheckpointSource.Import,
                Note = $"Saldo aus {preview.FileName}",
                ImportBatch = batch,
            };
            uow.Checkpoints.Add(checkpoint);
        }

        await uow.SaveChangesAsync(ct);
        if (await PensionService.RefreshValuationsAsync(uow, createdCounterparts.Select(c => c.Booking.AccountId), ct))
        {
            await uow.SaveChangesAsync(ct);
        }
        var transactionIds = created.Concat(createdCounterparts.Select(c => c.Booking)).Select(t => t.Id).Concat(completedDepotBookings).Concat(completedTransferSides).Concat(bookedPending).ToList();
        var unusual = await FindUnusualAsync(uow, created, options.UnusualAmountThreshold, ct);
        var counterpartAccounts = createdCounterparts.Select(c => c.AccountName).Distinct().ToList();

        if (checkpoint is null)
        {
            return new ImportResult(batch.Id, imported, linked, null)
            {
                TransactionIds = transactionIds, Unusual = unusual, PendingBooked = bookedPending.Count,
                CounterpartsCreated = createdCounterparts.Count, CounterpartAccounts = counterpartAccounts,
                TransferSidesCompleted = completedTransferSides.Count,
            };
        }

        var entries = await uow.Accounts.GetBalanceEntriesAsync(account.Id, ct);
        var reconciliation = BalanceCalculator.Reconcile(account, entries, checkpoint);
        return new ImportResult(batch.Id, imported, linked, reconciliation)
        {
            TransactionIds = transactionIds,
            Unusual = unusual,
            PendingBooked = bookedPending.Count,
            CounterpartsCreated = createdCounterparts.Count,
            CounterpartAccounts = counterpartAccounts,
            TransferSidesCompleted = completedTransferSides.Count,
            Hints = reconciliation.IsBalanced
                ? []
                : ReconciliationDiagnosis.Analyze(reconciliation, preview, importedRows, account, entries,
                    await uow.Transactions.GetExistingBookingsAsync(account.Id, ct)),
        };
    }

    /// <summary>Prüft die neu angelegten Buchungen gegen alle übrigen; Umbuchungen sind keine regulären Buchungen und zählen nicht.</summary>
    private static async Task<IReadOnlyList<UnusualBooking>> FindUnusualAsync(IUnitOfWork uow, IReadOnlyCollection<Transaction> created,
        decimal threshold, CancellationToken ct)
    {
        var newIds = created.Select(t => t.Id).ToHashSet();
        var facts = await uow.Transactions.GetBookingFactsAsync(ct);
        return UnusualBookingDetector.Detect(facts.Where(f => newIds.Contains(f.TransactionId)), facts.Where(f => !newIds.Contains(f.TransactionId)), threshold);
    }

    public async Task<IReadOnlyList<ImportBatchSummary>> GetHistoryAsync(CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        return await uow.Imports.GetBatchesAsync(ct);
    }

    /// <summary>
    /// Entfernt alle Buchungen und Abgleiche eines Imports. Gegenbuchungen auf anderen Konten, die beim Import
    /// zu Umbuchungen verknüpft wurden, werden wieder zu normalen Buchungen. Vom Import gebuchte Vormerkungen werden
    /// wieder zu Vormerkungen im Stand vor dem Import. Eine Buchung, an der inzwischen ein Kassenbon hängt, wird ebenfalls zur
    /// Vormerkung statt gelöscht: Der Bon bleibt so bei einer Buchung, und der nächste Import des Auszugs bucht sie wieder.
    /// Berührte Vorsorgeverträge bekommen ihre Wertentwicklung neu berechnet.
    /// </summary>
    public async Task<ImportUndoResult> UndoAsync(int batchId, CancellationToken ct = default)
    {
        await using var uow = uowFactory.Create();
        var batch = await uow.Imports.FindBatchAsync(batchId, ct) ?? throw new DomainException("Der Import existiert nicht mehr.");
        var transactions = await uow.Imports.GetBatchTransactionsAsync(batchId, ct);
        var restorePoints = await uow.Imports.GetPendingRestorePointsAsync(batchId, ct);
        var rules = new CategoryRuleEngine(await uow.Rules.GetAllAsync(ct));

        var completedTransferSides = transactions.Where(t => !restorePoints.ContainsKey(t.Id) && WasCompletedBy(batch, t)).ToHashSet();
        var receiptsKept = 0;
        var affectedAccounts = transactions.Select(t => t.AccountId).ToHashSet();
        foreach (var transaction in transactions.Where(t => !completedTransferSides.Contains(t)))
        {
            if (await uow.Transactions.FindTransferByTransactionAsync(transaction.Id, ct) is not { } transfer)
            {
                continue;
            }
            var other = transfer.OutgoingTransactionId == transaction.Id ? transfer.IncomingTransaction! : transfer.OutgoingTransaction!;
            affectedAccounts.Add(other.AccountId);
            if (other.ImportBatchId != batchId)
            {
                other.Kind = TransactionKind.Regular;
                rules.TryCategorize(other);
            }
            uow.Transactions.RemoveTransfer(transfer);
        }

        foreach (var transaction in transactions)
        {
            if (restorePoints.TryGetValue(transaction.Id, out var snapshot))
            {
                transaction.RestorePending(snapshot);
                continue;
            }
            if (completedTransferSides.Contains(transaction) || await uow.Investments.FindByCashTransactionAsync(transaction.Id, ct) is not null)
            {
                DetachFromImport(transaction);
                continue;
            }
            if (await uow.Receipts.IsTransactionLinkedAsync(transaction.Id, ct))
            {
                DetachFromImport(transaction);
                transaction.MarkPending();
                receiptsKept++;
                continue;
            }
            uow.Transactions.Remove(transaction);
        }
        foreach (var checkpoint in await uow.Imports.GetBatchCheckpointsAsync(batchId, ct))
        {
            uow.Checkpoints.Remove(checkpoint);
        }
        await RestoreOpeningAsync(uow, batch, ct);
        uow.Imports.RemoveBatch(batch);
        await uow.SaveChangesAsync(ct);
        if (await PensionService.RefreshValuationsAsync(uow, affectedAccounts, ct))
        {
            await uow.SaveChangesAsync(ct);
        }
        var restored = transactions.Count(t => restorePoints.ContainsKey(t.Id));
        return new ImportUndoResult(transactions.Count - restored - completedTransferSides.Count - receiptsKept, restored, receiptsKept);
    }

    /// <summary>
    /// Umbuchungsseite, die schon vor dem Import bestand und von ihm nur die Bankdaten bekam – sie bleibt beim Rückgängigmachen
    /// samt Verknüpfung erhalten. Vom Import angelegte Gegenbuchungen sind jünger als der Import und werden entfernt.
    /// </summary>
    private static bool WasCompletedBy(ImportBatch batch, Transaction transaction) =>
        transaction.Kind == TransactionKind.Transfer && transaction.CreatedAt < batch.ImportedAt;

    /// <summary>
    /// Setzt einen vom Import übernommenen Anfangssaldo zurück – aber nur, wenn kein späterer Import
    /// den Anfang erneut geändert hat, sonst würde dessen Stand überschrieben.
    /// </summary>
    private static async Task RestoreOpeningAsync(IUnitOfWork uow, ImportBatch batch, CancellationToken ct)
    {
        if (batch.ChangedOpening && !await uow.Imports.HasLaterOpeningChangeAsync(batch, ct)
            && await uow.Accounts.FindAsync(batch.AccountId, ct) is { } account)
        {
            batch.RestoreOpening(account);
        }
    }

    /// <summary>
    /// Übernimmt Datum, Texte und Fingerabdruck der Bank in die Buchung einer Depot-Transaktion – die Buchung
    /// sieht danach aus wie importiert, bleibt aber mit der Depot-Transaktion verknüpft.
    /// </summary>
    private static async Task<bool> TryCompleteDepotBookingAsync(IUnitOfWork uow, int transactionId, ImportPreviewRow row,
        ImportBatch batch, CancellationToken ct)
    {
        var booking = await uow.Transactions.FindAsync(transactionId, ct);
        if (booking is null || booking.ImportHash is not null || booking.Amount != row.Amount)
        {
            return false;
        }
        CopyBankData(booking, row, batch);
        return true;
    }

    private static void CopyBankData(Transaction booking, ImportPreviewRow row, ImportBatch batch)
    {
        booking.BookingDate = row.BookingDate;
        booking.ValueDate = row.ValueDate;
        booking.Counterparty = row.Counterparty;
        booking.Purpose = row.Purpose;
        booking.BookingText = row.BookingText;
        booking.CounterpartyIban = row.CounterpartyIban;
        booking.Notes ??= row.Notes;
        booking.ImportHash = row.Hash;
        booking.ImportBatch = batch;
    }

    /// <summary>
    /// Übernimmt Datum, Texte und Fingerabdruck der Bank in eine vorhandene Umbuchungsseite ohne Bankdaten; die Verknüpfung bleibt.
    /// Wurde sie inzwischen geändert oder gelöscht, wird die Zeile eine neue Buchung (<c>false</c>).
    /// </summary>
    private static async Task<bool> TryCompleteTransferSideAsync(IUnitOfWork uow, int transactionId, ImportPreviewRow row,
        ImportBatch batch, CancellationToken ct)
    {
        var side = await uow.Transactions.FindAsync(transactionId, ct);
        if (side is not { Kind: TransactionKind.Transfer, ImportHash: null } || side.Amount != row.Amount)
        {
            return false;
        }
        CopyBankData(side, row, batch);
        return true;
    }

    /// <summary>
    /// Bucht die Vormerkung mit den Bankdaten der Zeile und merkt sich ihren alten Stand für „Import rückgängig“.
    /// Wurde sie inzwischen gelöscht, wird die Zeile eine neue Buchung (<c>null</c>); wurde sie anderweitig gebucht,
    /// bricht der Import ab, statt eine Dublette anzulegen.
    /// </summary>
    private static async Task<Transaction?> TryBookPendingAsync(IUnitOfWork uow, int accountId, int transactionId, ImportPreviewRow row,
        ImportBatch batch, CancellationToken ct)
    {
        var pending = await uow.Transactions.FindAsync(transactionId, ct);
        if (pending is null)
        {
            return null;
        }
        if (!pending.IsPending || pending.AccountId != accountId)
        {
            throw new DomainException("Eine Vormerkung wurde inzwischen geändert – bitte die Datei erneut einlesen.");
        }

        var snapshot = pending.MarkBooked(new BankBooking(row.BookingDate, row.ValueDate, row.Amount, row.Counterparty, row.CounterpartyIban,
            row.Purpose, row.BookingText, row.Hash, batch));
        uow.Imports.AddPendingRestorePoint(new PendingRestorePoint { TransactionId = pending.Id, ImportBatch = batch, Snapshot = snapshot });
        return pending;
    }

    /// <summary>Beim Rückgängigmachen eines Imports bleiben Buchungen von Depot-Transaktionen erhalten, nur ohne Bankbezug.</summary>
    private static void DetachFromImport(Transaction transaction)
    {
        transaction.ImportHash = null;
        transaction.ImportBatch = null;
        transaction.ImportBatchId = null;
    }

    private static Transaction CreateTransaction(int accountId, ImportPreviewRow row, int? categoryId, ImportBatch batch)
    {
        var transaction = Transaction.Create(accountId, row.BookingDate, row.Amount, row.Counterparty, row.Purpose, categoryId);
        transaction.ValueDate = row.ValueDate;
        transaction.BookingText = row.BookingText;
        transaction.CounterpartyIban = row.CounterpartyIban;
        transaction.Notes = row.Notes;
        transaction.ImportHash = row.Hash;
        transaction.ImportBatch = batch;
        return transaction;
    }

    /// <summary>
    /// Legt zur importierten Buchung die fehlende Gegenbuchung auf dem per IBAN erkannten eigenen Konto an. Sie gehört zum
    /// Import (ohne Fingerabdruck – sie stammt aus keiner Datei), damit <see cref="UndoAsync"/> sie mit entfernt.
    /// </summary>
    private static async Task<Transaction?> TryCreateCounterpartAsync(IUnitOfWork uow, Transaction transaction, Account account,
        CounterpartSuggestion suggestion, ImportBatch batch, CancellationToken ct)
    {
        if (suggestion.AccountId == account.Id || transaction.Amount == 0
            || await uow.Accounts.FindAsync(suggestion.AccountId, ct) is not { } target)
        {
            return null;
        }

        var transfer = Transfer.CreateCounterpart(transaction, account, target);
        var counterpart = transfer.OutgoingTransaction == transaction ? transfer.IncomingTransaction! : transfer.OutgoingTransaction!;
        counterpart.ImportBatch = batch;
        uow.Transactions.AddTransfer(transfer);
        return counterpart;
    }

    private static async Task<bool> TryLinkAsync(IUnitOfWork uow, Transaction transaction, TransferSuggestion suggestion, CancellationToken ct)
    {
        var counterpart = await uow.Transactions.FindAsync(suggestion.TransactionId, ct);
        if (counterpart is null || counterpart.Amount != -transaction.Amount
            || await uow.Transactions.FindTransferByTransactionAsync(counterpart.Id, ct) is not null)
        {
            return false;
        }

        var transfer = transaction.Amount < 0 ? Transfer.Link(transaction, counterpart) : Transfer.Link(counterpart, transaction);
        uow.Transactions.AddTransfer(transfer);
        return true;
    }
}
