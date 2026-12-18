using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services.Localization;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
    private UIElement RenderTable(TableBlockIr table, EditorViewModel? editor)
    {
        var grid = new Grid();
        var columns = Math.Min(PreviewBuilder.MaxTableColumns, table.Grid.TotalColumns);
        for (var c = 0; c < columns; c++)
        {
            grid.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
        }

        var rowIndex = 0;
        void AddRow(IReadOnlyList<IReadOnlyList<IReadOnlyList<PreviewInline>>> source, bool header)
        {
            foreach (var row in source)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                for (var c = 0; c < Math.Min(columns, row.Count); c++)
                {
                    var cell = new Border
                    {
                        BorderBrush = palette.Brush("DividerStrokeColorDefaultBrush"),
                        BorderThickness = new Thickness(0, 0, 1, 1),
                        Padding = new Thickness(8, 4, 8, 4)
                    };
                    var text = new RichTextBlock { IsTextSelectionEnabled = selectable, FontSize = BodySize };
                    var p = new Paragraph();
                    if (header)
                    {
                        p.FontWeight = Microsoft.UI.Text.FontWeights.SemiBold;
                    }

                    if (c < table.Grid.Alignments.Count)
                    {
                        p.TextAlignment = table.Grid.Alignments[c] switch
                        {
                            TableAlignment.Center => TextAlignment.Center,
                            TableAlignment.Right => TextAlignment.Right,
                            _ => TextAlignment.Left
                        };
                    }

                    AddInlines(p.Inlines, row[c], editor);
                    text.Blocks.Add(p);
                    cell.Child = text;
                    Grid.SetRow(cell, rowIndex);
                    Grid.SetColumn(cell, c);
                    grid.Children.Add(cell);
                }

                rowIndex++;
            }
        }

        AddRow(table.Grid.Header, true);
        AddRow(table.Grid.Rows, false);
        var scroller = new ScrollViewer
        {
            Content = grid,
            HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
            VerticalScrollBarVisibility = ScrollBarVisibility.Disabled
        };
        if (table.Grid.Truncated)
        {
            var stack = new StackPanel();
            stack.Children.Add(scroller);
            stack.Children.Add(new TextBlock
            {
                Text = Strings.Format(Strings.DefaultMap, "TableTruncated", table.Grid.TotalRows, table.Grid.TotalColumns),
                FontSize = BodySize,
                Opacity = 0.7,
                Margin = new Thickness(0, 8, 0, 0)
            });
            return stack;
        }

        return scroller;
    }
}
