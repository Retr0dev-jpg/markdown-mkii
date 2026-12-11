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
