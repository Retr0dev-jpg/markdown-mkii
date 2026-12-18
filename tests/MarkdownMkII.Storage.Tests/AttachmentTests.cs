using Microsoft.Data.Sqlite;

namespace MarkdownMkII.Storage.Tests;

public sealed class AttachmentTests : IDisposable
{
    private readonly string root = Path.Combine(Path.GetTempPath(), "mkii-attachment-tests-" + Guid.NewGuid().ToString("N"));
    private NoteDatabase Database => new(Path.Combine(root, "notes.db"));

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        if (Directory.Exists(root))
            Directory.Delete(root, true);
    }

    /// <summary>A source that blocks until released, like a slow disk or network file.</summary>
    private sealed class GatedStream(byte[] data) : Stream
    {
        private readonly SemaphoreSlim gate = new(0);
        private int position;
        public TaskCompletionSource Started { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public void Release() => gate.Release(100);
        public override bool CanRead => true;
        public override bool CanSeek => false;
        public override bool CanWrite => false;
        public override long Length => throw new NotSupportedException();
        public override long Position { get => position; set => throw new NotSupportedException(); }
        public override void Flush() { }
        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
        public override int Read(byte[] buffer, int offset, int count)
        {
            Started.TrySetResult();
            gate.Wait();
            return Next(buffer.AsSpan(offset, count));
        }

        public override async ValueTask<int> ReadAsync(Memory<byte> buffer, CancellationToken cancellationToken = default)
        {
            Started.TrySetResult();
            await gate.WaitAsync(cancellationToken);
            return Next(buffer.Span);
        }

        public override Task<int> ReadAsync(byte[] buffer, int offset, int count, CancellationToken cancellationToken)
            => ReadAsync(buffer.AsMemory(offset, count), cancellationToken).AsTask();

        private int Next(Span<byte> target)
        {
            var count = Math.Min(target.Length, data.Length - position);
            data.AsSpan(position, count).CopyTo(target);
            position += count;
            return count;
        }
    }

    /// <summary>Reports a length over the limit; its content must never be read.</summary>
    private sealed class OversizedStream : Stream
    {
        public override bool CanRead => true;
        public override bool CanSeek => true;
        public override bool CanWrite => false;
        public override long Length => NoteDatabase.MaxAttachmentBytes + 1;
        public override long Position { get => 0; set { } }
        public override void Flush() { }
        public override int Read(byte[] buffer, int offset, int count) => 0;
        public override long Seek(long offset, SeekOrigin origin) => 0;
        public override void SetLength(long value) => throw new NotSupportedException();
        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();
    }

    [Fact]
    public async Task ASlowSourceDoesNotBlockTheArchiveWhileItIsRead()
    {
        var db = Database;
        await db.CreateAsync("Existing");
        var source = new GatedStream([1, 2, 3]);
        var adding = db.AddAttachmentAsync(source, "slow.png");
        await source.Started.Task.WaitAsync(TimeSpan.FromSeconds(10));

        var query = db.QueryAsync(new());
        var first = await Task.WhenAny(query, Task.Delay(TimeSpan.FromSeconds(5)));
        source.Release();

        Assert.Same(query, first);
        Assert.Equal(1, (await query).Total);
        var id = await adding;
        using var copy = new MemoryStream();
        await db.CopyAttachmentAsync(id, copy);
        Assert.Equal(new byte[] { 1, 2, 3 }, copy.ToArray());
    }

    [Fact]
    public async Task AttachmentsOverTheLimitAreRefusedBeforeReading()
    {
        var db = Database;
        var error = await Assert.ThrowsAsync<AttachmentTooLargeException>(() => db.AddAttachmentAsync(new OversizedStream(), "lecture.mp4"));
        Assert.IsAssignableFrom<IOException>(error);
        Assert.Equal(0, (await db.DiagnosticsAsync()).Attachments);
    }

    private static Task<string> AddAsync(NoteDatabase db, params byte[] data) => AddAsync(db, "image.png", data);

    private static async Task<string> AddAsync(NoteDatabase db, string name, params byte[] data)
    {
        using var stream = new MemoryStream(data);
        return await db.AddAttachmentAsync(stream, name);
    }

    private static string Image(string asset) => "![x](attachment://" + asset + ")\n";

    private static async Task<bool> Exists(NoteDatabase db, string asset) => await db.AttachmentNameAsync(asset) is not null;

    [Fact]
    public async Task DeletingANoteForeverRemovesTheAttachmentsOnlyItUsed()
    {
        var db = Database;
        var own = await AddAsync(db, 1);
        var shared = await AddAsync(db, 2);
        var inRevision = await AddAsync(db, 3);
        var pending = await AddAsync(db, 4);
        var doomed = await db.CreateAsync("Doomed", Image(own) + Image(shared) + Image(inRevision));
        await db.CreateAsync("Other", Image(shared));
        var old = await db.CreateAsync("Old", Image(inRevision));
        await db.SaveAsync(old.Summary.Id, "image removed, still in history", old.Version, true);
        await db.SetStateAsync(doomed.Summary.Id, false, true);

        await db.DeletePermanentlyAsync(doomed.Summary.Id);

        Assert.False(await Exists(db, own));
        Assert.True(await Exists(db, shared));
        Assert.True(await Exists(db, inRevision));
        Assert.True(await Exists(db, pending));
    }

    // The preview makes <attachment://ID> a clickable link, so cleanup must count it as a use too.
    [Fact]
    public async Task DeletingANoteForeverKeepsAnAttachmentAnotherNoteLinksAsAnAutolink()
    {
        var db = Database;
        var shared = await AddAsync(db, 5);
        var doomed = await db.CreateAsync("Doomed", Image(shared));
        await db.CreateAsync("Autolink", "See <attachment://" + shared + "> for the scan.\n");
        await db.SetStateAsync(doomed.Summary.Id, false, true);

        await db.DeletePermanentlyAsync(doomed.Summary.Id);

        Assert.True(await Exists(db, shared));
    }

    [Fact]
    public async Task DeletingANoteForeverKeepsAnAttachmentLinkedThroughACharacterReference()
    {
        var db = Database;
        var spelled = await AddAsync(db, 12);
        var doomed = await db.CreateAsync("Doomed", Image(spelled));
        await db.CreateAsync("Escaped", Image("&#x" + ((int)spelled[0]).ToString("x") + ";" + spelled[1..]));
        await db.SetStateAsync(doomed.Summary.Id, false, true);

        await db.DeletePermanentlyAsync(doomed.Summary.Id);

        Assert.True(await Exists(db, spelled));
    }

    // In an archive note a relative image or media embed shows the newest public attachment with that file name.
    [Theory]
    [InlineData("logo.png", "![](logo.png)")]
    [InlineData("logo.png", "![](./img/LOGO.png#top)")]
    [InlineData("logo.png", "![logo][ref]\n\n[ref]: pictures/logo.png")]
    [InlineData("Shot 1.png", "![](Shot%201.png)")]
    [InlineData("Shot 1.png", "![](<img/Shot 1.png>)")]
    [InlineData("chart.png", "![](ch&#97;rt&period;png)")]
    [InlineData("my_photo.png", "![](my\\_photo.png)")]
    [InlineData("diagram.svg", "![[diagram.svg]]")]
    [InlineData("Pasted image.png", "![[attachments/Pasted image.png|300]]")]
    public async Task DeletingANoteForeverKeepsAnAttachmentAnotherNoteShowsByName(string name, string reference)
        => await AssertKeptByNameAsync(name, reference);

    // /pictures/logo.png is relative to the drive root only on Windows; elsewhere it is a full path, which the
    // preview shows as written rather than as an attachment.
    [Fact]
    public async Task DeletingANoteForeverKeepsAnAttachmentARootRelativeReferenceShowsByName()
    {
        if (!OperatingSystem.IsWindows()) return;
        await AssertKeptByNameAsync("logo.png", "![logo][ref]\n\n[ref]: /pictures/logo.png");
    }

    private async Task AssertKeptByNameAsync(string name, string reference)
    {
        var db = Database;
        var asset = await AddAsync(db, name, 21);
        var doomed = await db.CreateAsync("Doomed", Image(asset));
        await db.CreateAsync("By name", reference + "\n");
        await db.SetStateAsync(doomed.Summary.Id, false, true);

        await db.DeletePermanentlyAsync(doomed.Summary.Id);

        Assert.True(await Exists(db, asset));
        Assert.Equal(asset, await db.FindAttachmentAsync(name));
    }

    [Fact]
    public async Task AnAttachmentNoNameReferenceReachesIsStillRemoved()
    {
        var db = Database;
        var older = await AddAsync(db, "logo.png", 22);
        var newer = await AddAsync(db, "logo.png", 23);
        var remote = await AddAsync(db, "remote.png", 24);
        var quoted = await AddAsync(db, "quoted.png", 29);
        var doomed = await db.CreateAsync("Doomed", Image(older) + Image(remote) + Image(quoted));
        await db.CreateAsync("By name", "![](logo.png)\n\n![](https://example.com/remote.png)\n\n`![](quoted.png)`\n");
        await db.SetStateAsync(doomed.Summary.Id, false, true);

        await db.DeletePermanentlyAsync(doomed.Summary.Id);

        // The name resolves to the newer attachment; a remote image and a code example show no attachment.
        Assert.False(await Exists(db, older));
        Assert.False(await Exists(db, remote));
        Assert.False(await Exists(db, quoted));
        Assert.Equal(newer, await db.FindAttachmentAsync("logo.png"));
    }

    [Fact]
    public async Task AnImagePrunedFromTheHistoryStaysWhileAnotherNoteShowsItByName()
    {
        var db = Database;
        var logo = await AddAsync(db, "logo.png", 25);
        var note = await db.CreateAsync("Note", Image(logo));
        await db.CreateAsync("By name", "![](logo.png)\n");

        for (var i = 0; i < 30; i++)
            note = await db.SaveAsync(note.Summary.Id, "image removed " + i, note.Version, true);

        Assert.True(await Exists(db, logo));
    }

    [Fact]
    public async Task BulkDeleteKeepsWhatOtherNotesStillLinkOrShowByName()
    {
        var db = Database;
        var linked = await AddAsync(db, 26);
        var named = await AddAsync(db, "named.png", 27);
        var own = await AddAsync(db, 28);
        var ids = new List<string>();
        foreach (var text in new[] { Image(linked), Image(named), Image(own) + Image(named) })
            ids.Add((await db.CreateAsync("Doomed", text)).Summary.Id);
        await db.CreateAsync("Other", Image(linked) + "![](named.png)\n");
        await db.ApplyBulkAsync(ids, new(BulkAction.Trash));

        var result = await db.ApplyBulkAsync(ids, new(BulkAction.Delete));

        Assert.Equal(3, result.ChangedIds.Count);
        Assert.True(await Exists(db, linked));
        Assert.True(await Exists(db, named));
        Assert.False(await Exists(db, own));
    }

    [Fact]
    public async Task BulkDeleteRemovesAttachmentsNoLongerUsed()
    {
        var db = Database;
        var shared = await AddAsync(db, 5);
        var first = await db.CreateAsync("First", Image(shared));
        var second = await db.CreateAsync("Second", Image(shared));
        await db.ApplyBulkAsync([first.Summary.Id, second.Summary.Id], new(BulkAction.Trash));

        var result = await db.ApplyBulkAsync([first.Summary.Id, second.Summary.Id], new(BulkAction.Delete));

        Assert.Equal(2, result.ChangedIds.Count);
        Assert.False(await Exists(db, shared));
    }

    [Fact]
    public async Task ProtectingANoteKeepsThePublicCopiesOtherNotesStillLink()
    {
        var db = Database;
        await db.ConfigureProtectionAsync("test passphrase for notes");
        var own = await AddAsync(db, 8);
        var shared = await AddAsync(db, 9);
        var spelled = await AddAsync(db, 10);
        var named = await AddAsync(db, "named.png", 13);
        var secret = await db.CreateAsync("Secret", Image(own) + Image(shared) + Image(spelled) + Image(named));
        await db.CreateAsync("Other", Image(shared));
        // A numeric character reference spells the id without containing it.
        await db.CreateAsync("Escaped", Image("&#" + (int)spelled[0] + ";" + spelled[1..]));
        await db.CreateAsync("By name", "![](named.png)\n");

        await db.ProtectAsync(secret.Summary.Id);

        Assert.False(await Exists(db, own));
        Assert.True(await Exists(db, shared));
        Assert.True(await Exists(db, spelled));
        Assert.True(await Exists(db, named));
    }

    [Fact]
    public async Task APublicAttachmentLinkedFromAProtectedNoteMovesIntoItsScope()
    {
        var db = Database;
        await db.ConfigureProtectionAsync("test passphrase for notes");
        var asset = await AddAsync(db, 11);
        var note = await db.CreateProtectedAsync("Secret", "body");
        Assert.False((await db.ProtectionSettingsAsync()).MaintenancePending);

        var saved = await db.SaveAsync(note.Summary.Id, Image(asset), note.Version);

        Assert.DoesNotContain(asset, saved.Markdown);
        Assert.False(await Exists(db, asset));
        // The plaintext copy left the table, not yet the free pages.
        Assert.True((await db.ProtectionSettingsAsync()).MaintenancePending);
    }

    [Fact]
    public async Task AnImageLeavesTheArchiveWhenItsLastRevisionIsPruned()
    {
        var db = Database;
        var removed = await AddAsync(db, 6);
        var kept = await AddAsync(db, 7);
        var note = await db.CreateAsync("Note", Image(removed) + Image(kept));
        for (var i = 0; i < 29; i++)
        {
            note = await db.SaveAsync(note.Summary.Id, Image(kept) + i, note.Version, true);
            Assert.True(await Exists(db, removed));
        }

        note = await db.SaveAsync(note.Summary.Id, Image(kept) + "last", note.Version, true);

        Assert.False(await Exists(db, removed));
        Assert.True(await Exists(db, kept));
    }

    [Fact]
    public async Task ImportSkipsNoteFilesOverTheLimitWithAWarning()
    {
        Directory.CreateDirectory(root);
        var huge = Path.Combine(root, "huge.md");
        using (var stream = File.Create(huge))
            stream.SetLength(MarkdownTransfer.MaxNoteFileBytes + 1);
        await File.WriteAllTextAsync(Path.Combine(root, "small.md"), "# Small\n");
        var db = Database;

        var result = await new MarkdownTransfer(db).ImportAsync(await MarkdownTransfer.InspectAsync([root]));

        Assert.Single(result.NoteIds);
        Assert.Contains(result.Warnings, w => w.StartsWith("huge.md: ", StringComparison.Ordinal));
        Assert.Equal("Small", (await db.GetAsync(result.NoteIds[0]))!.Summary.Title);
    }
}
