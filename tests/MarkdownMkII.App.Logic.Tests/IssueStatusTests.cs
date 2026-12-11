using System.Text.RegularExpressions;
using System.Xml.Linq;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

/// <summary>Next and previous issue name the issue they jump to in the status bar.</summary>
public sealed class IssueStatusTests
{
    [Theory]
    [InlineData("it")]
    [InlineData("en-US")]
    public void EveryIssueCodeIsWordedAndNamesItsSubjectWhenItHasOne(string language)
    {
        var catalog = Catalog(language);
        var codes = DiagnosticCodes();
        Assert.True(codes.Count >= 10);
        foreach (var (code, hasSubject) in codes)
        {
            Assert.True(EditorRules.IssueKey(code) is { } key && catalog.ContainsKey(key), $"{code} has no wording");
            Assert.True(catalog[EditorRules.IssueKey(code)!].Contains("{0}") == hasSubject, $"{code}: placeholder and subject disagree");
        }
    }

    [Fact]
    public void UnknownCodesHaveNoWording() => Assert.Null(EditorRules.IssueKey("not-a-code"));

    [Fact]
    public void LongSubjectsAreCutWithoutSplittingACharacter()
    {
        Assert.Equal("", EditorRules.IssueSubject(null));
        Assert.Equal("Short title", EditorRules.IssueSubject("Short title"));
        Assert.Equal(new string('a', 59) + "…", EditorRules.IssueSubject(new string('a', 59) + "😀 and more text"));
        Assert.Equal(new string('b', 60) + "…", EditorRules.IssueSubject(new string('b', 61)));
    }

    [Fact]
    public void TheIssueShownClearsWhenTheTextChangesOrTheNoteIsCleared()
    {
        var tab = new NoteEditorViewModel { Text = "a  \n" };
        tab.Reparse();

        tab.IssueStatus = "Trailing space";
        tab.SetTextFromEditor("a\n", 1, 0);
        Assert.Null(tab.IssueStatus);

        tab.IssueStatus = "Duplicate heading: secret";
        tab.ClearSensitiveState();
        Assert.Null(tab.IssueStatus);
    }

    /// <summary>The codes MarkdownDiagnostics creates issues with, and whether each carries a subject.</summary>
    private static Dictionary<string, bool> DiagnosticCodes()
    {
        var source = File.ReadAllText(Path.Combine(RepositoryRoot(), "src", "MarkdownMkII.Core", "Text", "MarkdownDiagnostics.cs"));
        return Regex.Matches(source, @"new MarkdownIssue\([^;""]*""([a-z-]+)""(,?)")
            .GroupBy(match => match.Groups[1].Value)
            .ToDictionary(group => group.Key, group => group.Any(match => match.Groups[2].Value == ","));
    }

    private static Dictionary<string, string> Catalog(string language) =>
        XDocument.Load(Path.Combine(RepositoryRoot(), "src", "MarkdownMkII.App", "Strings", language, "Resources.resw")).Root!
            .Elements("data")
            .ToDictionary(data => (string)data.Attribute("name")!, data => (string?)data.Element("value") ?? "");

    private static string RepositoryRoot()
    {
        for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory is not null; directory = directory.Parent)
            if (File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
                return directory.FullName;
        throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
