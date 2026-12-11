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
    public void WikiLinksAndEmbedsKeepTheirTargets()
    {
        var references = MarkdownReference.Parse("[[Target#Heading|label]] and ![[photo.png]]");
        Assert.Collection(references,
            link => { Assert.True(link.Wiki); Assert.False(link.Embed); Assert.Equal("Target#Heading", link.Target); },
            embed => { Assert.True(embed.Wiki); Assert.True(embed.Embed); Assert.Equal("photo.png", embed.Target); });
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
