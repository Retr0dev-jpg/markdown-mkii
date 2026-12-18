using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Xunit.Abstractions;

namespace MarkdownMkII.Storage.Tests;
public sealed class LargeCatalogTests(ITestOutputHelper output)
{
    [Fact]
    public async Task HundredThousandNotesRemainPagedAndSearchable()
    {
        var root = Path.Combine(Path.GetTempPath(), "mkii-scale-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "notes.db");
        try
        {
            var db = new NoteDatabase(path);
            await db.InitializeAsync();
            var category = await db.AddCategoryAsync("Lavoro");
            var tag = await db.AddTagAsync("finanza");
            using (var connection = new SqliteConnection("Data Source=" + path))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                // Bodies of about 1 KB make every query that reads whole rows visibly slow.
                command.CommandText = $"""
                    WITH RECURSIVE sample(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM sample WHERE n<100000)
                    INSERT INTO Notes(Id,Title,Markdown,Preview,Created,Modified,Favorite,CategoryId)
                    SELECT printf('%032d',n),'Nota '||n,'Contenuto caffè '||n||' '||hex(zeroblob(500)),'Contenuto',n,n,n%100=0,CASE WHEN n%50=0 THEN '{category}' END FROM sample;
                    INSERT INTO NoteTags(NoteId,TagId) SELECT Id,'{tag}' FROM Notes WHERE rowid%70=0;
                    WITH RECURSIVE sample(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM sample WHERE n<300000)
                    INSERT INTO NoteLinks(NoteId,Target,Label,Line) SELECT printf('%032d',1+n%100000),'Nota '||(1+n*7%100000),'link',n%40 FROM sample;
                    """;
                command.ExecuteNonQuery();
            }

            var stopwatch = Stopwatch.StartNew();
            var first = await db.QueryAsync(new());
            var last = await db.QueryAsync(new(Offset: 99900));
            var search = await db.QueryAsync(new(Search: "caffe 99999"));
            var snapshot = await db.QueryIdsAsync(new());
            Assert.Equal(100000, snapshot.Count);
            var stablePage = await db.SummariesAsync(snapshot.Skip(99900).Take(100));
            Assert.Equal(last.Items.Select(n => n.Id), stablePage.Select(n => n.Id));
            stopwatch.Stop();
            Assert.Equal(100000, first.Total);
            Assert.Equal(100, first.Items.Count);
            Assert.Equal(100, last.Items.Count);
            Assert.Single(search.Items);
            Assert.Equal("Nota 99999", search.Items[0].Title);
            Assert.Empty(first.Items.Select(n => n.Id).Intersect(last.Items.Select(n => n.Id)));
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(10), $"Catalog queries took {stopwatch.Elapsed}");
            output.WriteLine($"100,000 notes: first page + last page + FTS search in {stopwatch.ElapsedMilliseconds} ms.");

            // Filters, resolution, backlinks and label counts must use the indexes, not scan every note.
            stopwatch.Restart();
            var favorites = await db.QueryAsync(new(Collection: NoteCollection.Favorites));
            var inCategory = await db.QueryAsync(new(CategoryId: category));
            var withoutCategory = await db.QueryAsync(new(CategoryId: "", Offset: 100));
            var tagged = await db.QueryAsync(new(Tag: "finanza"));
            var labels = await db.LabelsAsync(true);
            for (var i = 1; i <= 20; i++)
            {
                var id = (i * 4999).ToString("D32");
                Assert.Equal(id, Assert.Single(await db.ResolveAsync("nota " + i * 4999)).Id);
                Assert.Equal(id, Assert.Single(await db.ResolveAsync("note://" + id)).Id);
                Assert.Single(await db.BacklinksAsync(id, "Nota " + i * 4999));
            }
            stopwatch.Stop();
            Assert.Equal(1000, favorites.Total);
            Assert.All(favorites.Items, n => Assert.True(n.Favorite));
            Assert.Equal(2000, inCategory.Total);
            Assert.All(inCategory.Items, n => Assert.Equal("Lavoro", n.Category));
            Assert.Equal(98000, withoutCategory.Total);
            Assert.Equal(100, withoutCategory.Items.Count);
            Assert.All(withoutCategory.Items, n => Assert.Null(n.CategoryId));
            Assert.Equal(1428, tagged.Total);
            Assert.Equal(("Lavoro", 2000), (Assert.Single(labels).Name, labels[0].Count));
            Assert.True(stopwatch.Elapsed < TimeSpan.FromSeconds(5), $"Filtered queries took {stopwatch.Elapsed}");
            output.WriteLine($"100,000 notes: filters, 40 resolves, 20 backlink lists and label counts in {stopwatch.ElapsedMilliseconds} ms.");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }

    [Fact]
    public async Task AttachmentCleanupReadsTheArchiveOncePerOperation()
    {
        var root = Path.Combine(Path.GetTempPath(), "mkii-scale-" + Guid.NewGuid().ToString("N"));
        var path = Path.Combine(root, "notes.db");
        try
        {
            var db = new NoteDatabase(path);
            await db.InitializeAsync();
            using (var connection = new SqliteConnection("Data Source=" + path))
            {
                connection.Open();
                using var command = connection.CreateCommand();
                // Web clips: every body has links, character references and escapes, and names no attachment.
                command.CommandText = """
                    WITH RECURSIVE sample(n) AS (SELECT 1 UNION ALL SELECT n+1 FROM sample WHERE n<6000)
                    INSERT INTO Notes(Id,Title,Markdown,Preview,Created,Modified)
                    SELECT printf('%032d',n),'Clip '||n,replace(hex(zeroblob(40)),'00','- Caff&#232; [fonte](https://example.com/?a=1&b=2) **50%** \_off_ `code` *x*'||char(10)),'',n,n FROM sample;
                    """;
                command.ExecuteNonQuery();
            }

            async Task<string> Attach(int value)
            {
                using var data = new MemoryStream(BitConverter.GetBytes(value));
                return await db.AddAttachmentAsync(data, "image-" + value + ".png");
            }

            static string Image(string asset) => "![x](attachment://" + asset + ")\n";
            var doomed = new List<string>();
            var assets = new List<string>();
            for (var i = 0; i < 20; i++)
            {
                string[] pair = [await Attach(2 * i), await Attach(2 * i + 1)];
                assets.AddRange(pair);
                doomed.Add((await db.CreateAsync("Doomed " + i, Image(pair[0]) + Image(pair[1]))).Summary.Id);
            }
            await db.ApplyBulkAsync(doomed, new(BulkAction.Trash));

            // Machines differ in disk speed, so each operation is timed against the same operation without attachments
            // in this database. Reading the archive again for every attachment costs seconds more than that.
            static TimeSpan Budget(TimeSpan baseline) => baseline * 3 + TimeSpan.FromSeconds(2);
            var plain = new List<string>();
            for (var i = 0; i < 20; i++)
                plain.Add((await db.CreateAsync("Plain " + i, "no image " + i)).Summary.Id);
            await db.ApplyBulkAsync(plain, new(BulkAction.Trash));
            var stopwatch = Stopwatch.StartNew();
            await db.ApplyBulkAsync(plain, new(BulkAction.Delete));
            var baseline = stopwatch.Elapsed;

            stopwatch.Restart();
            var result = await db.ApplyBulkAsync(doomed, new(BulkAction.Delete));
            stopwatch.Stop();
            Assert.Equal(20, result.ChangedIds.Count);
            foreach (var asset in assets)
                Assert.Null(await db.AttachmentNameAsync(asset));
            Assert.True(stopwatch.Elapsed < Budget(baseline), $"Deleting 20 notes with 40 attachments took {stopwatch.Elapsed}, without attachments {baseline}");
            output.WriteLine($"6,000 web clips: bulk delete of 20 notes with 40 attachments in {stopwatch.ElapsedMilliseconds} ms.");

            var text = await db.CreateAsync("Text", "text");
            for (var i = 0; i < 30; i++)
                text = await db.SaveAsync(text.Summary.Id, "text " + i, text.Version, true);
            stopwatch.Restart();
            for (var i = 0; i < 30; i++)
                text = await db.SaveAsync(text.Summary.Id, "more text " + i, text.Version, true);
            baseline = stopwatch.Elapsed;

            // After an image is removed, each of the next 30 checkpoints prunes a revision that still links it.
            var image = await Attach(-1);
            var note = await db.CreateAsync("Note", Image(image));
            for (var i = 0; i < 30; i++)
                note = await db.SaveAsync(note.Summary.Id, Image(image) + i, note.Version, true);
            stopwatch.Restart();
            for (var i = 0; i < 30; i++)
                note = await db.SaveAsync(note.Summary.Id, "image removed " + i, note.Version, true);
            stopwatch.Stop();
            Assert.Null(await db.AttachmentNameAsync(image));
            Assert.True(stopwatch.Elapsed < Budget(baseline), $"30 checkpoints took {stopwatch.Elapsed}, without an image {baseline}");
            output.WriteLine($"6,000 web clips: 30 checkpoints pruning a removed image in {stopwatch.ElapsedMilliseconds} ms.");
        }
        finally
        {
            SqliteConnection.ClearAllPools();
            if (Directory.Exists(root))
                Directory.Delete(root, true);
        }
    }
}
