using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>
/// Reiter „Geldfluss“: Sankey-Diagramm Anfangssaldo und Einnahmen → Konten → Kategorien und Endbestand im gewählten Zeitraum.
/// „Nur Bewegungen“ blendet Anfangs- und Endbestand aus, damit große Guthaben die Ausgaben nicht zu dünnen Bändern machen.
/// Mit „−“ und „+“ wählt der Nutzer, wie viele Ebenen des Ausgabenbaums zu sehen sind – als letzte Stufe dahinter die
/// Gegenseiten; die Wahl bleibt gespeichert.
/// </summary>
public sealed partial class MoneyFlowReportViewModel(MoneyFlowService flows, AppSettingsStore settings, DialogService dialogs)
    : PageViewModel(dialogs)
{
    public DateRange? Period { get; set; }

    public ReportAccountScope? Scope { get; set; }

    [ObservableProperty]
    public partial SankeyDiagram? Diagram { get; set; }

    [ObservableProperty]
    public partial bool HasData { get; set; }

    [ObservableProperty]
    public partial bool OnlyMovements { get; set; }

    /// <summary>Angezeigte Stufe: 1 … Ebenen des Ausgabenbaums, die Stufe danach zeigt zusätzlich die Gegenseiten.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CategoryLevelsText))]
    [NotifyCanExecuteChangedFor(nameof(FewerLevelsCommand), nameof(MoreLevelsCommand))]
    public partial int CategoryLevels { get; set; }

    /// <summary>Höchste Stufe: Ebenen des vollständigen Ausgabenbaums im Zeitraum plus eine für die Gegenseiten.</summary>
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CategoryLevelsText), nameof(CanChangeCategoryLevels))]
    [NotifyCanExecuteChangedFor(nameof(FewerLevelsCommand), nameof(MoreLevelsCommand))]
    public partial int AvailableCategoryLevels { get; set; }

    public bool ShowsCounterparties => AvailableCategoryLevels > 0 && CategoryLevels == AvailableCategoryLevels;

    public string CategoryLevelsText =>
        $"Ebenen {CategoryLevels}/{AvailableCategoryLevels}" + (ShowsCounterparties ? " · mit Gegenseiten" : "");

    /// <summary>Ohne Ausgaben nach Kategorie gibt es nichts zu wählen.</summary>
    public bool CanChangeCategoryLevels => AvailableCategoryLevels > 1;

    /// <summary>Negative Salden und Konten, deren Bewegungen nicht zum Saldo passen.</summary>
    [ObservableProperty]
    public partial string? HintsText { get; set; }

    partial void OnOnlyMovementsChanged(bool value) => _ = OnNavigatedToAsync();

    private bool CanShowFewerLevels() => CategoryLevels > 1;

    private bool CanShowMoreLevels() => CategoryLevels < AvailableCategoryLevels;

    [RelayCommand(CanExecute = nameof(CanShowFewerLevels))]
    private Task FewerLevels() => ChangeCategoryLevelsAsync(CategoryLevels - 1);

    [RelayCommand(CanExecute = nameof(CanShowMoreLevels))]
    private Task MoreLevels() => ChangeCategoryLevelsAsync(CategoryLevels + 1);

    /// <summary>
    /// Die volle Tiefe wird als „alle“ gespeichert, damit später neue Unterkategorien ebenfalls erscheinen; die letzte Stufe
    /// als „alle mit Gegenseiten“.
    /// </summary>
    private Task ChangeCategoryLevelsAsync(int level)
    {
        var categoryLevels = AvailableCategoryLevels - 1;
        settings.Current.MoneyFlowCounterparties = level > categoryLevels;
        settings.Current.MoneyFlowCategoryLevels = level >= categoryLevels ? null : level;
        settings.Save();
        return OnNavigatedToAsync();
    }

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }
        var counterparties = settings.Current.MoneyFlowCounterparties;
        var maxLevels = counterparties ? null : settings.Current.MoneyFlowCategoryLevels;
        var graph = await flows.GetAsync(from, to, Scope?.AccountIds, OnlyMovements, maxLevels, counterparties);
        Diagram = SankeyLayout.Arrange(graph.Nodes, graph.Links);
        HasData = Diagram.Nodes.Count > 0;
        HintsText = graph.Hints.Count == 0 ? null : string.Join("\n", graph.Hints);
        AvailableCategoryLevels = graph.CategoryLevels == 0 ? 0 : graph.CategoryLevels + 1;
        CategoryLevels = counterparties ? AvailableCategoryLevels : Math.Min(maxLevels ?? int.MaxValue, graph.CategoryLevels);
    }
}
