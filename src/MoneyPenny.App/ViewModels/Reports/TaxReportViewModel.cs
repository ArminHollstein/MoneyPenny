using System.Collections.ObjectModel;
using System.IO;
using System.Text;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Categories;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

public sealed record TaxCategoryRow(TaxCategoryTotal Total)
{
    public string Path => Total.Path;
    public string Color => Total.Color;
    public decimal Amount => Total.Amount;
    public string KindText => Total.Direction == CategoryDirection.Income ? "Einnahme" : "Ausgabe";
}

public sealed record TaxAmountRow(string Label, decimal Amount, string? Hint = null, bool IsTotal = false);

public sealed record TaxExemptionRow(string BankName, decimal Amount, decimal Used, decimal Remaining)
{
    public string Text => $"{MoneyFormat.Format(Used)} von {MoneyFormat.Format(Amount)} verbraucht, {MoneyFormat.Format(Remaining)} verbleiben";
}

public sealed record PreciousMetalSaleRow(PreciousMetalSaleView View)
{
    public string Title => $"{View.Sale.Sale.Date:dd.MM.yyyy}  ·  {View.SecurityName}  ·  {View.DepotName}";

    public string Details => View.Sale.IsTaxFree
        ? "nach mehr als einem Jahr Haltedauer steuerfrei"
        : $"{View.Sale.TaxableQuantity:0.####} Stück innerhalb der Haltefrist verkauft";

    public decimal TaxableGain => View.Sale.TaxableGain;
}

/// <summary>Steuer-Jahresübersicht: steuerrelevante Kategorien, Kapitalerträge, Freistellungsauftrag, Edelmetall-Verkäufe.</summary>
public sealed partial class TaxReportViewModel(TaxYearReportService taxReports, CashflowReportService cashflow, AppNavigator navigator, DialogService dialogs)
    : PageViewModel(dialogs)
{
    private TaxYearReport? _report;
    private bool _loadingYears;

    /// <summary>Kalenderjahre von der ersten Buchung bis heute, neuestes zuerst – unabhängig vom Zeitraum oben.</summary>
    public ObservableCollection<int> Years { get; } = [];

    public ObservableCollection<TaxCategoryRow> Categories { get; } = [];
    public ObservableCollection<TaxAmountRow> CapitalIncome { get; } = [];
    public ObservableCollection<TaxExemptionRow> Exemptions { get; } = [];
    public ObservableCollection<PreciousMetalSaleRow> MetalSales { get; } = [];

    [ObservableProperty]
    public partial int SelectedYear { get; set; }

    [ObservableProperty]
    public partial bool HasInterest { get; set; }

    [ObservableProperty]
    public partial string? MetalSummary { get; set; }

    public bool HasReport => _report is not null;

    partial void OnSelectedYearChanged(int value)
    {
        if (!_loadingYears && value != 0)
        {
            _ = RunAsync(LoadReportAsync);
        }
    }

    protected override async Task LoadAsync()
    {
        var thisYear = DateConversions.Today.Year;
        var first = await cashflow.GetFirstBookingDateAsync() is { } date ? Math.Min(date.Year, thisYear) : thisYear;
        var keep = SelectedYear == 0 ? thisYear : SelectedYear;

        _loadingYears = true;
        try
        {
            Years.ReplaceWith(Enumerable.Range(first, thisYear - first + 1).Reverse());
            SelectedYear = Years.Contains(keep) ? keep : thisYear;
        }
        finally
        {
            _loadingYears = false;
        }
        await LoadReportAsync();
    }

    private async Task LoadReportAsync()
    {
        _report = await taxReports.GetAsync(SelectedYear);
        var income = _report.CapitalIncome;

        Categories.ReplaceWith(_report.Categories.Select(c => new TaxCategoryRow(c)));
        CapitalIncome.ReplaceWith(
        [
            new TaxAmountRow("Dividenden und Ausschüttungen (brutto)", income.Dividends),
            new TaxAmountRow("Zinsen", income.Interest, "Kontobuchungen der Kategorie „Zinsen“"),
            new TaxAmountRow("Veräußerungsgewinne", income.RealizedGains, "nach Durchschnittseinstand – die Bank rechnet nach FIFO, ihre Zahl kann abweichen"),
            new TaxAmountRow("Vorabpauschale", income.AdvanceLumpSum),
            new TaxAmountRow("Summe der Kapitalerträge", income.Total, IsTotal: true),
            new TaxAmountRow("Einbehaltene Steuern", income.TaxesPaid, "abzüglich Erstattungen"),
        ]);
        HasInterest = _report.InterestCategoryId is not null && income.Interest != 0;
        Exemptions.ReplaceWith(_report.Exemptions.Select(e => new TaxExemptionRow(e.BankName, e.Amount, e.Used, e.Remaining)));
        MetalSales.ReplaceWith(_report.PreciousMetalSales.Select(s => new PreciousMetalSaleRow(s)));
        MetalSummary = _report.PreciousMetalSales.Count == 0
            ? null
            : $"Steuerpflichtiger Gewinn aus Edelmetall-Verkäufen: {MoneyFormat.Format(_report.PreciousMetalTaxableGain)}";
        OnPropertyChanged(nameof(HasReport));
    }

    /// <summary>Die Buchungen hinter einer Kategoriesumme.</summary>
    [RelayCommand]
    private Task ShowTransactionsAsync(TaxCategoryRow row) =>
        navigator.ShowTransactionIdsAsync(row.Total.TransactionIds, $"{row.Path} im Steuerjahr {SelectedYear}");

    [RelayCommand]
    private void ShowInterest()
    {
        if (_report?.InterestCategoryId is { } id)
        {
            navigator.ShowCategoryTransactions(id, new DateOnly(SelectedYear, 1, 1), new DateOnly(SelectedYear, 12, 31), null);
        }
    }

    [RelayCommand]
    private void ExportCsv()
    {
        if (_report is null)
        {
            return;
        }
        var target = Dialogs.AskSaveFile("Steuer-Jahresübersicht speichern", $"MoneyPenny-Steuern-{_report.Year}.csv", "CSV-Datei (*.csv)|*.csv", null);
        if (target is null)
        {
            return;
        }
        // Mit BOM, damit Excel die Umlaute richtig liest.
        File.WriteAllText(target, TaxYearCsv.Build(_report), new UTF8Encoding(encoderShouldEmitUTF8Identifier: true));
        Dialogs.ShowSuccess($"Steuer-Jahresübersicht {_report.Year} gespeichert.");
    }
}
