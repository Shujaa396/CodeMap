using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Shapes;
using CodeMap.Models;
using CodeMap.ViewModels;

namespace CodeMap.Controls;

public partial class DependencyGraphControl : UserControl
{
    private const double NodeWidth = 176;
    private const double NodeHeight = 62;
    private readonly ScaleTransform _scaleTransform = new(1, 1);
    private readonly TranslateTransform _translateTransform = new(24, 24);
    private Point _lastPanPoint;
    private bool _isPanning;

    public static readonly DependencyProperty GraphViewModelProperty = DependencyProperty.Register(
        nameof(GraphViewModel),
        typeof(GraphViewModel),
        typeof(DependencyGraphControl),
        new FrameworkPropertyMetadata(null, OnGraphViewModelChanged));

    public DependencyGraphControl()
    {
        InitializeComponent();
        var transforms = new TransformGroup();
        transforms.Children.Add(_scaleTransform);
        transforms.Children.Add(_translateTransform);
        GraphCanvas.RenderTransform = transforms;
        GraphCanvas.RenderTransformOrigin = new Point(0, 0);
        Loaded += (_, _) => RenderGraph();
    }

    public GraphViewModel? GraphViewModel
    {
        get => (GraphViewModel?)GetValue(GraphViewModelProperty);
        set => SetValue(GraphViewModelProperty, value);
    }

    private static void OnGraphViewModelChanged(DependencyObject dependencyObject, DependencyPropertyChangedEventArgs eventArgs)
    {
        var control = (DependencyGraphControl)dependencyObject;
        if (eventArgs.OldValue is GraphViewModel oldViewModel)
        {
            oldViewModel.GraphUpdated -= control.OnGraphUpdated;
            oldViewModel.ResetViewRequested -= control.OnResetViewRequested;
        }

        if (eventArgs.NewValue is GraphViewModel newViewModel)
        {
            newViewModel.GraphUpdated += control.OnGraphUpdated;
            newViewModel.ResetViewRequested += control.OnResetViewRequested;
        }

        control.RenderGraph();
    }

    private void OnGraphUpdated(object? sender, EventArgs eventArgs) => RenderGraph();

    private void OnResetViewRequested(object? sender, EventArgs eventArgs)
    {
        _scaleTransform.ScaleX = 1;
        _scaleTransform.ScaleY = 1;
        _translateTransform.X = 24;
        _translateTransform.Y = 24;
    }

    private void RenderGraph()
    {
        if (!IsLoaded || GraphViewModel is null)
        {
            return;
        }

        GraphCanvas.Children.Clear();
        GraphCanvas.Width = GraphViewModel.CanvasWidth;
        GraphCanvas.Height = GraphViewModel.CanvasHeight;
        var nodes = GraphViewModel.VisibleNodes.ToDictionary(node => node.Id, StringComparer.Ordinal);

        foreach (var edge in GraphViewModel.GraphEdges)
        {
            if (!nodes.TryGetValue(edge.SourceComponentId, out var source) ||
                !nodes.TryGetValue(edge.TargetComponentId, out var target))
            {
                continue;
            }

            DrawEdge(edge, source, target);
        }

        foreach (var node in GraphViewModel.VisibleNodes)
        {
            DrawNode(node);
        }
    }

    private void DrawEdge(DependencyEdge edge, GraphNodeViewModel source, GraphNodeViewModel target)
    {
        var selectedId = GraphViewModel?.SelectedNode?.Id;
        var isOutgoing = selectedId is not null && edge.SourceComponentId == selectedId;
        var isIncoming = selectedId is not null && edge.TargetComponentId == selectedId;
        var isAlgorithmHighlighted = GraphViewModel?.IsAlgorithmEdgeHighlighted(edge) == true;
        var highlighted = isOutgoing || isIncoming || isAlgorithmHighlighted;
        var color = isOutgoing ? Color.FromRgb(71, 214, 231) :
            isIncoming ? Color.FromRgb(164, 129, 238) :
            isAlgorithmHighlighted ? Color.FromRgb(240, 190, 96) : edge.RelationshipType switch
        {
            "Inheritance" => Color.FromRgb(91, 147, 226),
            "Implementation" => Color.FromRgb(83, 207, 176),
            _ => edge.IsSemanticallyResolved ? Color.FromRgb(103, 128, 160) : Color.FromRgb(118, 108, 139)
        };
        var stroke = new SolidColorBrush(color);
        var isSelfLoop = source.Id == target.Id;
        var start = isSelfLoop
            ? new Point(source.X + NodeWidth + 2, source.Y + 18)
            : new Point(source.X + NodeWidth / 2, source.Y + NodeHeight / 2);
        var end = isSelfLoop
            ? new Point(target.X + NodeWidth + 2, target.Y + 44)
            : new Point(target.X + NodeWidth / 2, target.Y + NodeHeight / 2);
        var deltaX = end.X - start.X;
        var deltaY = end.Y - start.Y;
        var length = Math.Max(1, Math.Sqrt(deltaX * deltaX + deltaY * deltaY));
        var unitX = deltaX / length;
        var unitY = deltaY / length;
        var startPoint = isSelfLoop ? start : new Point(start.X + unitX * NodeWidth * 0.44, start.Y + unitY * NodeHeight * 0.35);
        var endPoint = isSelfLoop ? end : new Point(end.X - unitX * (NodeWidth * 0.44 + 9), end.Y - unitY * (NodeHeight * 0.35 + 9));
        var controlOffset = Math.Min(36, length * 0.12);
        var control1 = isSelfLoop
            ? new Point(startPoint.X + 38, startPoint.Y - 22)
            : new Point((startPoint.X + endPoint.X) / 2 - unitY * controlOffset, (startPoint.Y + endPoint.Y) / 2 + unitX * controlOffset);
        var control2 = isSelfLoop
            ? new Point(endPoint.X + 38, endPoint.Y + 22)
            : new Point((startPoint.X + endPoint.X) / 2 - unitY * controlOffset, (startPoint.Y + endPoint.Y) / 2 + unitX * controlOffset);
        var tangentX = isSelfLoop ? endPoint.X - control2.X : unitX;
        var tangentY = isSelfLoop ? endPoint.Y - control2.Y : unitY;
        var tangentLength = Math.Max(1, Math.Sqrt(tangentX * tangentX + tangentY * tangentY));
        tangentX /= tangentLength;
        tangentY /= tangentLength;
        var perpendicularX = -tangentY;
        var perpendicularY = tangentX;
        var arrowBase = new Point(endPoint.X - tangentX * 9, endPoint.Y - tangentY * 9);
        var arrowLeft = new Point(arrowBase.X + perpendicularX * 4.5, arrowBase.Y + perpendicularY * 4.5);
        var arrowRight = new Point(arrowBase.X - perpendicularX * 4.5, arrowBase.Y - perpendicularY * 4.5);

        var geometry = new StreamGeometry();
        using (var context = geometry.Open())
        {
            context.BeginFigure(startPoint, isFilled: false, isClosed: false);
            context.BezierTo(control1, control2, endPoint, isStroked: true, isSmoothJoin: true);
            context.BeginFigure(endPoint, isFilled: true, isClosed: true);
            context.LineTo(arrowLeft, isStroked: true, isSmoothJoin: true);
            context.LineTo(arrowRight, isStroked: true, isSmoothJoin: true);
        }

        geometry.Freeze();
        var path = new Path
        {
            Data = geometry,
            Stroke = stroke,
            Fill = stroke,
            StrokeThickness = highlighted ? 2.2 : 1.15,
            StrokeDashArray = edge.IsSemanticallyResolved ? null : new DoubleCollection { 3, 3 },
            Opacity = GraphViewModel?.SelectedNode is null || highlighted ? 0.82 : 0.22,
            IsHitTestVisible = false,
            ToolTip = $"{edge.RelationshipType} · {(edge.IsSemanticallyResolved ? "Roslyn resolved" : "syntax inferred")}\n{edge.SourceFile}:{edge.LineNumber}"
        };
        Canvas.SetZIndex(path, 0);
        GraphCanvas.Children.Add(path);
    }

    private void DrawNode(GraphNodeViewModel node)
    {
        var (background, border) = node.Kind switch
        {
            ComponentKind.Interface => (Color.FromRgb(19, 52, 58), Color.FromRgb(65, 191, 188)),
            ComponentKind.Struct => (Color.FromRgb(45, 37, 68), Color.FromRgb(152, 126, 212)),
            ComponentKind.Enum => (Color.FromRgb(58, 45, 34), Color.FromRgb(211, 157, 85)),
            _ => (Color.FromRgb(22, 43, 68), Color.FromRgb(74, 145, 216))
        };

        var borderColor = node.IsSelected ? Color.FromRgb(87, 224, 238) :
            node.IsOutgoingHighlighted ? Color.FromRgb(71, 214, 231) :
            node.IsIncomingHighlighted ? Color.FromRgb(164, 129, 238) :
            node.IsAlgorithmHighlighted ? Color.FromRgb(240, 190, 96) :
            node.IsHighlighted ? Color.FromRgb(116, 204, 219) : border;
        var button = new Button
        {
            Width = NodeWidth,
            Height = NodeHeight,
            Padding = new Thickness(10, 7, 10, 6),
            Background = new SolidColorBrush(node.IsSelected ? Color.FromRgb(24, 58, 75) : background),
            BorderBrush = new SolidColorBrush(borderColor),
            BorderThickness = new Thickness(node.IsSelected ? 2 : 1),
            Cursor = Cursors.Hand,
            ToolTip = $"{node.FullyQualifiedName}\n{node.SourceFile}:{node.LineNumber}",
            Command = node.SelectCommand,
            Content = CreateNodeContent(node)
        };
        button.Template = CreateNodeButtonTemplate();
        Canvas.SetLeft(button, node.X);
        Canvas.SetTop(button, node.Y);
        Canvas.SetZIndex(button, 1);
        GraphCanvas.Children.Add(button);
    }

    private static object CreateNodeContent(GraphNodeViewModel node)
    {
        var stack = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
        stack.Children.Add(new TextBlock
        {
            Text = node.Name,
            Foreground = new SolidColorBrush(Color.FromRgb(230, 238, 248)),
            FontWeight = FontWeights.SemiBold,
            FontSize = 11,
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        stack.Children.Add(new TextBlock
        {
            Text = $"{node.Kind} · {node.Namespace}",
            Foreground = new SolidColorBrush(Color.FromRgb(141, 161, 185)),
            FontSize = 9,
            Margin = new Thickness(0, 3, 0, 0),
            TextTrimming = TextTrimming.CharacterEllipsis
        });
        return stack;
    }

    private static ControlTemplate CreateNodeButtonTemplate()
    {
        var border = new FrameworkElementFactory(typeof(Border));
        border.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
        border.SetValue(Border.BorderBrushProperty, new TemplateBindingExtension(Control.BorderBrushProperty));
        border.SetValue(Border.BorderThicknessProperty, new TemplateBindingExtension(Control.BorderThicknessProperty));
        border.SetValue(Border.CornerRadiusProperty, new CornerRadius(8));
        border.SetValue(Border.PaddingProperty, new TemplateBindingExtension(Control.PaddingProperty));
        var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
        presenter.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Stretch);
        presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
        border.AppendChild(presenter);
        return new ControlTemplate(typeof(Button)) { VisualTree = border };
    }

    private void OnGraphCanvasMouseWheel(object sender, MouseWheelEventArgs eventArgs)
    {
        var pointer = eventArgs.GetPosition(this);
        var previousScale = _scaleTransform.ScaleX;
        var nextScale = Math.Clamp(previousScale * (eventArgs.Delta > 0 ? 1.12 : 1 / 1.12), 0.35, 2.8);
        var worldX = (pointer.X - _translateTransform.X) / previousScale;
        var worldY = (pointer.Y - _translateTransform.Y) / previousScale;
        _scaleTransform.ScaleX = nextScale;
        _scaleTransform.ScaleY = nextScale;
        _translateTransform.X = pointer.X - worldX * nextScale;
        _translateTransform.Y = pointer.Y - worldY * nextScale;
        eventArgs.Handled = true;
    }

    private void OnGraphCanvasMouseLeftButtonDown(object sender, MouseButtonEventArgs eventArgs)
    {
        if (!ReferenceEquals(eventArgs.OriginalSource, GraphCanvas))
        {
            return;
        }

        _isPanning = true;
        _lastPanPoint = eventArgs.GetPosition(this);
        GraphCanvas.CaptureMouse();
        Cursor = Cursors.SizeAll;
        eventArgs.Handled = true;
    }

    private void OnGraphCanvasMouseLeftButtonUp(object sender, MouseButtonEventArgs eventArgs)
    {
        if (!_isPanning)
        {
            return;
        }

        _isPanning = false;
        GraphCanvas.ReleaseMouseCapture();
        Cursor = Cursors.Arrow;
        eventArgs.Handled = true;
    }

    private void OnGraphCanvasMouseMove(object sender, MouseEventArgs eventArgs)
    {
        if (!_isPanning || eventArgs.LeftButton != MouseButtonState.Pressed)
        {
            return;
        }

        var current = eventArgs.GetPosition(this);
        _translateTransform.X += current.X - _lastPanPoint.X;
        _translateTransform.Y += current.Y - _lastPanPoint.Y;
        _lastPanPoint = current;
    }
}
