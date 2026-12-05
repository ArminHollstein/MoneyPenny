using System.Windows;
using System.Windows.Media;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Knoten auf der Zeichenfläche; <see cref="ShowLabel"/>, wenn er hoch genug für eine Beschriftung ist. <see cref="LabelWidth"/>:
/// Platz für die Beschriftung rechts daneben – bis zur nächsten Spalte, in der letzten Spalte <see cref="SankeyView.LabelSpace"/>.
/// </summary>
public sealed record SankeyNodeView(PlacedSankeyNode Node, Rect Bounds, bool ShowLabel, double LabelWidth);

/// <summary>Band auf der Zeichenfläche: Oberkante am rechten Rand der Quelle und am linken Rand des Ziels.</summary>
public sealed record SankeyLinkView(PlacedSankeyLink Link, PlacedSankeyNode Source, PlacedSankeyNode Target, Point SourceTop, Point TargetTop,
    double Thickness);

/// <summary>
/// Rechnet ein <see cref="SankeyDiagram"/> auf eine Zeichenfläche in Pixeln um – ohne WPF-Steuerelemente, damit es sich testen
/// lässt: Spalten gleichmäßig verteilt (rechts Platz für Beschriftungen), Bänder als Bézier-Flächen, Texte für Tooltips und
/// Zoom um einen festen Punkt.
/// </summary>
public static class SankeyView
{
    public const double NodeWidth = 10;
    public const double LabelSpace = 210;
    public const double Padding = 6;

    /// <summary>Abstand der Beschriftung zum Knoten und zur nächsten Spalte.</summary>
    public const double LabelGap = 8;

    /// <summary>Kleinere Knoten bekommen keine Beschriftung (sie überlappte die Nachbarn); der Tooltip nennt sie trotzdem.</summary>
    public const double MinLabelHeight = 16;

    public const double MinZoom = 1, MaxZoom = 12;

    public static (IReadOnlyList<SankeyNodeView> Nodes, IReadOnlyList<SankeyLinkView> Links) Arrange(SankeyDiagram diagram, double width,
        double height)
    {
        if (diagram.Nodes.Count == 0 || width <= 0 || height <= 0)
        {
            return ([], []);
        }
        var scaleY = Math.Max(height - 2 * Padding, 1) / diagram.Height;
        var columnStep = diagram.Columns > 1 ? Math.Max(width - NodeWidth - LabelSpace - 2 * Padding, 0) / (diagram.Columns - 1) : 0;
        double X(int column) => Padding + column * columnStep;

        var nodes = diagram.Nodes.Select(n =>
        {
            var bounds = new Rect(X(n.Node.Column), Padding + n.Y * scaleY, NodeWidth, Math.Max(n.Height * scaleY, 1));
            var labelWidth = n.Node.Column < diagram.Columns - 1 ? Math.Max(columnStep - NodeWidth - LabelGap, LabelSpace) : LabelSpace;
            return new SankeyNodeView(n, bounds, bounds.Height >= MinLabelHeight, labelWidth - LabelGap);
        }).ToList();
        var byId = diagram.Nodes.ToDictionary(n => n.Node.Id);
        var links = diagram.Links.Select(l =>
        {
            var source = byId[l.SourceId];
            var target = byId[l.TargetId];
            return new SankeyLinkView(l, source, target,
                new Point(X(source.Node.Column) + NodeWidth, Padding + l.SourceY * scaleY),
                new Point(X(target.Node.Column), Padding + l.TargetY * scaleY),
                Math.Max(l.Thickness * scaleY, 0.5));
        }).ToList();
        return (nodes, links);
    }

    /// <summary>Band als geschlossene Fläche: Oberkante als Kurve nach rechts, Unterkante als Kurve zurück.</summary>
    public static Geometry Band(Point sourceTop, Point targetTop, double thickness)
    {
        var middle = (sourceTop.X + targetTop.X) / 2;
        var figure = new PathFigure { StartPoint = sourceTop, IsClosed = true };
        figure.Segments.Add(new BezierSegment(new Point(middle, sourceTop.Y), new Point(middle, targetTop.Y), targetTop, true));
        figure.Segments.Add(new LineSegment(new Point(targetTop.X, targetTop.Y + thickness), true));
        figure.Segments.Add(new BezierSegment(new Point(middle, targetTop.Y + thickness), new Point(middle, sourceTop.Y + thickness),
            new Point(sourceTop.X, sourceTop.Y + thickness), true));
        var geometry = new PathGeometry([figure]);
        geometry.Freeze();
        return geometry;
    }

    /// <summary>Name als Überschrift, Betrag; zusammengefasste kleine Posten als Hinweis.</summary>
    public static IReadOnlyList<BreakdownRow> NodeToolTip(PlacedSankeyNode node)
    {
        var rows = new List<BreakdownRow>
        {
            new(BreakdownRowKind.Header, node.Node.Label),
            new(BreakdownRowKind.Item, "Betrag", MoneyFormat.Format(node.Value)),
        };
        if (node.MergedLabels.Count > 0)
        {
            rows.Add(new(BreakdownRowKind.Note, $"Zusammengefasst: {string.Join(", ", node.MergedLabels)}"));
        }
        return rows;
    }

    /// <summary>„Girokonto → Wohnen“, Betrag und Anteil am Quellknoten, z. B. „Anteil an Girokonto 25 %“.</summary>
    public static IReadOnlyList<BreakdownRow> LinkToolTip(SankeyLinkView link)
    {
        var rows = new List<BreakdownRow>
        {
            new(BreakdownRowKind.Header, $"{link.Source.Node.Label} → {link.Target.Node.Label}"),
            new(BreakdownRowKind.Item, "Betrag", MoneyFormat.Format(link.Link.Value)),
        };
        if (link.Source.Value > 0)
        {
            rows.Add(new(BreakdownRowKind.Item, $"Anteil an {link.Source.Node.Label}",
                (link.Link.Value / link.Source.Value).ToString("P0", MoneyFormat.Culture)));
        }
        return rows;
    }

    /// <summary>
    /// Neuer Zoom und Bildausschnitt, wenn um <paramref name="factor"/> gezoomt wird: Der Punkt unter dem Mauszeiger
    /// (<paramref name="mouse"/>, im sichtbaren Ausschnitt) bleibt an seiner Stelle.
    /// </summary>
    public static (double Zoom, double OffsetX, double OffsetY) ZoomAt(double zoom, double factor, Point mouse, double offsetX, double offsetY)
    {
        var next = Math.Clamp(zoom * factor, MinZoom, MaxZoom);
        var ratio = next / zoom;
        return (next, Math.Max(0, (offsetX + mouse.X) * ratio - mouse.X), Math.Max(0, (offsetY + mouse.Y) * ratio - mouse.Y));
    }

    public static Color ColorOf(string? hex)
    {
        try
        {
            return (Color)ColorConverter.ConvertFromString(string.IsNullOrWhiteSpace(hex) ? ChartColors.Neutral : hex);
        }
        catch (FormatException)
        {
            return (Color)ColorConverter.ConvertFromString(ChartColors.Neutral);
        }
    }
}
