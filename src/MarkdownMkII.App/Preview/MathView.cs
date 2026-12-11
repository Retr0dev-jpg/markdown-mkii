using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services.Localization;
using Microsoft.UI.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Media;
using MkTeX;
using MkTeX.Fonts;
using Windows.Foundation;
using FontStyle = Windows.UI.Text.FontStyle;
using XamlPath = Microsoft.UI.Xaml.Shapes.Path;

namespace MarkdownMkII.Preview;

/// <summary>Draws MkTeX layouts as XAML. Layouts carry no theme colors, so a theme change only redraws.</summary>
internal static class MathView
{
    /// <summary>Inline formula; the negative bottom margin puts its baseline on the text baseline.</summary>
    public static FrameworkElement Inline(string expression, MathLayout layout, double fontSize, PreviewPalette palette)
    {
        if (layout.Error is { } error)
        {
            return new TextBlock
            {
                Text = expression,
                FontFamily = new FontFamily("Cascadia Code"),
                FontSize = fontSize,
                Foreground = palette.Brush("SystemFillColorCriticalBrush"),
                IsTextScaleFactorEnabled = false
            }.WithTip(Describe(error));
        }

        var scale = fontSize / RenderCache.MathFontSize;
        var canvas = Draw(layout, scale, palette.Brush("TextFillColorPrimaryBrush"));
        canvas.Margin = new Thickness(0, 0, 0, -layout.Depth * scale);
        ToolTipService.SetToolTip(canvas, expression);
        AutomationName(canvas, expression);
        return canvas;
    }

    /// <summary>Display formula centered in the column, with its \tag at the right margin.</summary>
    public static FrameworkElement Block(string expression, MathLayout layout, double fontSize, PreviewPalette palette)
    {
        if (layout.Error is { } error)
        {
            return ErrorBox(Strings.T("MathErrorTitle"), Describe(error), expression, palette);
        }

        var scale = fontSize / RenderCache.MathFontSize;
        var grid = new Grid { HorizontalAlignment = HorizontalAlignment.Stretch };
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
        grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        var foreground = palette.Brush("TextFillColorPrimaryBrush");
        var formula = Draw(layout, scale, foreground);
        formula.VerticalAlignment = VerticalAlignment.Center;
        AutomationName(formula, expression);
        Grid.SetColumn(formula, 1);
        grid.Children.Add(formula);
        if (layout.Tag is { } tag)
        {
            var tagView = Draw(tag, scale, foreground);
            tagView.HorizontalAlignment = HorizontalAlignment.Right;
            tagView.VerticalAlignment = VerticalAlignment.Center;
            Grid.SetColumn(tagView, 2);
            grid.Children.Add(tagView);
        }

        return new ScrollViewer
        {
            Content = grid,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
            Padding = new Thickness(0, 4, 0, 4)
        };
    }

    public static string Describe(MathError error) =>
        Strings.Format(Strings.DefaultMap, "MathErrorAt", Strings.T("MathError_" + error.Code), error.Position + 1);

    public static Border ErrorBox(string title, string detail, string source, PreviewPalette palette)
    {
        var stack = new StackPanel { Spacing = 4 };
        stack.Children.Add(new TextBlock { Text = title, FontWeight = FontWeights.SemiBold, Foreground = palette.Brush("SystemFillColorCriticalBrush") });
        stack.Children.Add(new TextBlock { Text = detail, TextWrapping = TextWrapping.Wrap });
        stack.Children.Add(new TextBlock
        {
            Text = source,
            FontFamily = new FontFamily("Cascadia Code"),
            Opacity = 0.75,
            TextWrapping = TextWrapping.Wrap,
            MaxLines = 6,
            TextTrimming = TextTrimming.CharacterEllipsis,
            IsTextSelectionEnabled = true
        });
        return new Border
        {
            Background = palette.Brush("SystemFillColorCriticalBackgroundBrush"),
            BorderBrush = palette.Brush("SystemFillColorCriticalBrush"),
            BorderThickness = new Thickness(1),
            CornerRadius = new CornerRadius(6),
            Padding = new Thickness(12, 8, 12, 8),
            Child = stack
        };
    }

    private static Canvas Draw(MathLayout layout, double scale, Brush foreground)
    {
        var canvas = new Canvas
        {
            Width = Math.Max(1, layout.Width * scale),
            Height = Math.Max(1, layout.TotalHeight * scale),
            IsHitTestVisible = true
        };
        var fills = new Dictionary<string, PathGeometry>(StringComparer.Ordinal);
        PathGeometry Fill(string? color)
        {
            var key = color ?? string.Empty;
            if (!fills.TryGetValue(key, out var geometry))
            {
                geometry = new PathGeometry { FillRule = FillRule.Nonzero };
                fills[key] = geometry;
            }

            return geometry;
        }

        foreach (var item in layout.Items)
        {
            switch (item)
            {
                case GlyphItem g:
                    AddGlyph(Fill(g.Color), layout.Font.Outline(g.Glyph), g.X * scale, g.Y * scale, g.Size * scale);
                    break;
                case RuleItem r:
                    AddRect(Fill(r.Color), r.X * scale, r.Y * scale, r.Width * scale, r.Height * scale);
                    break;
                case LineItem l:
                    canvas.Children.Add(new Microsoft.UI.Xaml.Shapes.Line
                    {
                        X1 = l.X1 * scale, Y1 = l.Y1 * scale, X2 = l.X2 * scale, Y2 = l.Y2 * scale,
                        StrokeThickness = Math.Max(0.5, l.Thickness * scale),
                        StrokeStartLineCap = PenLineCap.Round,
                        StrokeEndLineCap = PenLineCap.Round,
                        Stroke = Paint(l.Color, foreground)
                    });
                    break;
                case FrameItem f:
                    canvas.Children.Add(Frame(f, scale, foreground));
                    break;
                case MkTeX.TextItem t:
                    canvas.Children.Add(Text(t, scale, foreground));
                    break;
            }
        }

        foreach (var (color, geometry) in fills)
        {
            canvas.Children.Add(new XamlPath { Data = geometry, Fill = Paint(color.Length == 0 ? null : color, foreground) });
        }

        return canvas;
    }

    /// <summary>Glyph outlines are in em units with y up; the origin goes on the baseline at (x, y).</summary>
    private static void AddGlyph(PathGeometry target, GlyphOutline outline, double x, double y, double size)
    {
        PathFigure? figure = null;
        Point P(double px, double py) => new(x + px * size, y - py * size);
        foreach (var c in outline.Commands)
        {
            switch (c.Verb)
            {
                case PathVerb.MoveTo:
                    figure = new PathFigure { StartPoint = P(c.X, c.Y), IsClosed = true, IsFilled = true };
                    target.Figures.Add(figure);
                    break;
                case PathVerb.LineTo when figure is not null:
                    figure.Segments.Add(new LineSegment { Point = P(c.X, c.Y) });
                    break;
                case PathVerb.QuadTo when figure is not null:
                    figure.Segments.Add(new QuadraticBezierSegment { Point1 = P(c.X1, c.Y1), Point2 = P(c.X, c.Y) });
                    break;
                case PathVerb.Close:
                    figure = null;
                    break;
            }
        }
    }

    private static void AddRect(PathGeometry target, double x, double y, double width, double height)
    {
        // Thin rules (fraction bars) vanish below one device pixel.
        height = Math.Max(height, 0.75);
        var figure = new PathFigure { StartPoint = new Point(x, y), IsClosed = true, IsFilled = true };
        figure.Segments.Add(new LineSegment { Point = new Point(x + width, y) });
        figure.Segments.Add(new LineSegment { Point = new Point(x + width, y + height) });
        figure.Segments.Add(new LineSegment { Point = new Point(x, y + height) });
        target.Figures.Add(figure);
    }

    private static Microsoft.UI.Xaml.Shapes.Rectangle Frame(FrameItem f, double scale, Brush foreground)
    {
        var rect = new Microsoft.UI.Xaml.Shapes.Rectangle
        {
            Width = Math.Max(0, f.Width * scale),
            Height = Math.Max(0, f.Height * scale),
            Fill = f.Fill is null ? null : Paint(f.Fill, foreground),
            Stroke = f.Stroked ? Paint(f.Stroke, foreground) : null,
            StrokeThickness = f.Stroked ? Math.Max(0.5, f.Thickness * scale) : 0
        };
        Canvas.SetLeft(rect, f.X * scale);
        Canvas.SetTop(rect, f.Y * scale);
        return rect;
    }

    private static TextBlock Text(MkTeX.TextItem t, double scale, Brush foreground)
    {
        var block = new TextBlock
        {
            Text = t.Text,
            FontFamily = new FontFamily("Cambria Math"),
            FontSize = Math.Max(1, t.Size * scale),
            FontWeight = t.Bold ? FontWeights.Bold : FontWeights.Normal,
            FontStyle = t.Italic ? FontStyle.Italic : FontStyle.Normal,
            Foreground = Paint(t.Color, foreground),
            IsTextScaleFactorEnabled = false
        };
        block.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
        Canvas.SetLeft(block, t.X * scale);
        Canvas.SetTop(block, t.Y * scale - block.BaselineOffset);
        return block;
    }

    internal static Brush Paint(string? color, Brush fallback) =>
        color is not null && TryParse(color, out var parsed) ? new SolidColorBrush(parsed) : fallback;

    /// <summary>#RGB, #RRGGBB or #RRGGBBAA, as written by both libraries.</summary>
    internal static bool TryParse(string text, out Windows.UI.Color color)
    {
        color = default;
        var hex = text.AsSpan().TrimStart('#');
        if (hex.Length == 3)
        {
            Span<char> wide = [hex[0], hex[0], hex[1], hex[1], hex[2], hex[2]];
            return TryParse("#" + new string(wide), out color);
        }

        if ((hex.Length != 6 && hex.Length != 8) || !uint.TryParse(hex, System.Globalization.NumberStyles.HexNumber, null, out var value))
        {
            return false;
        }

        if (hex.Length == 6)
        {
            value = (value << 8) | 0xFF;
        }

        color = Windows.UI.Color.FromArgb((byte)value, (byte)(value >> 24), (byte)(value >> 16), (byte)(value >> 8));
        return true;
    }

    private static void AutomationName(UIElement element, string name) =>
        Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(element, name);

    private static T WithTip<T>(this T element, string tip) where T : UIElement
    {
        ToolTipService.SetToolTip(element, tip);
        return element;
    }
}
