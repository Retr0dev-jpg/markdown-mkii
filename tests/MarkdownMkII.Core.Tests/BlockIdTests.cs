using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class BlockIdTests
{
    [Fact]
    public void AccentedIdsAreRecognizedByEveryBlockIdCommand()
    {
        var assigned = MarkdownEditing.AssignMissingBlockIds("## Novità\n");
        Assert.NotNull(assigned);
        Assert.Equal("## Novità ^novità\n", assigned.Value.Text);
        Assert.Null(MarkdownEditing.AssignMissingBlockIds(assigned.Value.Text));
        Assert.Equal("## Novità\n", MarkdownEditing.StripBlockIds(assigned.Value.Text)!.Value.Text);
        Assert.Equal(assigned.Value.Text, MarkdownEditing.InsertBlockId(assigned.Value.Text, 0, 0, "x").Text);
    }

    [Fact]
    public void ExistingAccentedIdsKeepGeneratedIdsUnique()
    {
        var result = MarkdownEditing.AssignMissingBlockIds("Para ^perché\n## Perché\n");
        Assert.Equal("Para ^perché\n## Perché ^perché-2\n", result!.Value.Text);
    }

    [Fact]
    public void RenamingAHeadingKeepsItsBlockIdAndClosingHashes()
    {
        const string text = "## Intro ^intro\n\nSee [[#Intro]].\n";
        var renamed = MarkdownEditing.RenameHeading(text, 0, "Overview");
        Assert.NotNull(renamed);
        Assert.Equal("Intro", renamed.Value.OldTitle);
        Assert.Equal("## Overview ^intro\n\nSee [[#Overview]].\n", renamed.Value.Result.Text);
        Assert.Equal("# Overview #", MarkdownEditing.RenameHeading("# Intro #", 0, "Overview")!.Value.Result.Text);
        Assert.Equal("# C# notes", MarkdownEditing.RenameHeading("# C#", 0, "C# notes")!.Value.Result.Text);
    }
}
