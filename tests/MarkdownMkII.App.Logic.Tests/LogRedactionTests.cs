using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class LogRedactionTests
{
    [Theory]
    [InlineData(@"The process cannot access the file 'D:\Clients\Acme merger plan.md' because it is being used by another process.",
        "The process cannot access the file '<path>.md' because it is being used by another process.")]
    [InlineData(@"Could not find a part of the path 'C:\Users\Mario Rossi\AppData\Local\Markdown MkII\attachment-cache'.",
        "Could not find a part of the path '<path>'.")]
    [InlineData(@"Access to the path '\\server\share\Plans\q3 budget.docx' is denied.", "Access to the path '<path>.docx' is denied.")]
    [InlineData(@"Could not find file '\\?\C:\Notes\diary.md'.", "Could not find file '<path>.md'.")]
    [InlineData("Cannot open file:///C:/Users/x/My%20Notes/a.md", "Cannot open <path>.md")]
    [InlineData(@"Failed to open D:\Clients\Acme merger plan.md now", "Failed to open <path>")]
    public void AbsolutePathsKeepOnlyTheirExtension(string message, string expected) => Assert.Equal(expected, LogRedaction.RedactPaths(message));

    [Theory]
    [InlineData("Database is locked")]
    [InlineData("See https://github.com/Retr0dev-jpg/markdown-mkii/issues")]
    [InlineData("Unlock failed at 20:58:01")]
    public void TextWithoutPathsIsUnchanged(string message) => Assert.Equal(message, LogRedaction.RedactPaths(message));

    [Fact]
    public void ProtectedArchivesLogOnlyTheExceptionTypeAndCode()
    {
        var error = new IOException(@"The file 'D:\Secret plans\note.md' is locked", unchecked((int)0x80070020));
        Assert.Equal("IOException: 80070020", LogRedaction.Describe(error, privateArchive: true));
        Assert.Equal("IOException: The file '<path>.md' is locked", LogRedaction.Describe(error, privateArchive: false));
    }

    [Fact]
    public void ProfilePathsAndTheUserNameAreAnonymized()
    {
        var line = @"Data in C:\Users\Mario Rossi\AppData, owner Mario Rossi";
        Assert.Equal(@"Data in %USERPROFILE%\AppData, owner <user>", LogRedaction.Anonymize(line, @"C:\Users\Mario Rossi", "Mario Rossi"));
        Assert.Equal(@"%USERPROFILE%\x by ab", LogRedaction.Anonymize(@"C:\Users\ab\x by ab", @"C:\Users\ab", "ab"));
        Assert.Equal("unchanged", LogRedaction.Anonymize("unchanged", "", ""));
    }
}
