using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CommunityToolkit.Mvvm.Input;
using MoneyPenny.App.Infrastructure;
using MoneyPenny.App.ViewModels;
using MoneyPenny.Domain.Reporting;

namespace MoneyPenny.App.Controls;

/// <summary>
/// Sankey-Diagramm (z. B. Geldfluss) aus einem fertigen <see cref="SankeyDiagram"/>. Bänder mit Farbverlauf von der Quelle zum
/// Ziel, Beschriftung rechts neben jedem ausreichend hohen Knoten, Tooltip mit Betrag und Anteil. Strg + Mausrad zoomt um den
/// Mauszeiger, das Mausrad allein scrollt wie gewohnt die Seite – die Fläche wird dabei größer gezeichnet statt gestreckt, Texte bleiben scharf und kleine Knoten bekommen ihre
/// Beschriftung. Ziehen verschiebt, Doppelklick setzt zurück. Eine Schaltfläche der Seite kann <see cref="ResetZoomCommand"/>
/// nutzen und sich über <see cref="IsZoomed"/> einblenden.
/// </summary>
public sealed class SankeyChart : Grid
{
    public static readonly DependencyProperty DiagramProperty = DependencyProperty.Register(nameof(Diagram), typeof(SankeyDiagram),
        typeof(SankeyChart), new PropertyMetadata(null, (d, _) => ((SankeyChart)d).ResetZoom()));

    private static readonly DependencyPropertyKey IsZoomedKey = DependencyProperty.RegisterReadOnly(nameof(IsZoomed), typeof(bool),
        typeof(SankeyChart), new PropertyMetadata(false));

    public static readonly DependencyProperty IsZoomedProperty = IsZoomedKey.DependencyProperty;

    private const double ZoomStep = 1.25;
    private const double BandOpacity = 0.45, BandHoverOpacity = 0.8;

    private readonly ScrollViewer _scroll;
    private readonly Canvas _canvas = new() { Background = Brushes.Transparent, ClipToBounds = true };
    private double _zoom = 1;
    private Point? _dragFrom;

    public SankeyChart()
    {
        _scroll = new ScrollViewer
        {
            Content = _canvas,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Hidden,
            VerticalScrollBarVisibility = ScrollBarVisibility.Hidden,
            Focusable = false,
        };
        ResetZoomCommand = new RelayCommand(ResetZoom);
        Children.Add(_scroll);

        SizeChanged += (_, _) => Redraw();
        _scroll.PreviewMouseWheel += OnMouseWheel;
        _canvas.MouseLeftButtonDown += OnMouseDown;
        _canvas.MouseMove += OnMouseMove;
        _canvas.MouseLeftButtonUp += (_, _) => EndDrag();
        _canvas.LostMouseCapture += (_, _) => _dragFrom = null;
        ToolTipService.SetInitialShowDelay(_canvas, 150);
    }

    public SankeyDiagram? Diagram
    {
        get => (SankeyDiagram?)GetValue(DiagramProperty);
        set => SetValue(DiagramProperty, value);
    }

    /// <summary>Vergrößert – dann lohnt eine Schaltfläche „Zoom zurücksetzen“.</summary>
    public bool IsZoomed => (bool)GetValue(IsZoomedProperty);

    public IRelayCommand ResetZoomCommand { get; }

    public void ResetZoom()
    {
        _zoom = SankeyView.MinZoom;
        Redraw();
        _scroll.ScrollToHorizontalOffset(0);
        _scroll.ScrollToVerticalOffset(0);
    }

    private void Redraw()
    {
        _canvas.Children.Clear();
        SetValue(IsZoomedKey, _zoom > SankeyView.MinZoom);
        var width = ActualWidth * _zoom;
        var height = ActualHeight * _zoom;
        _canvas.Width = Math.Max(width, 0);
        _canvas.Height = Math.Max(height, 0);
        if (Diagram is not { } diagram)
        {
            return;
        }
        var (nodes, links) = SankeyView.Arrange(diagram, width, height);
        foreach (var link in links)
        {
            _canvas.Children.Add(BandShape(link));
        }
        foreach (var node in nodes)
        {
            _canvas.Children.Add(NodeShape(node));
            if (node.ShowLabel)
            {
                _canvas.Children.Add(Label(node));
            }
        }
    }

    private static Path BandShape(SankeyLinkView link)
    {
        var band = new Path
        {
            Data = SankeyView.Band(link.SourceTop, link.TargetTop, link.Thickness),
            Fill = new LinearGradientBrush(SankeyView.ColorOf(link.Source.Node.Color), SankeyView.ColorOf(link.Target.Node.Color), 0),
            Opacity = BandOpacity,
            ToolTip = BreakdownToolTip(SankeyView.LinkToolTip(link)),
        };
        band.MouseEnter += (_, _) => band.Opacity = BandHoverOpacity;
        band.MouseLeave += (_, _) => band.Opacity = BandOpacity;
        return band;
    }

    /// <summary>
    /// Tooltip als Tabelle, so breit wie der Inhalt (Stil aus App.xaml); je Element ein eigener, weil ein ToolTip nur ein Ziel
    /// haben kann.
    /// </summary>
    private static ToolTip BreakdownToolTip(IReadOnlyList<BreakdownRow> rows)
    {
        var toolTip = new ToolTip { Content = rows };
        toolTip.SetResourceReference(StyleProperty, "CompactBreakdownToolTip");
        return toolTip;
    }

    private static Rectangle NodeShape(SankeyNodeView node)
    {
        var shape = new Rectangle
        {
            Width = node.Bounds.Width,
            Height = node.Bounds.Height,
            Fill = new SolidColorBrush(SankeyView.ColorOf(node.Node.Node.Color)),
            RadiusX = 2,
            RadiusY = 2,
            ToolTip = BreakdownToolTip(SankeyView.NodeToolTip(node.Node)),
        };
        Canvas.SetLeft(shape, node.Bounds.X);
        Canvas.SetTop(shape, node.Bounds.Y);
        return shape;
    }

    /// <summary>Name und Betrag rechts neben dem Knoten, senkrecht mittig; klickt man darauf, gilt der Tooltip des Knotens.</summary>
    private static FrameworkElement Label(SankeyNodeView node)
    {
        var text = new System.Windows.Controls.TextBlock
        {
            FontSize = 12,
            MaxWidth = SankeyView.LabelSpace - 8,
            TextTrimming = TextTrimming.CharacterEllipsis,
            ToolTip = BreakdownToolTip(SankeyView.NodeToolTip(node.Node)),
        };
        text.Inlines.Add(new System.Windows.Documents.Run(node.Node.Node.Label));
        var amount = new System.Windows.Documents.Run("  " + MoneyFormat.Format(node.Node.Value)) { FontSize = 11 };
        amount.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "TextFillColorSecondaryBrush");
        text.Inlines.Add(amount);
        text.SetResourceReference(System.Windows.Controls.TextBlock.ForegroundProperty, "TextFillColorPrimaryBrush");
        text.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(text, node.Bounds.Right + 6);
        Canvas.SetTop(text, node.Bounds.Y + (node.Bounds.Height - text.DesiredSize.Height) / 2);
        return text;
    }

    private void OnMouseWheel(object sender, MouseWheelEventArgs e)
    {
        if (Diagram is null)
        {
            return;
        }
        e.Handled = true;
        if ((Keyboard.Modifiers & ModifierKeys.Control) == 0)
        {
            PassWheelToPage(e);
            return;
        }
        var factor = e.Delta > 0 ? ZoomStep : 1 / ZoomStep;
        var (zoom, offsetX, offsetY) = SankeyView.ZoomAt(_zoom, factor, e.GetPosition(_scroll), _scroll.HorizontalOffset, _scroll.VerticalOffset);
        if (zoom == _zoom)
        {
            return;
        }
        _zoom = zoom;
        Redraw();
        _scroll.UpdateLayout();
        _scroll.ScrollToHorizontalOffset(offsetX);
        _scroll.ScrollToVerticalOffset(offsetY);
    }

    /// <summary>
    /// Ohne Strg gehört das Mausrad der Seite. Der innere ScrollViewer würde es sonst selbst verbrauchen, auch wenn er nichts zu
    /// scrollen hat – deshalb hier abfangen und am Diagramm neu auslösen, von wo es zur Seite hochsteigt.
    /// </summary>
    private void PassWheelToPage(MouseWheelEventArgs e) =>
        RaiseEvent(new MouseWheelEventArgs(e.MouseDevice, e.Timestamp, e.Delta) { RoutedEvent = MouseWheelEvent, Source = this });

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ClickCount == 2)
        {
            ResetZoom();
            return;
        }
        if (_zoom > SankeyView.MinZoom)
        {
            _dragFrom = e.GetPosition(_scroll);
            _canvas.CaptureMouse();
            _canvas.Cursor = Cursors.SizeAll;
        }
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        if (_dragFrom is not { } from)
        {
            return;
        }
        var now = e.GetPosition(_scroll);
        _scroll.ScrollToHorizontalOffset(_scroll.HorizontalOffset - (now.X - from.X));
        _scroll.ScrollToVerticalOffset(_scroll.VerticalOffset - (now.Y - from.Y));
        _dragFrom = now;
    }

    private void EndDrag()
    {
        _dragFrom = null;
        _canvas.Cursor = null;
        _canvas.ReleaseMouseCapture();
    }
}
