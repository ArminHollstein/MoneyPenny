using CommunityToolkit.Mvvm.ComponentModel;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.Application.Reports;
using MoneyPenny.Domain.Common;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.ViewModels.Reports;

/// <summary>
/// Reiter „Geldfluss“: Sankey-Diagramm Anfangssaldo und Einnahmen → Konten → Kategorien und Endbestand im gewählten Zeitraum.
/// „Nur Bewegungen“ blendet Anfangs- und Endbestand aus, damit große Guthaben die Ausgaben nicht zu dünnen Bändern machen.
/// </summary>
public sealed partial class MoneyFlowReportViewModel(MoneyFlowService flows, DialogService dialogs) : PageViewModel(dialogs)
{
    public DateRange? Period { get; set; }

    public ReportAccountScope? Scope { get; set; }

    [ObservableProperty]
    public partial SankeyDiagram? Diagram { get; set; }

    [ObservableProperty]
    public partial bool HasData { get; set; }

    [ObservableProperty]
    public partial bool OnlyMovements { get; set; }

    /// <summary>Negative Salden und Konten, deren Bewegungen nicht zum Saldo passen.</summary>
    [ObservableProperty]
    public partial string? HintsText { get; set; }

    partial void OnOnlyMovementsChanged(bool value) => _ = OnNavigatedToAsync();

    protected override async Task LoadAsync()
    {
        if (Period is not { From: { } from, To: { } to })
        {
            return;
        }
        var graph = await flows.GetAsync(from, to, Scope?.AccountIds, OnlyMovements);
        Diagram = SankeyLayout.Arrange(graph.Nodes, graph.Links);
        HasData = Diagram.Nodes.Count > 0;
        HintsText = graph.Hints.Count == 0 ? null : string.Join("\n", graph.Hints);
    }
}
