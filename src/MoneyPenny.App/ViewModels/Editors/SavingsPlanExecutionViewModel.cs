using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>
/// Offener Sparplan-Termin: zeigt die importierten Käufe, die dazu passen könnten, mit dem Vorschlag vorausgewählt.
/// Fehlt der Kauf, führt der Dialog zum Beleg-Import statt zur Handeingabe – die Daten sollen von der Bank kommen.
/// </summary>
public sealed partial class SavingsPlanExecutionViewModel(SavingsPlanService savingsPlans) : EditorViewModel
{
    private SavingsPlanView _plan = null!;

    public override string Title => $"Ausführung {Due:dd.MM.yyyy} zuordnen";
    public override double DialogWidth => 640;
    public override string SaveButtonText => "_Zuordnen";
    public override bool ShowSaveButton => HasCandidates;
    public override string? SecondaryButtonText => "_Nicht ausgeführt";

    public DateOnly Due { get; private set; }
    public ObservableCollection<ExecutionCandidateRow> Candidates { get; } = [];

    [ObservableProperty]
    public partial ExecutionCandidateRow? SelectedCandidate { get; set; }

    /// <summary>Der Nutzer möchte die fehlende Abrechnung importieren – der Aufrufer öffnet danach die Dateiauswahl.</summary>
    public bool ImportRequested { get; private set; }

    public string PlanText => $"{_plan.Plan.Security?.Name} · {DisplayNames.Of(_plan.Plan.Interval)} zum {_plan.Plan.DayOfMonth}. · "
                              + MoneyFormat.Format(_plan.Plan.Amount);
    public bool HasCandidates => Candidates.Count > 0;

    public string MissingText =>
        $"Zwischen {Due.AddDays(-SavingsPlanExecutions.CandidateWindowDays):dd.MM.} und {Due.AddDays(SavingsPlanExecutions.CandidateWindowDays):dd.MM.yyyy} "
        + "gibt es keinen Kauf dieses Wertpapiers ohne Sparplan. Die Abrechnung liegt meist ein bis zwei Tage nach dem Termin in der Postbox der Bank.";

    public string SkipHint => "„Nicht ausgeführt“: Der Sparplan wurde an diesem Termin ausgesetzt oder nicht ausgeführt – der Termin gilt dann nicht mehr als offen. "
                              + "Die Markierung lässt sich am Sparplan wieder zurücknehmen.";

    public async Task InitializeAsync(SavingsPlanView plan, DateOnly due)
    {
        _plan = plan;
        Due = due;
        foreach (var candidate in await savingsPlans.GetCandidatesAsync(plan.Plan.Id, due, DateConversions.Today))
        {
            Candidates.Add(new ExecutionCandidateRow(candidate, plan.Plan.Amount));
        }
        SelectedCandidate = Candidates.FirstOrDefault(c => c.Candidate.IsSuggested) ?? Candidates.FirstOrDefault();
        OnPropertyChanged(string.Empty);
    }

    [RelayCommand]
    private void RequestImport()
    {
        ImportRequested = true;
        CancelCommand.Execute(null);
    }

    protected override async Task SaveCoreAsync()
    {
        var candidate = SelectedCandidate ?? throw new DomainException("Bitte einen Kauf auswählen.");
        await savingsPlans.LinkAsync(_plan.Plan.Id, candidate.Candidate.TransactionId);
    }

    protected override Task SecondaryCoreAsync() => savingsPlans.SetSkippedAsync(_plan.Plan.Id, Due, skipped: true);
}

public sealed record ExecutionCandidateRow(ExecutionCandidate Candidate, decimal PlanAmount)
{
    public string DateText => Candidate.Date.ToString("dd.MM.yyyy");
    public string TradeText => $"{Candidate.Quantity.ToString("#,##0.######", MoneyFormat.Culture)} Stk. à {MoneyFormat.Format(Candidate.Price)}";
    public string VolumeText => MoneyFormat.Format(Candidate.Volume);
    public string? DocumentFileName => Candidate.DocumentFileName;
    public string SourceText => Candidate.DocumentFileName is { } file ? $"Beleg {file}" : "von Hand erfasst";
    public bool MarkedAsSavingsPlan => Candidate.MarkedAsSavingsPlan;
    public bool AmountMatches => Candidate.AmountMatches;
    public bool IsSuggested => Candidate.IsSuggested;
}
