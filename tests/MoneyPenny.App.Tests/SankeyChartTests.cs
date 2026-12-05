using System.Windows;
using System.Windows.Media;
using System.Windows.Shapes;
using MoneyPenny.App.Controls;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Tests;

/// <summary>Umrechnung des Layouts auf Pixel, Tooltips, Zoom – und dass das Steuerelement mit einem Diagramm zeichnet.</summary>
public class SankeyChartTests
{
    /// <summary>Giro (100) → Wohnen (60) und Essen (40); Höhe 100 ohne Abstände.</summary>
    private static SankeyDiagram Diagram() => SankeyLayout.Arrange(
        [new("Giro", "Giro", 0, "#3366CC"), new("Wohnen", "Wohnen", 1, "#22C55E"), new("Essen", "Essen", 1)],
        [new("Giro", "Wohnen", 60), new("Giro", "Essen", 40)], new SankeyOptions(Height: 100, NodeGap: 0));

    [Fact]
    public void Arrange_SpreadsColumns_LeavesRoomForLabels_AndScalesHeights()
    {
        var (nodes, links) = SankeyView.Arrange(Diagram(), 400, 212);

        var giro = nodes.Single(n => n.Node.Node.Id == "Giro").Bounds;
        var wohnen = nodes.Single(n => n.Node.Node.Id == "Wohnen").Bounds;
        Assert.Equal(new Rect(SankeyView.Padding, SankeyView.Padding, SankeyView.NodeWidth, 200), giro);
        Assert.Equal(400 - SankeyView.Padding - SankeyView.LabelSpace, wohnen.Right, 6);
        Assert.Equal(120, wohnen.Height, 6);
        var band = links.Single(l => l.Target.Node.Id == "Essen");
        Assert.Equal((giro.Right, SankeyView.Padding + 120, 80d), (band.SourceTop.X, band.SourceTop.Y, band.Thickness));
    }

    [Fact]
    public void Labels_UseTheSpaceUpToTheNextColumn_TheLastColumnItsReservedSpace()
    {
        var nodes = SankeyView.Arrange(Diagram(), 1000, 212).Nodes;

        var columnStep = 1000 - SankeyView.NodeWidth - SankeyView.LabelSpace - 2 * SankeyView.Padding;
        Assert.Equal(columnStep - SankeyView.NodeWidth - 2 * SankeyView.LabelGap, nodes.Single(n => n.Node.Node.Id == "Giro").LabelWidth, 6);
        Assert.Equal(SankeyView.LabelSpace - SankeyView.LabelGap, nodes.Single(n => n.Node.Node.Id == "Wohnen").LabelWidth, 6);
    }

    [Fact]
    public void SmallNodes_GetNoLabel_UntilZoomedIn()
    {
        Assert.All(SankeyView.Arrange(Diagram(), 400, 22).Nodes, n => Assert.False(n.ShowLabel));
        Assert.All(SankeyView.Arrange(Diagram(), 400, 220).Nodes, n => Assert.True(n.ShowLabel));
    }

    [Fact]
    public void ToolTips_NameAmountAndShare()
    {
        var (nodes, links) = SankeyView.Arrange(Diagram(), 400, 200);

        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Giro → Wohnen", null),
            (BreakdownRowKind.Item, "Betrag", "60,00 €"),
            (BreakdownRowKind.Item, "Anteil an Giro", 0.6m.ToString("P0", MoneyFormat.Culture)),
        ], Rows(SankeyView.LinkToolTip(links.Single(l => l.Target.Node.Id == "Wohnen"))));
        Assert.Equal(
        [
            (BreakdownRowKind.Header, "Giro", null),
            (BreakdownRowKind.Item, "Betrag", "100,00 €"),
        ], Rows(SankeyView.NodeToolTip(nodes.Single(n => n.Node.Node.Id == "Giro").Node)));
    }

    private static IEnumerable<(BreakdownRowKind, string, string?)> Rows(IEnumerable<BreakdownRow> rows) =>
        rows.Select(r => (r.Kind, r.Label, r.Amount));

    [Fact]
    public void ZoomAt_KeepsThePointUnderTheMouse_AndStaysWithinLimits()
    {
        var (zoom, x, y) = SankeyView.ZoomAt(1, 2, new Point(100, 50), 0, 0);
        Assert.Equal((2d, 100d, 50d), (zoom, x, y));             // Punkt (100|50) liegt danach bei 200|100 im Bild, Ausschnitt ab 100|50

        Assert.Equal(SankeyView.MinZoom, SankeyView.ZoomAt(1, 0.5, new Point(10, 10), 0, 0).Zoom);
        Assert.Equal(SankeyView.MaxZoom, SankeyView.ZoomAt(SankeyView.MaxZoom, 2, new Point(10, 10), 0, 0).Zoom);
        Assert.Equal((0d, 0d), (SankeyView.ZoomAt(2, 0.5, new Point(10, 10), 0, 0).OffsetX, SankeyView.ZoomAt(2, 0.5, new Point(10, 10), 0, 0).OffsetY));
    }

    [Fact]
    public void Colors_FallBackToNeutral()
    {
        Assert.Equal(Color.FromRgb(0x33, 0x66, 0xCC), SankeyView.ColorOf("#3366CC"));
        Assert.Equal(SankeyView.ColorOf(null), SankeyView.ColorOf("kein Farbwert"));
    }

    [Fact]
    public void Chart_DrawsBandsNodesAndLabels()
    {
        Exception? error = null;
        var counts = (Bands: 0, Nodes: 0);
        var thread = new Thread(() =>
        {
            try
            {
                var chart = new SankeyChart { Diagram = Diagram() };
                chart.Measure(new Size(600, 300));
                chart.Arrange(new Rect(0, 0, 600, 300));
                chart.UpdateLayout();
                var shapes = Descendants(chart).OfType<Shape>().ToList();
                counts = (shapes.OfType<System.Windows.Shapes.Path>().Count(), shapes.OfType<Rectangle>().Count());
            }
            catch (Exception ex)
            {
                error = ex;
            }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        thread.Join();

        Assert.Null(error);
        Assert.Equal(2, counts.Bands);
        Assert.True(counts.Nodes >= 3, $"{counts.Nodes} Knoten");
    }

    private static IEnumerable<DependencyObject> Descendants(DependencyObject parent)
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
        {
            var child = VisualTreeHelper.GetChild(parent, i);
            yield return child;
            foreach (var nested in Descendants(child))
            {
                yield return nested;
            }
        }
    }
}
