using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class CommandCategoryTests
{
    [Theory]
    [InlineData("nextSlide", "View")]
    [InlineData("prevSlide", "View")]
    [InlineData("diff", "View")]
    [InlineData("palette", "View")]
    [InlineData("viewSplitVertical", "View")]
    [InlineData("foldHeading", "View")]
    [InlineData("toc", "Insert")]
    [InlineData("timestamp", "Insert")]
    [InlineData("definition", "Insert")]
    [InlineData("blockId", "Insert")]
    [InlineData("bibliography", "Insert")]
    [InlineData("extractNote", "Notes")]
    [InlineData("newDaily", "Notes")]
    [InlineData("ensureTags", "Metadata")]
    [InlineData("sortYamlKeys", "Metadata")]
    [InlineData("exportMd", "Export")]
    [InlineData("bold", "Format")]
    public void CommandsAreFiledUnderTheirMenuCategory(string id, string category)
        => Assert.Equal("CommandCategory" + category, CommandPresentation.Category(id));
}
