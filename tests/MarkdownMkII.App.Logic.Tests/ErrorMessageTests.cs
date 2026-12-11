using System.Xml.Linq;
using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class ErrorMessageTests
{
    [Theory]
    [InlineData(typeof(InvalidDataException), "ErrorInvalidFile")]
    [InlineData(typeof(UnauthorizedAccessException), "ErrorAccessDenied")]
    [InlineData(typeof(FileNotFoundException), "ErrorNotFound")]
    [InlineData(typeof(DirectoryNotFoundException), "ErrorNotFound")]
    [InlineData(typeof(IOException), "ErrorFileAccess")]
    [InlineData(typeof(FormatException), "ErrorUnexpected")]
    public void FailuresAreExplainedWithoutTheExceptionMessage(Type type, string key)
    {
        // An invalid backup used to show only "notes.db"; messages can also carry paths or note text.
        var exception = (Exception)Activator.CreateInstance(type, "notes.db C:\\Users\\me\\secret.md")!;
        Assert.Equal(key, ErrorMessages.Key(exception));
        Assert.DoesNotContain("notes.db", ErrorMessages.Text(exception));
    }

    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void EveryExplanationIsLocalized(string language)
    {
        var resources = XDocument.Load(Path.Combine(RepositoryRoot(), "src", "MarkdownMkII.App", "Strings", language, "Resources.resw"));
        var keys = resources.Root!.Elements("data").Select(data => (string?)data.Attribute("name")).ToHashSet();
        foreach (var type in new[] { typeof(InvalidDataException), typeof(UnauthorizedAccessException), typeof(FileNotFoundException), typeof(IOException), typeof(Exception) })
            Assert.Contains(ErrorMessages.Key((Exception)Activator.CreateInstance(type)!), keys);
    }

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
                return directory.FullName;
        throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
