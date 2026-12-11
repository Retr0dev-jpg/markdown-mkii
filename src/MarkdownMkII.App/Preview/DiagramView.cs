using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services.Localization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using MkMermaid;
using MkMermaid.Scene;
using Windows.Foundation;
using FontStyle = Windows.UI.Text.FontStyle;
using TextDecorations = Windows.UI.Text.TextDecorations;
using XamlGeometry = Microsoft.UI.Xaml.Media.PathGeometry;
using XamlPath = Microsoft.UI.Xaml.Shapes.Path;

namespace MarkdownMkII.Preview;

/// <summary>Lays out MkMermaid diagrams with real text metrics and draws the scene as XAML shapes.</summary>
internal static class DiagramView
{
    private static readonly Lru<(string Source, bool Dark, double FontSize), DiagramScene> Scenes = new(64);

    /// <param name="selectable">Whether the source of a diagram with errors can be selected; off for protected notes.</param>
    public static FrameworkElement Render(DiagramBlockIr block, PreviewPalette palette, double fontSize, bool selectable)
    {
        var diagram = block.Diagram;
        var scene = diagram.Error is null
            ? Scenes.GetOrAdd((block.Source, palette.IsDark, fontSize), key => MermaidEngine.Layout(diagram, new MermaidOptions
            {
                Theme = key.Dark ? "dark" : "default",
                FontSize = key.FontSize,
                TextMeasurer = XamlTextMeasurer.Instance
            }))
            : null;
        if ((diagram.Error ?? scene?.Error) is { } error)
        {
            var detail = Strings.T("DiagramError_" + error.Code);
            if (error.Line > 0)
            {
                detail = Strings.Format(Strings.DefaultMap, "DiagramErrorLine", error.Line, detail);
            }

            // error.Message is MkMermaid's English text; the box already shows the localized code and line.
            return MathView.ErrorBox(Strings.T("DiagramErrorTitle"), detail, block.Source, palette, selectable);
        }

        var canvas = Draw(scene!);
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(canvas, diagram.AccessibleTitle ?? diagram.Title ?? block.Kind.ToString());
        if (diagram.AccessibleDescription is { } description)
        {
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetFullDescription(canvas, description);
        }

        return new Border
        {
            Background = palette.Brush("CardBackgroundFillColorDefaultBrush"),
            CornerRadius = new CornerRadius(8),
            Padding = new Thickness(12),
            Child = new ScrollViewer
            {
                Content = canvas,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalContentAlignment = HorizontalAlignment.Center
            }
        };
    }

    public static void Clear() => Scenes.Clear();

    private static Canvas Draw(DiagramScene scene)
    {
        var canvas = new Canvas { Width = Math.Max(1, scene.Width), Height = Math.Max(1, scene.Height), HorizontalAlignment = HorizontalAlignment.Center };
        if (scene.Background is { } background)
        {
            canvas.Background = MathView.Paint(background, new SolidColorBrush(Microsoft.UI.Colors.Transparent));
        }

        foreach (var item in scene.Items)
        {
            switch (item)
            {
                case ShapeItem shape when !shape.Geometry.IsEmpty:
                    canvas.Children.Add(Shape(shape));
                    break;
                case MkMermaid.Scene.TextItem text when text.Runs.Count > 0:
                    canvas.Children.Add(Text(text));
                    break;
            }
        }

        return canvas;
    }

    private static XamlPath Shape(ShapeItem shape)
    {
        var path = new XamlPath
        {
            Data = Geometry(shape.Geometry),
            Fill = Solid(shape.Fill),
            StrokeThickness = shape.StrokeWidth,
            Opacity = Math.Clamp(shape.Opacity, 0, 1),
            StrokeLineJoin = PenLineJoin.Round
        };
        if (shape.StrokeGradient is { } gradient)
        {
            var brush = new LinearGradientBrush
            {
                MappingMode = BrushMappingMode.Absolute,
                StartPoint = new Point(gradient.X1, gradient.Y1),
                EndPoint = new Point(gradient.X2, gradient.Y2)
            };
            brush.GradientStops.Add(new GradientStop { Offset = 0, Color = Color(gradient.From) });
            brush.GradientStops.Add(new GradientStop { Offset = 1, Color = Color(gradient.To) });
            path.Stroke = brush;
        }
        else
        {
            path.Stroke = Solid(shape.Stroke);
        }

        // XAML dash lengths are multiples of the stroke width; the scene's are pixels.
        if (shape.Dash is { Count: > 0 } dash && shape.StrokeWidth > 0)
        {
            var pattern = new DoubleCollection();
            foreach (var length in dash)
            {
                pattern.Add(length / shape.StrokeWidth);
            }

            path.StrokeDashArray = pattern;
        }

        return path;
    }

    private static XamlGeometry Geometry(MkMermaid.Scene.PathGeometry source)
    {
        var geometry = new XamlGeometry { FillRule = FillRule.Nonzero };
        PathFigure? figure = null;
        foreach (var c in source.Commands)
        {
            switch (c.Kind)
            {
                case PathCommandKind.MoveTo:
                    figure = new PathFigure { StartPoint = new Point(c.X, c.Y), IsFilled = true };
                    geometry.Figures.Add(figure);
                    break;
                case PathCommandKind.LineTo when figure is not null:
                    figure.Segments.Add(new LineSegment { Point = new Point(c.X, c.Y) });
                    break;
                case PathCommandKind.CubicTo when figure is not null:
                    figure.Segments.Add(new BezierSegment { Point1 = new Point(c.X1, c.Y1), Point2 = new Point(c.X2, c.Y2), Point3 = new Point(c.X, c.Y) });
                    break;
                case PathCommandKind.Close when figure is not null:
                    figure.IsClosed = true;
                    break;
            }
        }

        return geometry;
    }

    private static TextBlock Text(MkMermaid.Scene.TextItem item)
    {
        var block = XamlTextMeasurer.Instance.Create(string.Empty, item.FontSize, false, false);
        block.Foreground = Solid(item.Color);
        foreach (var run in item.Runs)
        {
            var inline = new Run
            {
                Text = run.Text,
                FontWeight = run.Bold ? FontWeights.Bold : FontWeights.Normal,
                FontStyle = run.Italic ? FontStyle.Italic : FontStyle.Normal
            };
            var decorations = (run.Underline ? TextDecorations.Underline : TextDecorations.None) |
                              (run.Strike ? TextDecorations.Strikethrough : TextDecorations.None);
            if (decorations != TextDecorations.None)
            {
                inline.TextDecorations = decorations;
            }

            block.Inlines.Add(inline);
        }

        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        var width = block.DesiredSize.Width;
        var shift = item.Anchor switch
        {
            TextAnchor.Middle => width / 2,
            TextAnchor.End => width,
            _ => 0
        };
        var baseline = block.BaselineOffset;
        Canvas.SetLeft(block, item.X - shift);
        Canvas.SetTop(block, item.Y - baseline);
        if (item.Rotation != 0)
        {
            block.RenderTransform = new RotateTransform { Angle = item.Rotation, CenterX = shift, CenterY = baseline };
        }

        return block;
    }

    private static Brush? Solid(string? color) => color is not null && MathView.TryParse(color, out var parsed) ? new SolidColorBrush(parsed) : null;

    private static Windows.UI.Color Color(string color) => MathView.TryParse(color, out var parsed) ? parsed : Microsoft.UI.Colors.Black;
}
