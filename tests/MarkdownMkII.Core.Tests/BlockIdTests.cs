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
}
