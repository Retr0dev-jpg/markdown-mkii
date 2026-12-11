using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MkMermaid.Layout;
using Point = Windows.Foundation.Point;

namespace MarkdownMkII.Preview;

/// <summary>Link graph of the outline pane: notes as clickable boxes, links as routed lines.</summary>
internal static class NoteGraphView
{
    private const double FontSize = 12;
    private const double NodeHeight = 28;
    private const double MaxNodeWidth = 160;

    public static UIElement Render(IReadOnlyDictionary<string, string> nodes, IReadOnlyList<(string From, string To)> edges, Action<string> onNodeClick)
    {
        var graph = new LayeredGraph { Direction = LayoutDirection.LeftToRight, NodeSpacing = 12, RankSpacing = 36 };
        foreach (var (id, title) in nodes)
        {
            var width = XamlTextMeasurer.Instance.Measure(title, FontSize, false, false).Width + 16;
            graph.AddNode(id, Math.Clamp(width, 48, MaxNodeWidth), NodeHeight);
        }

        foreach (var (from, to) in edges)
        {
            if (from != to && graph.Contains(from) && graph.Contains(to))
            {
                graph.AddEdge(from, to);
            }
        }

        var layout = LayeredLayout.Compute(graph);
        var canvas = new Canvas { Width = Math.Max(8, layout.Width), Height = Math.Max(8, layout.Height) };
        var palette = PreviewPalette.Current();
        var stroke = palette.Brush("AccentFillColorDefaultBrush");
        foreach (var edge in layout.Edges)
        {
            var points = LayeredLayout.Clip(edge.Points, layout.Nodes[edge.From].Bounds, layout.Nodes[edge.To].Bounds);
            var line = new Microsoft.UI.Xaml.Shapes.Polyline { Stroke = stroke, StrokeThickness = 1.25 };
            foreach (var point in points)
            {
                line.Points.Add(new Point(point.X, point.Y));
            }

            canvas.Children.Add(line);
            if (points.Count >= 2)
            {
                canvas.Children.Add(Arrow(points[^2], points[^1], stroke));
            }
        }

        var fill = palette.Brush("CardBackgroundFillColorDefaultBrush");
        foreach (var node in layout.Nodes.Values)
        {
            var id = node.Id;
            var body = new Border
            {
                Width = node.Bounds.Width,
                Height = node.Bounds.Height,
                Background = fill,
                BorderBrush = stroke,
                BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(6),
                Child = new TextBlock
                {
                    Text = nodes[id],
                    FontSize = FontSize,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(6, 0, 6, 0)
                },
                Tag = id
            };
            ToolTipService.SetToolTip(body, nodes[id]);
            Canvas.SetLeft(body, node.Bounds.X);
            Canvas.SetTop(body, node.Bounds.Y);
            body.Tapped += (_, _) => onNodeClick(id);
            canvas.Children.Add(body);
        }

        return canvas;
    }

    private static Microsoft.UI.Xaml.Shapes.Polygon Arrow(MkMermaid.Layout.Point from, MkMermaid.Layout.Point tip, Brush fill)
    {
        var angle = Math.Atan2(tip.Y - from.Y, tip.X - from.X);
        const double length = 7;
        const double spread = 0.45;
        var arrow = new Microsoft.UI.Xaml.Shapes.Polygon { Fill = fill };
        arrow.Points.Add(new Point(tip.X, tip.Y));
        arrow.Points.Add(new Point(tip.X - length * Math.Cos(angle - spread), tip.Y - length * Math.Sin(angle - spread)));
        arrow.Points.Add(new Point(tip.X - length * Math.Cos(angle + spread), tip.Y - length * Math.Sin(angle + spread)));
        return arrow;
    }
}
