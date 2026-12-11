using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class MarkdownTemplateTests
{
    [Fact]
    public void Blank_And_Starter_Include_Title()
    {
        Assert.Equal("# Hello\n\n", MarkdownTemplates.Blank("Hello"));
        var starter = MarkdownTemplates.Starter("Hello");
        Assert.Contains("title: Hello", starter);
        Assert.Contains("# Hello", starter);
        Assert.Contains("- [ ]", starter);
        Assert.Contains("```csharp", starter);
        var daily = MarkdownTemplates.Daily("2026-09-10");
        Assert.Contains("date: ", daily);
        Assert.Contains("tags: daily", daily);
        Assert.Equal(MarkdownTemplates.StarterId, MarkdownTemplates.NormalizeId("nope"));
        Assert.Contains("Partecipanti", MarkdownTemplates.Meeting("Sync"));
    }

    [Fact]
    public void Templates_Use_Line_Feeds_Only()
    {
        foreach (var id in MarkdownTemplates.Ids)
        {
            Assert.DoesNotContain('\r', MarkdownTemplates.Render(id, "Title"));
        }

        var monday = new DateTimeOffset(2026, 9, 14, 9, 0, 0, TimeSpan.Zero);
        Assert.Equal(
            "---\ntitle: 2026-09-14\ndate: 2026-09-14\ntags: daily\n---\n\n# 2026-09-14\n\n- [ ] \n\n## Note\n\n",
            MarkdownTemplates.Daily(null, monday));
        Assert.Equal(
            "---\ntitle: 2026-W38\ntags: weekly\n---\n\n# 2026-W38\n\n" + string.Concat(Enumerable.Range(14, 7).Select(day => $"- [[2026-09-{day}]]\n")),
            MarkdownTemplates.Weekly(null, monday));
        Assert.Equal(
            "---\ntitle: 2026-Q3\ntags: quarterly\n---\n\n# 2026-Q3\n\n## Mesi\n\n- [[2026-07]]\n- [[2026-08]]\n- [[2026-09]]\n",
            MarkdownTemplates.Quarterly(null, monday));
    }
}
