using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using Microsoft.Extensions.Logging;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Investments;
using MoneyPenny.Application.Investments.Documents;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Vorschau und Import von PDF-Belegen ins Depot: Transaktionen auswählen, Bestand laut Depotauszug prüfen,
/// Kurse übernehmen. Das Ergebnis steht danach in <see cref="ResultMessage"/>.
/// </summary>
public sealed partial class SecurityDocumentImportViewModel(SecurityDocumentImportService import, DepotService depots,
    ILogger<SecurityDocumentImportViewModel> log) : EditorViewModel
{
    private IReadOnlyList<DocumentFile> _files = [];
    private DocumentImportPreview? _preview;

    public override string Title => "Belege importieren";
    public override string SaveButtonText => "_Importieren";
    public override double DialogWidth => 1000;

    public List<Option<int>> Depots { get; } = [];
    public ObservableCollection<DocumentRow> Documents { get; } = [];
    public ObservableCollection<DocumentTransactionRow> Transactions { get; } = [];
    public ObservableCollection<HoldingRow> Holdings { get; } = [];

    [ObservableProperty]
    public partial Option<int>? SelectedDepot { get; set; }

    [ObservableProperty]
    public partial bool ImportPrices { get; set; } = true;

    [ObservableProperty]
    public partial string SummaryText { get; set; } = "";

    public bool HasHoldings => Holdings.Count > 0;

    public string? ResultMessage { get; private set; }
    public bool HasErrors { get; private set; }

    public async Task InitializeAsync(IReadOnlyList<DocumentFile> files, int? preferredDepotId)
    {
        _files = files;
        Depots.AddRange((await depots.GetAllAsync()).Select(d => new Option<int>(d.Id, d.Name)));
        var suggested = await import.SuggestDepotAsync(files) ?? preferredDepotId;
        SelectedDepot = Depots.FirstOrDefault(d => d.Value == suggested) ?? Depots.FirstOrDefault();
    }

    partial void OnSelectedDepotChanged(Option<int>? value)
    {
        if (value is not null)
        {
            _ = LoadPreviewAsync(value.Value);
        }
    }

    private async Task LoadPreviewAsync(int depotId)
    {
        ErrorMessage = null;
        try
        {
            _preview = await import.PreviewAsync(depotId, _files);
        }
        catch (DomainException e)
        {
            ErrorMessage = e.Message;
            return;
        }

        LogPreview(_preview);
        Documents.ReplaceWith(_preview.Documents.Select(d => new DocumentRow(d)));
        Transactions.ReplaceWith(_preview.Transactions.Select(t => new DocumentTransactionRow(t, UpdateSummary)));
        Holdings.ReplaceWith(_preview.Holdings.Select(h => new HoldingRow(h)));
        OnPropertyChanged(nameof(HasHoldings));
        UpdateSummary();
    }

    private void LogPreview(DocumentImportPreview preview)
    {
        foreach (var document in preview.Documents)
        {
            log.LogInformation("Beleg {File}: {Kind} „{Title}“ vom {Date}", document.FileName, document.Kind, document.Title, document.Date);
            foreach (var warning in document.Warnings)
            {
                log.LogWarning("Beleg {File}: {Warning}", document.FileName, warning);
            }
        }
        foreach (var t in preview.Transactions)
        {
            log.LogInformation("Beleg {File}: {Type} {Isin} am {Date} · {Status} · Geldfluss {Cash} · Bankbuchung {Match}",
                t.FileName, t.Data.Type, t.Data.Security.Isin, t.Data.Date, t.Status, t.CashAmount, t.CashMatch?.BookingDate.ToString() ?? "keine");
        }
    }

    private void UpdateSummary()
    {
        var selected = Transactions.Count(t => t.IsSelected);
        var duplicates = Transactions.Count(t => !t.CanImport);
        var deviations = Holdings.Count(h => !h.Matches);
        SummaryText = string.Join(" · ", new[]
        {
            $"{Documents.Count} Beleg(e)",
            $"{selected} von {Transactions.Count} Transaktion(en) ausgewählt",
            duplicates > 0 ? $"{duplicates} schon erfasst" : null,
            Holdings.Count > 0 ? $"{Holdings.Count} Position(en) laut Depotauszug, {deviations} mit Abweichung" : null,
        }.OfType<string>());
    }

    protected override async Task SaveCoreAsync()
    {
        if (_preview is null)
        {
            throw new DomainException("Die Belege konnten nicht gelesen werden.");
        }
        var keys = Transactions.Where(t => t.IsSelected).Select(t => t.Preview.Key).ToList();
        var withPrices = ImportPrices && _preview.Holdings.Any(h => h.CanImportPrice);
        if (keys.Count == 0 && !withPrices)
        {
            throw new DomainException("Es ist nichts zum Importieren ausgewählt.");
        }

        var result = await import.ImportAsync(_preview, keys, withPrices);
        log.LogInformation("Beleg-Import Depot {Depot}: {Imported} importiert, {Linked} verknüpft, {Securities} Wertpapier(e) angelegt, {Prices} Kurs(e)",
            _preview.DepotId, result.Imported, result.Linked, result.SecuritiesCreated, result.PricesSaved);
        foreach (var error in result.Errors)
        {
            log.LogWarning("Beleg-Import nicht übernommen: {Error}", error);
        }
        HasErrors = result.Errors.Count > 0;
        ResultMessage = string.Join(" ", new[]
        {
            $"{result.Imported} Transaktion(en) importiert",
            result.Linked > 0 ? $"({result.Linked} mit vorhandener Bankbuchung verknüpft)" : null,
            result.SecuritiesCreated > 0 ? $"· {result.SecuritiesCreated} Wertpapier(e) angelegt" : null,
            result.PricesSaved > 0 ? $"· {result.PricesSaved} Kurs(e) übernommen" : null,
            HasErrors ? $"· nicht übernommen: {string.Join("; ", result.Errors)}" : null,
        }.OfType<string>()) + ".";
    }
}
