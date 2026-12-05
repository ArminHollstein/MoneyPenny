using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.Application.Importing;
using MoneyPenny.Domain.Common;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Suchen und Ersetzen in Empfänger, Verwendungszweck und Notiz – für die gefilterten oder alle Buchungen.</summary>
public sealed partial class TextReplaceViewModel(TextRepairService repair) : EditorViewModel
{
    private IReadOnlyCollection<int> _filteredIds = [];

    public override string Title => "Suchen und Ersetzen";
    public override string SaveButtonText => "_Ersetzen";
    public override double DialogWidth => 560;

    public int Changed { get; private set; }

    [ObservableProperty]
    public partial string Search { get; set; } = "";

    [ObservableProperty]
    public partial string Replace { get; set; } = "";

    [ObservableProperty]
    public partial bool InCounterparty { get; set; } = true;

    [ObservableProperty]
    public partial bool InPurpose { get; set; } = true;

    [ObservableProperty]
    public partial bool InNotes { get; set; }

    [ObservableProperty]
    public partial bool MatchCase { get; set; }

    [ObservableProperty]
    public partial bool OnlyFiltered { get; set; } = true;

    [ObservableProperty]
    public partial string FilteredText { get; set; } = "";

    [ObservableProperty]
    public partial string? MatchInfo { get; set; }

    public void Initialize(IReadOnlyCollection<int> filteredIds, string? initialSearch)
    {
        _filteredIds = filteredIds;
        FilteredText = $"Nur die {filteredIds.Count} aktuell angezeigten Buchungen";
        Search = initialSearch ?? "";
    }

    [RelayCommand]
    private async Task CountAsync()
    {
        try
        {
            var count = await repair.CountMatchesAsync(BuildRequest());
            MatchInfo = count == 1 ? "1 Buchung enthält den Suchtext." : $"{count} Buchungen enthalten den Suchtext.";
            ErrorMessage = null;
        }
        catch (DomainException e)
        {
            ErrorMessage = e.Message;
        }
    }

    protected override async Task SaveCoreAsync() => Changed = await repair.ReplaceAsync(BuildRequest());

    private TextReplaceRequest BuildRequest()
    {
        var fields = (InCounterparty ? TextFields.Counterparty : TextFields.None)
                     | (InPurpose ? TextFields.Purpose : TextFields.None)
                     | (InNotes ? TextFields.Notes : TextFields.None);
        return new TextReplaceRequest(Search, Replace, fields, MatchCase, OnlyFiltered ? _filteredIds : null);
    }
}
