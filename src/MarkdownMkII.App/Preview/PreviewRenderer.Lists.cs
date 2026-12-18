using MarkdownMkII.Core.Preview;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
    private UIElement RenderList(ListBlockIr list, EditorViewModel? editor)
    {
        var panel = new StackPanel { Spacing = 6 };
        var number = list.StartNumber;
        foreach (var item in list.Items)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            FrameworkElement marker;
            if (item.Checked is { } check)
            {
                // Embedded source lines belong to another document; edit it via the embed header.
                var box = new CheckBox { IsChecked = check, MinWidth = 32, IsEnabled = editor is not null && embeddedDocumentPath is null };
                var line = item.SourceLine;
                var (note, text) = (renderedNote, renderedText);
                box.Click += (_, _) =>
                {
                    if (editor is null)
                    {
                        return;
                    }

                    // SetTaskChecked maps the line from the note's last parse to the current text: right only for the parse drawn here.
                    if (!ReferenceEquals(editor.CurrentNote, note) || !PreviewSnapshot.MatchesParse(text, note?.Parsed?.Text))
                    {
                        box.IsChecked = check;
                        editor.RefreshPreviewNow();
                        return;
                    }

                    editor.SetTaskChecked(line, box.IsChecked == true);
                };
                marker = box;
            }
            else
            {
                marker = new TextBlock
                {
                    Text = list.Ordered ? list.Marker(number) : "•",
                    FontSize = BodySize,
                    Margin = new Thickness(0, 2, 8, 0),
                    MinWidth = 24
                };
            }

            number++;

            var content = new StackPanel { Spacing = 6 };
            foreach (var child in item.Children)
            {
                content.Children.Add(RenderBlock(child, editor));
            }

            Grid.SetColumn(content, 1);
            row.Children.Add(marker);
            row.Children.Add(content);
            panel.Children.Add(row);
        }

        return panel;
    }

    private UIElement RenderDefinitions(DefinitionListIr list, EditorViewModel? editor)
    {
        var stack = new StackPanel { Spacing = 8 };
        foreach (var item in list.Items)
        {
            var term = new RichTextBlock { IsTextSelectionEnabled = selectable, FontSize = BodySize };
            var p = new Paragraph { FontWeight = Microsoft.UI.Text.FontWeights.SemiBold };
            AddInlines(p.Inlines, item.Term, editor);
            term.Blocks.Add(p);
            stack.Children.Add(term);
            foreach (var definition in item.Definitions)
            {
                stack.Children.Add(RenderBlock(definition, editor));
            }
        }

        return stack;
    }
}
