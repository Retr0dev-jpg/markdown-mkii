using MarkdownMkII.Editor;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class EditorContextTests
{
    [Theory]
    [InlineData("| A | B |\n|---|---|\n| x | y |", "x", true, false, false)]
    [InlineData("```md\n| A | B |\n|---|---|\n```", "A", false, false, false)]
    [InlineData("```md\n# Example\n- item\n```", "Example", false, false, false)]
    [InlineData("- first\n- second", "second", false, true, false)]
    [InlineData("## Heading\n\nBody", "Heading", false, false, true)]
    [InlineData("Heading\n=======\n\nBody", "Heading", false, false, true)]
    [InlineData("ordinary | prose", "prose", false, false, false)]
    public void UsesMarkdownStructureRatherThanPunctuation(string text, string selected, bool table, bool list, bool heading)
    {
        var context = EditorContext.Inspect(text, text.IndexOf(selected, StringComparison.Ordinal), selected.Length);
        Assert.Equal(new EditorContext(true, table, list, heading), context);
    }

    [Theory]
    // A caret at the end of a block's last line still belongs to it; the next line does not.
    [InlineData("## Heading\n\nBody", 10, false, false, true)]
    [InlineData("## Heading\n\nBody", 11, false, false, false)]
    [InlineData("| A | B |\n|---|---|\n| x | y |\n\nafter", 29, true, false, false)]
    [InlineData("| A | B |\n|---|---|\n| x | y |\n\nafter", 30, false, false, false)]
    [InlineData("| A | B |\n|---|---|\n| x | y |\n\nafter", 31, false, false, false)]
    [InlineData("- item\n", 7, false, false, false)]
    [InlineData("- item\n", 0, false, true, false)]
    // Nested structures report every level that contains the caret.
    [InlineData("> - quoted item", 8, false, true, false)]
    [InlineData("- item\n\n  | A | B |\n  |---|---|\n  | x | y |", 33, true, true, false)]
    // Math and front matter are neither tables, lists nor headings.
    [InlineData("$$\n| x | y |\n$$", 5, false, false, false)]
    [InlineData("---\ntitle: x\n---\n\nBody", 6, false, false, false)]
    public void ACaretUsesTheBlocksThatContainIt(string text, int caret, bool table, bool list, bool heading)
        => Assert.Equal(new EditorContext(false, table, list, heading), EditorContext.Inspect(text, caret, 0));

    [Fact]
    public void SelectionAcrossHeadingAndBodyIsNotAHeadingContext()
        => Assert.False(EditorContext.Inspect("# Title\n\nBody", 2, 11).IsHeading);

    [Fact]
    public void EmptyDocumentHasNoContextualOperations()
        => Assert.Equal(default, EditorContext.Inspect(string.Empty, 10, 4));
}
