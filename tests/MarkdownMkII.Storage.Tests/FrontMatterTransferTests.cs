using Microsoft.Data.Sqlite;
using YamlDotNet.RepresentationModel;

namespace MarkdownMkII.Storage.Tests;

public sealed class FrontMatterTransferTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-frontmatter-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    private static NoteSummary Note(string title = "Prima", string[]? tags = null, string? category = "Lavoro")
        => new("id", title, "", DateTimeOffset.UnixEpoch, false, NoteColor.None, null, category, tags ?? ["due", "uno"], false, false);

    private static YamlMappingNode Header(string exported)
    {
        Assert.StartsWith("---\n", exported);
        var end = exported.IndexOf("\n---\n", StringComparison.Ordinal);
        Assert.True(end > 0, exported);
        var yaml = new YamlStream();
        yaml.Load(new StringReader(exported[4..end]));
        return (YamlMappingNode)yaml.Documents[0].RootNode;
    }

    private static string Scalar(YamlMappingNode header, string key) => ((YamlScalarNode)header[key]).Value!;

    [Theory]
    [InlineData("---\ntitle: Old\ntags:\n- uno\n- due\nkeep: 1\n---\nBody\n")]
    [InlineData("---\r\ntitle: Old\r\ntags:\r\n- uno\r\n# comment\r\n- due\r\nkeep: 1\r\n---\r\nBody\r\n")]
    [InlineData("---\ncategory:\n-\n  Old\nkeep: 1\ntags: [x]\n---\nBody\n")]
    [InlineData("--- \ntitle: Old\nkeep: 1\n---  \nBody\n")]
    public void ExportReplacesOwnedFieldsAndKeepsTheHeaderValidYaml(string markdown)
    {
        var exported = ExportMetadata.Apply(markdown, Note());

        var header = Header(exported);
        Assert.Equal("Prima", Scalar(header, "title"));
        Assert.Equal("Lavoro", Scalar(header, "category"));
        Assert.Equal(["due", "uno"], ((YamlSequenceNode)header["tags"]).Children.Select(c => ((YamlScalarNode)c).Value));
        Assert.Equal("1", Scalar(header, "keep"));
        Assert.Equal(2, exported.Split('\n').Count(line => line.TrimEnd() == "---"));
        Assert.EndsWith("Body", exported.TrimEnd());
        Assert.DoesNotContain("Old", exported);
    }

    [Fact]
    public void ExportReplacesFrontMatterAfterAByteOrderMark()
    {
        var exported = ExportMetadata.Apply((char)0xFEFF + "---\ntags:\n  - uno\n  - due\nkeep: 1\n---\nBody\n", Note());
        var header = Header(exported);
        Assert.Equal("1", Scalar(header, "keep"));
        Assert.Equal(["due", "uno"], ((YamlSequenceNode)header["tags"]).Children.Select(c => ((YamlScalarNode)c).Value));
        Assert.EndsWith("\n---\nBody\n", exported);
    }

    [Fact]
    public void ExportWithoutFrontMatterAddsOne()
    {
        var exported = ExportMetadata.Apply("# Body\n", Note());
        Assert.Equal("Prima", Scalar(Header(exported), "title"));
        Assert.EndsWith("\n---\n# Body\n", exported);
    }

    [Fact]
    public void ExportedValuesStayReadable()
    {
        const string title = "Caffè <bozza> & \"più\" 😀";
        var exported = ExportMetadata.Apply("Body", Note(title, ["città"], "Lavoro è"));

        Assert.Contains("title: \"Caffè <bozza> & \\\"più\\\" 😀\"", exported);
        Assert.Contains("tags: [\"città\"]", exported);
        Assert.Contains("category: \"Lavoro è\"", exported);
        Assert.Equal(title, Scalar(Header(exported), "title"));
    }

    [Fact]
    public void ExportedValuesEscapeLineBreaksControlsAndBrokenSurrogates()
    {
        var title = "a" + (char)0x2028 + "b" + (char)0x85 + "c\td" + (char)1 + "e\\f\nx" + (char)0xD800 + "y";
        var header = Header(ExportMetadata.Apply("Body", Note(title)));
        Assert.Equal(title.Replace((char)0xD800, (char)0xFFFD), Scalar(header, "title"));
    }

    [Theory]
    [InlineData("title: ~\ncategory: null\ntags: ~")]
    [InlineData("title: Null\ncategory: NULL\ntags:")]
    [InlineData("title:\ncategory: ~\ntags: [~, null]")]
    public void ImportReadsYamlNullsAsMissingValues(string yaml)
    {
        var metadata = ImportMetadata.Read("---\n" + yaml + "\n---\n# Heading\n");

        Assert.Null(metadata.Warning);
        Assert.Equal("", metadata.Fields.GetValueOrDefault("title", ""));
        Assert.Equal("", metadata.Fields.GetValueOrDefault("category", ""));
        Assert.Empty(metadata.Tags);
    }

    [Fact]
    public void ImportKeepsQuotedNullWordsAndReportsBrokenYaml()
    {
        Assert.Equal("null", ImportMetadata.Read("---\ntitle: \"null\"\n---\n").Fields["title"]);
        var broken = ImportMetadata.Read("---\ntitle: [unclosed\n---\nBody #tag\n");
        Assert.NotNull(broken.Warning);
        Assert.Equal(["tag"], broken.Tags);
    }

    [Fact]
    public async Task ImportReadsFrontMatterWhoseDelimitersHaveTrailingSpaces()
    {
        Directory.CreateDirectory(root);
        var path = Path.Combine(root, "spaced.md");
        await File.WriteAllTextAsync(path, "--- \ntitle: Spaced\ntags: [uno]\ncategory: Lavoro\n---  \nBody\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([path]));

        Assert.Empty(result.Warnings);
        var note = (await db.GetAsync(Assert.Single(result.NoteIds)))!;
        Assert.Equal("Spaced", note.Summary.Title);
        Assert.Equal("Lavoro", note.Summary.Category);
        Assert.Equal(["uno"], note.Summary.Tags);
    }

    [Fact]
    public async Task ExportedCompactListsImportAgain()
    {
        var input = Path.Combine(root, "input");
        Directory.CreateDirectory(input);
        await File.WriteAllTextAsync(Path.Combine(input, "a.md"), "---\ntitle: Prima\ntags:\n- uno\n- due\ncategory: Lavoro\nmkii_favorite: true\n---\nBody\n");
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        var imported = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([input]));
        var output = Path.Combine(root, "output");
        await new MarkdownTransfer(db).ExportAsync(imported.NoteIds, output);

        var other = new NoteDatabase(Path.Combine(root, "other.db"));
        var again = await new MarkdownTransfer(other).ImportAsync(await MarkdownTransfer.InspectAsync([output]));

        Assert.Empty(again.Warnings);
        var note = (await other.GetAsync(Assert.Single(again.NoteIds)))!;
        Assert.Equal("Prima", note.Summary.Title);
        Assert.Equal("Lavoro", note.Summary.Category);
        Assert.True(note.Summary.Favorite);
        Assert.Equal(["due", "uno"], note.Summary.Tags);
    }
}
