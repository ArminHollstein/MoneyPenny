using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;
using MoneyPenny.Application.Investments;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

public sealed partial class SavingsPlanEditorViewModel(SavingsPlanService plans, SecurityService securities) : EditorViewModel
{
    private int? _id;
    private int _depotId;

    public override string Title => _id is null ? "Neuer Sparplan" : "Sparplan bearbeiten";
    public override double DialogWidth => 480;

    public List<Option<int>> Securities { get; } = [];

    public IReadOnlyList<Option<RecurrenceInterval>> Intervals { get; } =
        DisplayNames.OptionsOf<RecurrenceInterval>(DisplayNames.Of, RecurrenceInterval.Weekly);

    [ObservableProperty]
    public partial Option<int>? SelectedSecurity { get; set; }

    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial Option<RecurrenceInterval> SelectedInterval { get; set; } = null!;

    [ObservableProperty]
    public partial string DayText { get; set; } = "1";

    [ObservableProperty]
    public partial DateTime? StartDate { get; set; } = DateTime.Today;

    [ObservableProperty]
    public partial DateTime? EndDate { get; set; }

    [ObservableProperty]
    public partial bool IsActive { get; set; } = true;

    public async Task InitializeAsync(int depotId, SavingsPlanView? existing)
    {
        _depotId = depotId;
        _id = existing?.Plan.Id;
        Securities.AddRange((await securities.GetAllAsync()).Select(s => new Option<int>(s.Id, s.Name)));
        SelectedInterval = Intervals.First(i => i.Value == RecurrenceInterval.Monthly);
        SelectedSecurity = Securities.FirstOrDefault();

        if (existing?.Plan is { } p)
        {
            SelectedSecurity = Securities.FirstOrDefault(s => s.Value == p.SecurityId);
            AmountText = AmountParser.Format(p.Amount);
            SelectedInterval = Intervals.FirstOrDefault(i => i.Value == p.Interval) ?? SelectedInterval;
            DayText = p.DayOfMonth.ToString();
            StartDate = p.StartDate.ToDateTime();
            EndDate = p.EndDate.ToDateTime();
            IsActive = p.IsActive;
        }
        OnPropertyChanged(nameof(Title));
    }

    protected override Task SaveCoreAsync() => plans.SaveAsync(new SavingsPlanDraft(_id, _depotId,
        SelectedSecurity?.Value ?? throw new DomainException("Bitte ein Wertpapier auswählen – ggf. zuerst unter „Wertpapiere & Kurse“ anlegen."),
        AmountParser.ParseOrNull(AmountText) ?? throw new DomainException("Bitte einen gültigen Sparbetrag angeben."),
        SelectedInterval.Value,
        int.TryParse(DayText, out var day) ? day : throw new DomainException("Bitte einen Ausführungstag (1–31) angeben."),
        StartDate.ToDateOnly() ?? throw new DomainException("Bitte ein Startdatum angeben."),
        EndDate.ToDateOnly(),
        IsActive));
}
