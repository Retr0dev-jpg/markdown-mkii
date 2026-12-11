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
        Assert.Equal(@"%USERPROFILE%\Notes", LogRedaction.Anonymize(@"c:\USERS\mario rossi\Notes", @"C:\Users\Mario Rossi", "Mario Rossi"));
        Assert.Equal("unchanged", LogRedaction.Anonymize("unchanged", "", ""));
    }

    /// <summary>The report promises to hide the user name, so short names count too, but only as whole words or path segments.</summary>
    [Theory]
    [InlineData("al", @"D:\al\Notes\x.md also final", @"D:\<user>\Notes\x.md also final")]
    [InlineData("al", "owner AL, folder al_old", "owner <user>, folder al_old")]
    [InlineData("ab", @"%USERPROFILE%\x by ab", @"%USERPROFILE%\x by <user>")]
    [InlineData("Mario", "Mariolina and mario", "Mariolina and <user>")]
    [InlineData("j.doe", @"D:\j.doe\x and jXdoe", @"D:\<user>\x and jXdoe")]
    public void TheUserNameIsReplacedAsAWholeWordOfAnyLength(string user, string text, string expected)
        => Assert.Equal(expected, LogRedaction.Anonymize(text, @"C:\Users\" + user, user));
}
