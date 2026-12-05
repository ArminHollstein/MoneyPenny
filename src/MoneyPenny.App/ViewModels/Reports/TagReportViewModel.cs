using System.Collections.ObjectModel;
using System.Text.RegularExpressions;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>Zeile der Tag-Auswertung mit relativer Balkenlänge (größte Ausgaben = 1).</summary>
public sealed record TagRow(string Name, decimal Expenses, decimal Income, int Count, double Share)
{
    public string CountText => Count == 1 ? "1 Buchung" : $"{Count} Buchungen";
}

/// <summary>Ausgaben und Einnahmen je Tag im gewählten Zeitraum; ein Klick zeigt die Buchungen des Tags.</summary>
public sealed partial class TagReportViewModel(CashflowReportService reports, AppNavigator navigator, DialogService dialogs)
    : PageViewModel(dialogs)
{
    public DateRange? Period { get; set; }

    /// <summary>Einbezogene Konten; ist es genau eins, zeigt der Sprung zu den Buchungen nur dieses Konto.</summary>
    public ReportAccountScope? Scope { get; set; }

    public ObservableCollection<TagRow> Rows { get; } = [];

    [ObservableProperty]
    public partial bool HasData { get; set; }

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }

        var totals = await reports.GetTagTotalsAsync(from, to, Scope?.AccountIds);
        var max = totals.Count == 0 ? 0 : totals.Max(t => t.Expenses);
        Rows.ReplaceWith(totals.Select(t => new TagRow(t.Name, t.Expenses, t.Income, t.Count, max > 0 ? (double)(t.Expenses / max) : 0)));
        HasData = Rows.Count > 0;
    }

    [RelayCommand]
    private void ShowTransactions(TagRow row)
    {
        if (Period is { From: { } from, To: { } to })
        {
            navigator.ShowSearchTransactions($"t:={QuoteIfNeeded(row.Name)}", from, to, Scope?.SingleAccountId);
        }
    }

    /// <summary>Leerzeichen, Klammern, <c>|</c>, Anführungszeichen und ein führender <c>/</c> hätten in der Suche eine eigene Bedeutung.</summary>
    internal static string QuoteIfNeeded(string tag) =>
        Regex.IsMatch(tag, @"[\s()|""]|^/") ? $"\"{tag}\"" : tag;
}
