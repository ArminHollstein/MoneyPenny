using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Formatting;

namespace MoneyPenny.App.ViewModels.Editors;

/// <summary>Eine Zeile der Aufteilung; Beträge in derselben Richtung wie die Buchung (positiv = Teil davon).</summary>
public sealed partial class SplitLineViewModel(Action changed) : ObservableObject
{
    [ObservableProperty]
    public partial string AmountText { get; set; } = "";

    [ObservableProperty]
    public partial CategoryOption? SelectedCategory { get; set; }

    [ObservableProperty]
    public partial string? Note { get; set; }

    public decimal? Amount => AmountParser.ParseOrNull(AmountText);

    partial void OnAmountTextChanged(string value) => changed();
}
