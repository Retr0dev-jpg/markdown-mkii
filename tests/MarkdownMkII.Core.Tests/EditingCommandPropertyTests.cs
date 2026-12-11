using MarkdownMkII.Core.Editor;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class EditingCommandPropertyTests
{
    public static TheoryData<string> Documents => new()
    {
        "",
        "plain",
        "x\ny\n",
        "# Title\n\nPara one\nline two\n\n- a\n  - b\n\n```\n# code\n```\n",
        "# Title\r\n\r\nPara \"one\" -- two\r\n- [ ] task\r\n> quote\r\n",
        "1. a\n2. b\n\n| x | y |\n| --- | --- |\n| 1 | 2 |\n<!-- note -->\n😀 end",
    };

    private static readonly Func<string, int, int, EditResult>[] Commands =
    [
        MarkdownEditing.ToggleBold,
        MarkdownEditing.ToggleItalic,
        (t, s, l) => MarkdownEditing.ToggleHeading(t, s, l, 2),
        (t, s, l) => MarkdownEditing.ShiftHeadingLevel(t, s, l, 1),
        (t, s, l) => MarkdownEditing.ToggleList(t, s, l, true),
        (t, s, l) => MarkdownEditing.ToggleList(t, s, l, false),
        MarkdownEditing.ToggleTaskItem,
        (t, s, l) => MarkdownEditing.SetTasksChecked(t, s, l, true),
        MarkdownEditing.ToggleQuote,
        MarkdownEditing.UnnestQuote,
        (t, s, l) => MarkdownEditing.MoveLines(t, s, l, 1),
        (t, s, l) => MarkdownEditing.MoveLines(t, s, l, -1),
        MarkdownEditing.SortSelectedLines,
        MarkdownEditing.ReverseSelectedLines,
        MarkdownEditing.JoinLines,
        (t, s, l) => MarkdownEditing.ReflowParagraph(t, s, l, 20),
        MarkdownEditing.ToggleHtmlComment,
        MarkdownEditing.InsertFootnote,
        (t, s, _) => MarkdownEditing.InsertHorizontalRule(t, s),
        (t, s, l) => MarkdownEditing.InsertMermaid(t, s, l, "sequence"),
        (t, s, l) => MarkdownEditing.InsertLink(t, s, l, "https://example.com", label: "a]b"),
        (t, s, _) => MarkdownEditing.InsertTableOfContents(t, s, "TOC"),
        (t, s, _) => MarkdownEditing.ContinueBlockOnEnter(t, s) ?? new EditResult(t, s, 0),
        (t, s, _) => MarkdownEditing.ToggleTaskAtCaret(t, s) ?? new EditResult(t, s, 0),
        (t, s, l) => MarkdownEditing.InsertBlockId(t, s, l, "id"),
        (t, s, _) => MarkdownEditing.RenameHeading(t, s, "Renamed")?.Result ?? new EditResult(t, s, 0),
        (t, _, _) => MarkdownEditing.ApplyTypographer(t),
        (t, _, _) => MarkdownEditing.NumberHeadings(t),
        (t, _, _) => MarkdownEditing.FormatDocument(t),
        (t, _, _) => new EditResult(MarkdownEditing.StripTrailingWhitespace(t), 0, 0),
        (t, _, _) => MarkdownEditing.AssignMissingBlockIds(t) ?? new EditResult(t, 0, 0),
        (t, _, _) => MarkdownEditing.StripBlockIds(t) ?? new EditResult(t, 0, 0),
        (t, _, _) => MarkdownEditing.StripHtmlComments(t) ?? new EditResult(t, 0, 0),
    ];

    [Theory]
    [MemberData(nameof(Documents))]
    public void CommandsKeepTheSelectionInsideTheTextAndUndoRestoresIt(string text)
    {
        foreach (var command in Commands)
        {
            foreach (var (start, length) in new[] { (0, 0), (text.Length, 0), (0, text.Length), (text.Length / 2, 0) })
            {
                var result = command(text, start, length);
                Assert.InRange(result.SelectionStart, 0, result.Text.Length);
                Assert.InRange(result.SelectionLength, 0, result.Text.Length - result.SelectionStart);
                var mapped = MarkdownEditing.MapSelection(text, result.Text, start, length);
                Assert.InRange(mapped.SelectionStart, 0, mapped.Text.Length);
                Assert.InRange(mapped.SelectionLength, 0, mapped.Text.Length - mapped.SelectionStart);
                if (string.Equals(text, result.Text, StringComparison.Ordinal))
                {
                    continue;
                }

                var history = new TextUndoHistory();
                history.Record(text, result.Text, start, length, result.SelectionStart, result.SelectionLength);
                Assert.Equal(new EditResult(text, start, length), history.Undo(result.Text));
            }
        }
    }
}
