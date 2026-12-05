using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Investments;

namespace MoneyPenny.App.ViewModels;

/// <summary>Depot-Kachel in der Auswahl oben auf der Depotseite.</summary>
public sealed partial class DepotCardViewModel(DepotSummary summary) : ObservableObject
{
    public DepotSummary Summary { get; } = summary;
    public int Id => Summary.Depot.Id;
    public string Name => Summary.Depot.Name;
    public string Subtitle => string.Join(" · ", new[] { Summary.Depot.Bank?.Name, Summary.Depot.DepotNumber }.Where(s => !string.IsNullOrEmpty(s)));
    public decimal MarketValue => Summary.MarketValue;
    public decimal UnrealizedGain => Summary.UnrealizedGain;
    public string GainPercentText => MoneyFormat.Percent(Summary.UnrealizedGainPercent);
    public string? DocumentsUntilText => Summary.DocumentsUntil is { } date ? $"Belege bis {date:dd.MM.yyyy}" : null;
    public bool IsArchived => Summary.Depot.IsArchived;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }
}

public sealed record SecurityTransactionRow(SecurityTransaction Transaction)
{
    public int Id => Transaction.Id;
    public DateOnly Date => Transaction.Date;
    public string TypeText => DisplayNames.Of(Transaction.Type);
    public SecurityTransactionType Type => Transaction.Type;
    public string SecurityName => Transaction.Security?.Name ?? "Depot";
    public string Details => SecurityTransactionService.Describe(Transaction);
    public decimal? CashAmount => Transaction.CashAmount;
    public decimal Fees => Transaction.Fees;
    public decimal Taxes => Transaction.Taxes;
    public bool FromSavingsPlan => Transaction.SavingsPlanId is not null;

    /// <summary>Beleg, aus dem die Transaktion importiert wurde; <c>null</c> bei Erfassung von Hand.</summary>
    public string? DocumentFileName => SecurityTransactionNotes.DocumentFileName(Transaction.Notes);
    public string? DocumentToolTip => DocumentFileName is { } file ? $"Aus Beleg importiert: {file}" : null;
}

public sealed record SecurityRow(Security Security, SecurityPrice? LatestPrice)
{
    public string TypeText => $"{DisplayNames.Of(Security.Type)} · {DisplayNames.Of(Security.AssetClass)}" +
                              (Security.DistributionPolicy == DistributionPolicy.NotApplicable ? "" : $" · {DisplayNames.Of(Security.DistributionPolicy)}");
    public string Codes => Security.IsPreciousMetal ? PreciousMetalText.Describe(Security)
        : Security.Wkn is null ? Security.Isin : $"{Security.Isin} · {Security.Wkn}";
}

/// <summary>Offener Sparplan-Termin – mit gefundenem, noch nicht zugeordnetem Kauf oder ohne (Abrechnung fehlt).</summary>
public sealed record DueExecution(SavingsPlanView Plan, OpenExecution Execution)
{
    public DateOnly Date => Execution.DueDate;
    public bool HasSuggestion => Execution.HasSuggestion;
    public string Label => $"{Date:dd.MM.yyyy} · {(HasSuggestion ? "Kauf gefunden" : "Abrechnung fehlt")}";
    public string ToolTip => HasSuggestion
        ? "Ein importierter Kauf passt zu diesem Termin – zum Prüfen und Zuordnen klicken."
        : "Kein passender Kauf importiert – klicken, um die Abrechnung zu importieren oder den Termin als nicht ausgeführt zu markieren.";
}

/// <summary>Als „nicht ausgeführt“ markierter Termin; die Markierung lässt sich zurücknehmen.</summary>
public sealed record SkippedExecution(SavingsPlanView Plan, DateOnly Date)
{
    public string Label => Date.ToString("dd.MM.yyyy");
}

public sealed class SavingsPlanRow(SavingsPlanView view)
{
    public SavingsPlanView View { get; } = view;
    public string SecurityName => View.Plan.Security?.Name ?? "?";
    public decimal Amount => View.Plan.Amount;
    public string Schedule => $"{DisplayNames.Of(View.Plan.Interval)} zum {View.Plan.DayOfMonth}." +
                              (View.Plan.EndDate is { } end ? $" bis {end:dd.MM.yyyy}" : "");
    public bool IsActive => View.Plan.IsActive;
    public IReadOnlyList<DueExecution> DueExecutions { get; } = view.OpenExecutions.Select(e => new DueExecution(view, e)).ToList();
    public bool HasDueExecutions => DueExecutions.Count > 0;
    public int SuggestionCount => DueExecutions.Count(e => e.HasSuggestion);
    public bool CanLinkAll => SuggestionCount > 1;
    public string LinkAllText => $"Alle {SuggestionCount} gefundenen zuordnen";
    public IReadOnlyList<SkippedExecution> SkippedExecutions { get; } = view.Skipped.Select(d => new SkippedExecution(view, d)).ToList();
    public bool HasSkippedExecutions => SkippedExecutions.Count > 0;
}

public sealed partial class TaxExemptionRow(TaxExemptionView view) : ObservableObject
{
    public TaxExemptionView View { get; } = view;
    public string BankName => View.BankName;
    public decimal Used => View.Used;
    public decimal Remaining => View.Remaining;

    /// <summary>Anteil des verbrauchten Freistellungsauftrags in Prozent (0–100) für die Fortschrittsanzeige.</summary>
    public double UsedPercent => View.Amount <= 0 ? 0 : Math.Min(100, (double)(View.Used / View.Amount * 100));

    [ObservableProperty]
    public partial string AmountText { get; set; } = AmountParser.Format(view.Amount);
}
