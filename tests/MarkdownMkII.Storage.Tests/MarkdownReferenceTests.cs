using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class MarkdownReferenceTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-reference-tests-" + Guid.NewGuid().ToString("N"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    [Theory]
    [InlineData("![[Scan] receipt](attachment://abc)", "attachment://abc", true)]
    [InlineData("[[WIP] Spec](note://abc)", "note://abc", false)]
    public void LabelsStartingWithABracketAreOrdinaryLinks(string markdown, string target, bool image)
    {
        var reference = Assert.Single(MarkdownReference.Parse(markdown));
        Assert.Equal(target, reference.Target);
        Assert.Equal(image, reference.Image);
        Assert.False(reference.Wiki);
        Assert.False(reference.Embed);
        Assert.Equal(target, markdown.Substring(reference.Start, reference.Length));
    }

    [Fact]
    public void AutolinksAreReferencesAndStayAutolinksWhenRewritten()
    {
        const string markdown = "See <attachment://abc> and <https://example.com/a>.";
        var references = MarkdownReference.Parse(markdown);
        Assert.Equal(["attachment://abc", "https://example.com/a"], references.Select(r => r.Target));
        var attachment = references[0];
        Assert.False(attachment.Image);
        Assert.False(attachment.Wiki);
        Assert.Equal("<attachment://abc>", markdown.Substring(attachment.Start, attachment.Length));
        Assert.Equal("<attachment://xyz>", attachment.ReplaceWith("attachment://xyz"));
        // A relative target cannot be an autolink, so it becomes an ordinary link that keeps the visible text.
        Assert.Equal("[attachment://abc](assets/scan%20one.png)", attachment.ReplaceWith("assets/scan%20one.png"));
    }

    [Fact]
    public void WikiLinksAndEmbedsKeepTheirTargets()
    {
        var references = MarkdownReference.Parse("[[Target#Heading|label]] and ![[photo.png]]");
        Assert.Collection(references,
            link => { Assert.True(link.Wiki); Assert.False(link.Embed); Assert.Equal("Target#Heading", link.Target); },
            embed => { Assert.True(embed.Wiki); Assert.True(embed.Embed); Assert.Equal("photo.png", embed.Target); });
    }

    [Theory]
    [InlineData("| Link |\n| --- |\n| [[Project Plan\\|Plan]] |\n", "Project Plan")]
    [InlineData("[[Project Plan # Next steps|Plan]]", "Project Plan#Next steps")]
    public void WikiTargetsAreTheOnesTheParserReads(string markdown, string target)
    {
        var reference = Assert.Single(MarkdownReference.Parse(markdown));
        Assert.True(reference.Wiki);
        Assert.Equal((target, "Plan"), (reference.Target, reference.Label));
        Assert.Equal("Project Plan", Assert.Single(NoteDatabase.ExtractLinks(markdown)).Target);
    }

    [Theory]
    [InlineData("[[Project#Next steps]]", "note://abc#Next steps", "[Project#Next steps](<note://abc#Next steps>)")]
    [InlineData("[x](<old target.md>)", "note://abc#A (b", "[x](<note://abc#A (b>)")]
    [InlineData("[x](old.md)", "Notes.md#a\\b<c>", "[x](<Notes.md#a\\\\b\\<c\\>>)")]
    [InlineData("[x](old.md)", "Notes.md#(ok)", "[x](Notes.md#(ok))")]
    public void ReplacedDestinationsStayParseable(string markdown, string target, string expected)
    {
        var reference = Assert.Single(MarkdownReference.Parse(markdown));
        var replaced = markdown.Remove(reference.Start, reference.Length).Insert(reference.Start, reference.ReplaceWith(target));
        Assert.Equal(expected, replaced);
        Assert.Equal(target, Assert.Single(MarkdownReference.Parse(replaced)).Target);
    }

    [Fact]
    public void BracketedLabelsKeepNoteLinksInTheIndex()
    {
        var link = Assert.Single(NoteDatabase.ExtractLinks("[[WIP] Spec](note://abc)"));
        Assert.Equal("note://abc", link.Target);
    }

    [Fact]
    public async Task ProtectingANoteMovesAnImageWithABracketedAltTextIntoItsScope()
    {
        var db = new NoteDatabase(Path.Combine(root, "notes.db"));
        await db.ConfigureProtectionAsync("test passphrase for notes");
        string asset;
        using (var data = new MemoryStream([1, 2, 3, 4]))
            asset = await db.AddAttachmentAsync(data, "[Scan] receipt.png");
        var note = await db.CreateAsync("Receipt", "![[Scan] receipt](attachment://" + asset + ")");

        await db.ProtectAsync(note.Summary.Id);

        var markdown = (await db.GetAsync(note.Summary.Id))!.Markdown;
        Assert.DoesNotContain(asset + ")", markdown);
        var owned = Assert.Single(MarkdownReference.Parse(markdown)).Target["attachment://".Length..];
        Assert.True(await db.IsProtectedAttachmentAsync(owned));
        Assert.False(await db.IsProtectedAttachmentAsync(asset));
        Assert.Equal(1, (await db.DiagnosticsAsync()).Attachments);
    }
}
