using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>
/// Eine erkannte Zahlung. Liegt der nächste Termin schon zurück, fehlt meist nur der Import – dann „erwartet seit“
/// statt „nächste“, und sie zählt nicht zu den demnächst fälligen.
/// </summary>
public sealed record RecurringRow(RecurringPaymentView View, DateOnly Today, int DueSoonDays)
{
    public bool IsOverdue => NextDate < Today;
    public bool IsDueSoon => !IsOverdue && NextDate <= Today.AddDays(DueSoonDays);

    public string NextText => IsOverdue
        ? $"erwartet seit {NextDate:dd.MM.yyyy} – noch nicht importiert"
        : $"nächste {NextDate:dd.MM.yyyy}";

    public string Counterparty => View.Payment.Counterparty;
    public decimal Amount => View.Payment.Amount;
    public decimal MonthlyAmount => View.Payment.MonthlyAmount;
    public DateOnly NextDate => View.Payment.NextDate;
    public string Color => View.Color ?? ChartColors.Neutral;

    /// <summary>"≈ 18,36 € / Monat" für vierteljährliche oder jährliche Zahlungen; bei monatlichen überflüssig.</summary>
    public string? MonthlyText => View.Payment.Interval == RecurrenceInterval.Monthly
        ? null
        : $"≈ {MoneyFormat.Format(Math.Abs(MonthlyAmount))} / Monat";

    public string Details => string.Join("  ·  ", new[]
    {
        DisplayNames.Of(View.Payment.Interval),
        View.AccountName,
        View.IsSaving ? "Sparrate" : View.CategoryPath ?? "ohne Kategorie",
        $"{View.Payment.Occurrences}× erkannt",
    });
}

/// <summary>Automatisch erkannte Abos, Verträge, Sparraten und regelmäßige Einnahmen.</summary>
public sealed partial class RecurringReportViewModel(RecurringPaymentService recurring, AppNavigator navigator, DialogService dialogs)
    : PageViewModel(dialogs)
{
    /// <summary>Zahlungen, die in diesem Zeitraum fällig werden, sind hervorgehoben.</summary>
    private const int DueSoonDays = 14;

    /// <summary>Zeitraum, aus dessen Buchungen erkannt wird, höchstens bis heute.</summary>
    public DateRange? Period { get; set; }

    /// <summary>Einbezogene Konten; <c>null</c> = alle (archivierte zählen nie mit).</summary>
    public IReadOnlySet<int>? AccountIds { get; set; }

    public ObservableCollection<RecurringRow> Expenses { get; } = [];

    /// <summary>Daueraufträge von Girokonten auf eigene Konten und Wertpapier-Sparpläne – getrennt, damit die Ausgaben stimmen.</summary>
    public ObservableCollection<RecurringRow> Savings { get; } = [];
    public ObservableCollection<RecurringRow> Incomes { get; } = [];

    [ObservableProperty]
    public partial decimal MonthlyExpenses { get; set; }

    [ObservableProperty]
    public partial decimal MonthlyIncome { get; set; }

    [ObservableProperty]
    public partial decimal MonthlySavings { get; set; }

    [ObservableProperty]
    public partial int DueSoonCount { get; set; }

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }
        var today = DateConversions.Today;
        var rows = (await recurring.DetectAsync(from, to, AccountIds, includeSavings: true))
            .Select(v => new RecurringRow(v, today, DueSoonDays))
            .ToList();

        Expenses.ReplaceWith(rows.Where(r => r.Amount < 0 && !r.View.IsSaving).OrderBy(r => r.MonthlyAmount));
        Savings.ReplaceWith(rows.Where(r => r.Amount < 0 && r.View.IsSaving).OrderBy(r => r.MonthlyAmount));
        Incomes.ReplaceWith(rows.Where(r => r.Amount > 0).OrderByDescending(r => r.MonthlyAmount));
        MonthlyExpenses = -Expenses.Sum(r => r.MonthlyAmount);
        MonthlySavings = -Savings.Sum(r => r.MonthlyAmount);
        MonthlyIncome = Incomes.Sum(r => r.MonthlyAmount);
        DueSoonCount = rows.Count(r => r.IsDueSoon && r.Amount < 0);
    }

    /// <summary>Die Buchungen, aus denen die Zahlung erkannt wurde – z. B. um sie dort zu kategorisieren.</summary>
    [RelayCommand]
    private Task ShowTransactionsAsync(RecurringRow row) =>
        navigator.ShowTransactionIdsAsync(row.View.Payment.TransactionIds,
            $"{row.Counterparty} ({DisplayNames.Of(row.View.Payment.Interval)}, {row.View.AccountName})");
}
