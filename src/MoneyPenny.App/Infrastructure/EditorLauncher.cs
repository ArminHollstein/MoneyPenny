using Microsoft.Extensions.DependencyInjection;
using MoneyPenny.App.ViewModels.Editors;
using MoneyPenny.Application.Abstractions;
using MoneyPenny.Application.Categories;
using MoneyPenny.Application.Importing;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Application.Receipts;
using MoneyPenny.Application.Transactions;
using MoneyPenny.Domain.Banking;
using MoneyPenny.Domain.Importing;
using MoneyPenny.Domain.Rules;

namespace MoneyPenny.App.Infrastructure;

/// <summary>Factory für die Bearbeitungsdialoge: erzeugt, initialisiert und zeigt das passende Editor-ViewModel.</summary>
public sealed class EditorLauncher(IServiceProvider services, DialogService dialogs, TransactionService transactions, TextRepairService repair,
    OpeningDateGuard openingDates)
{
    /// <summary>Korrigiert beschädigte Wörter einer Importdatei; die Korrekturen werden gemerkt und in der Vorschau angewandt.</summary>
    public bool RepairUmlautsForImport(IReadOnlyList<DamagedWord> words)
    {
        var editor = Create<UmlautRepairViewModel>();
        editor.Initialize(words,
            "Diese Wörter enthalten beschädigte Umlaute. Lege die richtige Schreibweise fest – sie wird gemerkt und " +
            "auch bei künftigen Importen automatisch angewandt.",
            showRememberOption: false,
            async (replacements, _) =>
            {
                await repair.RememberAsync(replacements);
                return $"{replacements.Count} Korrektur(en) gemerkt.";
            });
        return dialogs.ShowEditor(editor);
    }

    /// <summary>Korrigiert beschädigte Wörter in allen vorhandenen Buchungen. Liefert die Erfolgsmeldung oder null.</summary>
    public async Task<string?> RepairUmlautsInTransactionsAsync()
    {
        var words = await repair.FindDamagedWordsAsync();
        if (words.Count == 0)
        {
            return "Keine Buchung enthält beschädigte Umlaute.";
        }

        var editor = Create<UmlautRepairViewModel>();
        editor.Initialize(words,
            $"{words.Sum(w => w.Count)} Stellen in deinen Buchungen enthalten beschädigte Umlaute (�). " +
            "Lege die richtige Schreibweise fest – die Korrekturen werden in allen Buchungen ersetzt.",
            showRememberOption: true,
            async (replacements, remember) =>
            {
                var changed = await repair.RepairTransactionsAsync(replacements, remember);
                return $"{changed} Buchung(en) korrigiert.";
            });
        return dialogs.ShowEditor(editor) ? editor.ResultMessage : null;
    }

    /// <summary>Suchen und Ersetzen; liefert die Zahl geänderter Buchungen oder null bei Abbruch.</summary>
    public int? SearchAndReplace(IReadOnlyCollection<int> filteredIds, string? initialSearch)
    {
        var editor = Create<TextReplaceViewModel>();
        editor.Initialize(filteredIds, initialSearch);
        return dialogs.ShowEditor(editor) ? editor.Changed : null;
    }

    public async Task<bool> NewTransactionAsync(int? defaultAccountId = null)
    {
        var editor = Create<TransactionEditorViewModel>();
        await editor.InitializeAsync(null, defaultAccountId);
        return await ShowTransactionEditorAsync(editor);
    }

    /// <summary>Öffnet je nach Art der Buchung den Buchungs-, Umbuchungs- oder Depot-Transaktionsdialog.</summary>
    public async Task<bool> EditTransactionAsync(int transactionId)
    {
        var details = await transactions.GetAsync(transactionId);
        if (details is null)
        {
            return false;
        }
        if (details.SecurityTransactionId is { } securityTransactionId)
        {
            return await EditSecurityTransactionAsync(securityTransactionId);
        }
        if (details.Transfer is { } transfer)
        {
            return await EditTransferAsync(transfer);
        }

        var editor = Create<TransactionEditorViewModel>();
        await editor.InitializeAsync(transactionId, null);
        return await ShowTransactionEditorAsync(editor);
    }

    private async Task<bool> ShowTransactionEditorAsync(TransactionEditorViewModel editor)
    {
        if (!dialogs.ShowEditor(editor))
        {
            return false;
        }
        if (editor.SavedTransactionId is { } id)
        {
            await openingDates.CheckAsync([id]);
        }
        return true;
    }

    public async Task<bool> NewTransferAsync(int? fromAccountId = null) => await EditTransferAsync(null, fromAccountId);

    public async Task<bool> EditAccountAsync(int? accountId)
    {
        var editor = Create<AccountEditorViewModel>();
        await editor.InitializeAsync(accountId);
        return dialogs.ShowEditor(editor);
    }

    public async Task<ReconciliationResult?> ReconcileAsync(int accountId, string accountName, decimal balance)
    {
        var editor = Create<CheckpointEditorViewModel>();
        await editor.InitializeAsync(accountId, accountName, balance);
        return dialogs.ShowEditor(editor) ? editor.Result : null;
    }

    /// <summary>Standmitteilung eines Vorsorgevertrags erfassen. Liefert die Wertentwicklung, <c>null</c> bei Abbruch.</summary>
    public async Task<decimal?> RecordPensionStatementAsync(int accountId, string accountName, decimal value)
    {
        var editor = Create<PensionStatementEditorViewModel>();
        await editor.InitializeAsync(accountId, accountName, value);
        return dialogs.ShowEditor(editor) ? editor.Valuation : null;
    }

    public bool EditBank(Bank? bank)
    {
        var editor = Create<BankEditorViewModel>();
        editor.Initialize(bank);
        return dialogs.ShowEditor(editor);
    }

    /// <summary>Regel anlegen oder bearbeiten; sie wird beim Speichern auf unkategorisierte Buchungen angewendet. Liefert die Kategorie der Regel und die IDs dieser Buchungen, <c>null</c> bei Abbruch.</summary>
    public async Task<RuleEditResult?> EditRuleAsync(CategoryRule? rule, RuleTemplate? template = null)
    {
        var editor = Create<RuleEditorViewModel>();
        await editor.InitializeAsync(rule, template);
        return dialogs.ShowEditor(editor) ? editor.Result : null;
    }

    /// <summary>Website eines Empfängers hinterlegen, ändern oder entfernen.</summary>
    public async Task<bool> EditCounterpartyLinkAsync(string counterparty)
    {
        var editor = Create<CounterpartyLinkEditorViewModel>();
        await editor.InitializeAsync(counterparty);
        return dialogs.ShowEditor(editor);
    }

    public async Task<bool> DeleteUsedCategoryAsync(int categoryId, CategoryUsage usage)
    {
        var editor = Create<CategoryDeleteViewModel>();
        await editor.InitializeAsync(categoryId, usage);
        return dialogs.ShowEditor(editor);
    }

    /// <summary>Bietet die unbenutzten Kategorien zum Entfernen an; liefert die Anzahl entfernter Kategorien oder <c>null</c> bei Abbruch.</summary>
    public int? RemoveUnusedCategories(IReadOnlyList<UnusedCategory> unused)
    {
        var editor = Create<CategoryCleanupViewModel>();
        editor.Initialize(unused);
        return dialogs.ShowEditor(editor) ? editor.DeletedCount : null;
    }

    /// <summary>Öffnet den Profil-Editor; mit <paramref name="sample"/> werden die Spalten aus der Datei angeboten. Liefert die Id des gespeicherten Profils.</summary>
    public Task<int?> EditImportProfileAsync(ImportProfile? profile, byte[]? sample)
    {
        var editor = Create<ImportProfileEditorViewModel>();
        editor.Initialize(profile, sample);
        return Task.FromResult(dialogs.ShowEditor(editor) ? editor.SavedId : null);
    }

    public async Task<bool> EditDepotAsync(int? depotId)
    {
        var editor = Create<DepotEditorViewModel>();
        await editor.InitializeAsync(depotId);
        return dialogs.ShowEditor(editor);
    }

    /// <summary>Wertpapier anlegen oder bearbeiten; liefert die Id des gespeicherten Wertpapiers.</summary>
    public async Task<int?> EditSecurityAsync(int? securityId)
    {
        var editor = Create<SecurityEditorViewModel>();
        await editor.InitializeAsync(securityId);
        return dialogs.ShowEditor(editor) ? editor.SavedId : null;
    }

    public async Task<bool> EditSecurityTransactionAsync(int? transactionId, SecurityTransactionDraft? template = null, int? depotId = null)
    {
        var editor = ActivatorUtilities.CreateInstance<SecurityTransactionEditorViewModel>(services,
            (Func<Task<int?>>)(() => EditSecurityAsync(null)));
        await editor.InitializeAsync(transactionId, template, depotId);
        return dialogs.ShowEditor(editor);
    }

    public async Task<bool> EditPriceAsync(int securityId)
    {
        var editor = Create<PriceEditorViewModel>();
        await editor.InitializeAsync(securityId);
        return dialogs.ShowEditor(editor);
    }

    public async Task<bool> EditSavingsPlanAsync(int depotId, SavingsPlanView? plan)
    {
        var editor = Create<SavingsPlanEditorViewModel>();
        await editor.InitializeAsync(depotId, plan);
        return dialogs.ShowEditor(editor);
    }

    /// <summary>Kategorie aus einer Auswahlliste heraus anlegen; liefert sie als Auswahleintrag oder <c>null</c> bei Abbruch.</summary>
    public async Task<CategoryOption?> CreateCategoryAsync(string name, CategoryOption? parent)
    {
        var editor = Create<CategoryQuickCreateViewModel>();
        await editor.InitializeAsync(name, parent);
        return dialogs.ShowEditor(editor) ? editor.Created : null;
    }

    /// <summary>Eine Kategorie für mehrere Buchungen; liefert geänderte und übersprungene Buchungen samt Kategorie oder <c>null</c> bei Abbruch.</summary>
    public async Task<(CategoryAssignmentResult Result, CategoryOption Category)?> AssignCategoryAsync(IReadOnlyCollection<int> transactionIds)
    {
        var editor = Create<CategoryAssignViewModel>();
        await editor.InitializeAsync(transactionIds);
        return dialogs.ShowEditor(editor) ? (editor.Result!, editor.SelectedCategory!) : null;
    }

    /// <summary>Kategorie, Tags und Notiz für mehrere Buchungen; liefert Ergebnis und Änderung oder <c>null</c> bei Abbruch.</summary>
    public async Task<(TransactionBulkResult Result, TransactionBulkChange Change)?> EditTransactionsAsync(IReadOnlyCollection<int> transactionIds)
    {
        var editor = Create<TransactionBulkEditorViewModel>();
        await editor.InitializeAsync(transactionIds);
        return dialogs.ShowEditor(editor) ? (editor.Result!, editor.AppliedChange!) : null;
    }

    /// <summary>Liest PDF-Belege ein und zeigt die Importvorschau; liefert das Ergebnis oder <c>null</c> bei Abbruch.</summary>
    public async Task<(string Message, bool HasErrors)?> ImportSecurityDocumentsAsync(IEnumerable<string> paths, int? depotId)
    {
        var files = new List<DocumentFile>();
        foreach (var path in paths)
        {
            files.Add(new DocumentFile(System.IO.Path.GetFileName(path), await System.IO.File.ReadAllBytesAsync(path)));
        }
        var editor = Create<SecurityDocumentImportViewModel>();
        await editor.InitializeAsync(files, depotId);
        return dialogs.ShowEditor(editor) ? (editor.ResultMessage ?? "", editor.HasErrors) : null;
    }

    /// <summary>Kassenbon lesen, prüfen und übernehmen – oder (aus dem Bon-Ordner) als „kein Kassenbon“ ignorieren.</summary>
    public async Task<Receipts.ReceiptScanResult> ScanReceiptAsync(string path, bool allowIgnore = false)
    {
        var editor = Create<ReceiptEditorViewModel>();
        editor.AllowIgnore = allowIgnore;
        await editor.InitializeAsync(System.IO.Path.GetFileName(path), await System.IO.File.ReadAllBytesAsync(path));
        if (!dialogs.ShowEditor(editor))
        {
            return new Receipts.ReceiptScanResult(Receipts.ReceiptScanOutcome.Cancelled, "", null);
        }
        return new Receipts.ReceiptScanResult(editor.IsIgnored ? Receipts.ReceiptScanOutcome.Ignored : Receipts.ReceiptScanOutcome.Saved,
            editor.ResultMessage ?? "", editor.Result?.TransactionId);
    }

    /// <summary>Gespeicherten Kassenbon öffnen und ändern; <c>true</c>, wenn gespeichert (die verknüpfte Buchung ist dann neu aufgeteilt).</summary>
    public async Task<bool> EditReceiptAsync(int receiptId)
    {
        var editor = Create<ReceiptEditorViewModel>();
        await editor.InitializeForEditAsync(receiptId);
        if (!dialogs.ShowEditor(editor))
        {
            return false;
        }
        if (editor is { Relinked: true, ResultMessage: { } message })
        {
            dialogs.ShowSuccess(message);
        }
        return true;
    }

    /// <summary>
    /// Kassenbon-Format anlegen oder bearbeiten; ein mitgeliefertes wird als eigene Kopie gespeichert. Liefert die Id des
    /// gespeicherten Formats oder <c>null</c> bei Abbruch.
    /// </summary>
    public int? EditReceiptProfile(Domain.Receipts.ReceiptProfile? profile, Application.Receipts.ReceiptProfileInput? template = null)
    {
        var editor = Create<ReceiptProfileEditorViewModel>();
        editor.Initialize(profile, template);
        return dialogs.ShowEditor(editor) ? editor.SavedId : null;
    }

    /// <summary>Artikel bearbeiten oder zusammenführen; liefert die Erfolgsmeldung oder <c>null</c> bei Abbruch.</summary>
    public async Task<string?> EditArticleAsync(Application.Receipts.ArticleOverview article, IReadOnlyList<Application.Receipts.ArticleOverview> all)
    {
        var editor = Create<ArticleEditorViewModel>();
        await editor.InitializeAsync(article, all);
        return dialogs.ShowEditor(editor) ? editor.ResultMessage : null;
    }

    /// <summary>
    /// Eine Kategorie für mehrere Artikel; liefert die gewählte Kategorie und die neu aufgeteilten Buchungen oder <c>null</c> bei
    /// Abbruch.
    /// </summary>
    public async Task<(CategoryOption Category, IReadOnlyList<int> ResplitIds)?> AssignArticleCategoryAsync(
        IReadOnlyList<Application.Receipts.ArticleOverview> articles)
    {
        var editor = Create<ArticleCategoryAssignViewModel>();
        await editor.InitializeAsync(articles);
        return dialogs.ShowEditor(editor) ? (editor.SelectedCategory!, editor.ResplitIds) : null;
    }

    /// <summary>
    /// Mehrere Artikel zu einem zusammenführen; liefert den Namen des Ziels und die neu aufgeteilten Buchungen oder <c>null</c> bei
    /// Abbruch.
    /// </summary>
    public async Task<(string TargetName, IReadOnlyList<int> ResplitIds)?> MergeArticlesAsync(IReadOnlyList<ViewModels.ArticleRow> rows)
    {
        var editor = Create<ArticleMergeViewModel>();
        await editor.InitializeAsync(rows);
        return dialogs.ShowEditor(editor) ? (editor.ResultName!, editor.ResplitIds) : null;
    }

    /// <summary>
    /// Mögliche Doppelte zum Zusammenführen oder Verwerfen; liefert den Dialog mit dem Ergebnis (zusammengeführt, neu aufgeteilt,
    /// geändert) – er schließt immer mit „Schließen“.
    /// </summary>
    public ArticleDuplicatesViewModel ShowPossibleDuplicates(IReadOnlyList<PossibleDuplicate> duplicates, IReadOnlyList<ViewModels.ArticleRow> rows)
    {
        var editor = Create<ArticleDuplicatesViewModel>();
        editor.Initialize(duplicates, rows);
        dialogs.ShowEditor(editor);
        return editor;
    }

    /// <summary>Bonbild groß ansehen (mit Zoom).</summary>
    public void ShowReceiptImage(System.Windows.Media.ImageSource image, string? caption)
    {
        var viewer = Create<ReceiptImageViewModel>();
        viewer.Initialize(image, caption);
        dialogs.ShowEditor(viewer);
    }

    /// <summary>Budget anlegen oder bearbeiten; neue Budgets beginnen im angezeigten Monat.</summary>
    public async Task<bool> EditBudgetAsync(int? budgetId, DateOnly month)
    {
        var editor = Create<BudgetEditorViewModel>();
        await editor.InitializeAsync(budgetId, month);
        return dialogs.ShowEditor(editor);
    }

    private async Task<bool> EditTransferAsync(TransferDraft? existing, int? fromAccountId = null)
    {
        var editor = Create<TransferEditorViewModel>();
        await editor.InitializeAsync(existing, fromAccountId);
        if (!dialogs.ShowEditor(editor))
        {
            return false;
        }
        await openingDates.CheckAsync(editor.SavedTransactionIds);
        return true;
    }

    /// <summary>Offenen Sparplan-Termin zuordnen oder als nicht ausgeführt markieren.</summary>
    /// <returns><c>Saved</c>: geändert; <c>ImportRequested</c>: Nutzer möchte die fehlende Abrechnung importieren.</returns>
    public async Task<(bool Saved, bool ImportRequested)> ResolveSavingsPlanExecutionAsync(SavingsPlanView plan, DateOnly due)
    {
        var editor = Create<SavingsPlanExecutionViewModel>();
        await editor.InitializeAsync(plan, due);
        var saved = dialogs.ShowEditor(editor);
        return (saved, editor.ImportRequested);
    }

    /// <summary>Nicht erkannte Umbuchungen im Zeitraum bestätigen; liefert Erfolgsmeldung und verknüpfte Buchungen, <c>null</c> bei Abbruch.</summary>
    public async Task<(string Message, IReadOnlyList<int> Ids)?> FindTransfersAsync(Domain.Common.DateRange range)
    {
        var editor = Create<TransferFinderViewModel>();
        await editor.InitializeAsync(range);
        return dialogs.ShowEditor(editor) ? (editor.ResultMessage ?? "", editor.LinkedIds) : null;
    }

    /// <summary>Backup einspielen; <c>true</c>, wenn die Datenbank ersetzt wurde (dann neu starten).</summary>
    public bool RestoreBackup() => dialogs.ShowEditor(Create<RestoreBackupViewModel>());

    /// <summary>Windows Hello einrichten (Passwort bestätigen, dann Hello-Dialog); <c>true</c>, wenn eingerichtet.</summary>
    public bool SetUpWindowsHello() => dialogs.ShowEditor(Create<HelloSetupViewModel>());

    private T Create<T>() where T : EditorViewModel => services.GetRequiredService<T>();
}
