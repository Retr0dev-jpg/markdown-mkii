using MarkdownMkII.ViewModels;
using MarkdownMkII.Views;

namespace MarkdownMkII.App.Logic.Tests;

// The outline lists the last parse, which typing outdates until the next one (always so without Live preview).
public sealed class OutlineRowTests
{
    private static NoteEditorViewModel Parsed(string text)
    {
        var tab = new NoteEditorViewModel { Text = text };
        tab.Reparse();
        return tab;
    }

    [Fact]
    public void ARowFollowsItsHeadingWhenLinesAreTypedAboveIt()
    {
        var tab = Parsed("# A\ntext\n## B\nb\n");
        var row = tab.Outline[1];
        tab.SetTextFromEditor("new\n# A\ntext\n## B\nb\n", 4, 0);

        Assert.Equal(3, EditorPageRules.CurrentHeadingLine(tab, row.SourceLine, row.Id));
    }

    [Fact]
    public void ARowFollowsItsHeadingWhenItIsRenamed()
    {
        var tab = Parsed("# Doc\n\n## Intro\ntext\n");
        var row = tab.Outline[1];
        tab.SetTextFromEditor("# Doc\n\n## Introduction\ntext\n", 22, 0);

        Assert.Equal(2, EditorPageRules.CurrentHeadingLine(tab, row.SourceLine, row.Id));
    }

    [Fact]
    public void ARowKeepsItsOwnSectionWhenTheSameTitleIsTypedAbove()
    {
        // "notes-1" names the second "## Notes" until a third one is typed above both.
        var tab = Parsed("# Doc\n## Notes\na\n## Notes\nb\n");
        var row = tab.Outline[2];
        Assert.Equal(("notes-1", 3), (row.Id, row.SourceLine));
        tab.SetTextFromEditor("# Doc\n## Notes\nz\n## Notes\na\n## Notes\nb\n", 17, 0);

        Assert.Equal(5, EditorPageRules.CurrentHeadingLine(tab, row.SourceLine, row.Id));
    }

    [Fact]
    public void ARowKeepsItsOwnSectionThroughEditsAboveAndBelowIt()
    {
        var tab = Parsed("## Notes\na\n## Notes\nb\n");
        var row = tab.Outline[1];
        tab.SetTextFromEditor("## Notes\nz\n## Notes\na\n## Notes\nb\nend\n", 0, 0);

        Assert.Equal(4, EditorPageRules.CurrentHeadingLine(tab, row.SourceLine, row.Id));
    }

    [Fact]
    public void ARowFindsItsHeadingByIdentifierWhenTheLinesAroundItWereRewritten()
    {
        // The two sections swapped by cut and paste.
        var tab = Parsed("## A\na\n## B\nb\n");
        var row = tab.Outline[1];
        tab.SetTextFromEditor("## B\nb\n## A\na\n", 0, 0);

        Assert.Equal(0, EditorPageRules.CurrentHeadingLine(tab, row.SourceLine, row.Id));
    }

    [Fact]
    public void ARowWhoseHeadingWasDeletedGoesNowhere()
    {
        var tab = Parsed("# A\n## B\nb\n");
        var row = tab.Outline[1];
        tab.SetTextFromEditor("# A\nb\n", 4, 0);

        Assert.Null(EditorPageRules.CurrentHeadingLine(tab, row.SourceLine, row.Id));
    }

    [Fact]
    public void ARowOfACurrentParseIsUsedAsItIs()
    {
        var tab = Parsed("# A\n## B\n");
        var parsed = tab.Parsed;

        Assert.Equal(1, EditorPageRules.CurrentHeadingLine(tab, 1, tab.Outline[1].Id));
        Assert.Same(parsed, tab.Parsed);
    }
}
