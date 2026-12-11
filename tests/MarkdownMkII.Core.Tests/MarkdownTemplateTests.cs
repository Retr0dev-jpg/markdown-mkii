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
        Assert.Contains("## Attendees\n", MarkdownTemplates.Meeting("Sync"));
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
            "---\ntitle: 2026-09-14\ndate: 2026-09-14\ntags: daily\n---\n\n# 2026-09-14\n\n- [ ] \n\n## Notes\n\n",
            MarkdownTemplates.Daily(null, monday));
        Assert.Equal(
            "---\ntitle: 2026-W38\ntags: weekly\n---\n\n# 2026-W38\n\n" + string.Concat(Enumerable.Range(14, 7).Select(day => $"- [[2026-09-{day}]]\n")),
            MarkdownTemplates.Weekly(null, monday));
        Assert.Equal(
            "---\ntitle: 2026-Q3\ntags: quarterly\n---\n\n# 2026-Q3\n\n## Months\n\n- [[2026-07]]\n- [[2026-08]]\n- [[2026-09]]\n",
            MarkdownTemplates.Quarterly(null, monday));
    }

    // Archive notes pass their title plus ".md": only the extension goes, a slash in the title stays.
    [Theory]
    [InlineData("Note.md", "Note")]
    [InlineData("Q3/Q4 plan.md", "Q3/Q4 plan")]
    [InlineData(@"A\B.md", @"A\B")]
    [InlineData("notes.v2.md", "notes.v2")]
    [InlineData("README", "README")]
    public void Filename_Snippet_Drops_Only_The_Extension(string fileName, string expected)
        => Assert.Equal(expected, MarkdownSnippets.TryExpand(":filename", 9, fileName: fileName)?.Text);

    [Theory]
    [InlineData("th-TH")]
    [InlineData("fi-FI")]
    public void Dates_And_Times_Ignore_The_Regional_Calendar_And_Separators(string region)
    {
        var saved = System.Globalization.CultureInfo.CurrentCulture;
        System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo(region);
        try
        {
            var now = new DateTimeOffset(2026, 12, 11, 14, 30, 0, TimeSpan.Zero);
            Assert.Equal("2026-12-11 14:30 2026-12 2026", MarkdownTemplates.Expand("{{date}} {{time}} {{month}} {{year}}", "T", now));
            Assert.Contains("date: 2026-12-11\n", MarkdownTemplates.Meeting("Sync", now));
            Assert.Contains("id: 202612111430\n", MarkdownTemplates.Zettel("Idea", now));
            Assert.Contains("- [[2026-12-07]]\n", MarkdownTemplates.Weekly(null, now));
            Assert.Equal("2026-12-11 14:30", MarkdownSnippets.TryExpand(":now", 4, now)?.Text);
            Assert.Equal("2026-12-11", MarkdownSnippets.TryExpand(":date", 5, now)?.Text);
            Assert.Equal("14:30", MarkdownSnippets.TryExpand(":time", 5, now)?.Text);
            Assert.Equal("2026", MarkdownSnippets.TryExpand(":year", 5, now)?.Text);
            Assert.Equal("2026-W50", MarkdownSnippets.TryExpand(":week", 5, now)?.Text);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = saved;
        }
    }

    [Fact]
    public void Templates_Write_The_Words_The_App_Passes()
    {
        var italian = new TemplateText("Grassetto", "corsivo", "codice", "Note", "Partecipanti", "Ordine del giorno", "Azioni", "Settimane", "Mesi");
        Assert.Contains("**Grassetto**, *corsivo*, `codice`, [link]", MarkdownTemplates.Render(MarkdownTemplates.StarterId, "T", italian));
        Assert.Contains("## Partecipanti\n", MarkdownTemplates.Render(MarkdownTemplates.MeetingId, "T", italian));
        Assert.Contains("## Mesi\n", MarkdownTemplates.Render(MarkdownTemplates.YearlyId, "T", italian));

        var meeting = MarkdownTemplates.Render(MarkdownTemplates.MeetingId, "Sync", TemplateText.English);
        foreach (var heading in new[] { "## Attendees\n", "## Agenda\n", "## Notes\n", "## Action items\n" })
        {
            Assert.Contains(heading, meeting);
        }

        Assert.Contains("**Bold**, *italic*, `code`", MarkdownTemplates.Render(MarkdownTemplates.StarterId, "T"));
        Assert.Contains("## Notes\n", MarkdownTemplates.Render(MarkdownTemplates.DailyId, "T"));
        Assert.Contains("## Weeks\n", MarkdownTemplates.Render(MarkdownTemplates.MonthlyId, "T"));
        Assert.Contains("## Months\n", MarkdownTemplates.Render(MarkdownTemplates.QuarterlyId, "T"));
    }

    [Fact]
    public void Template_Words_Are_In_Both_Resource_Files()
    {
        var root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root is not null && !File.Exists(Path.Combine(root.FullName, "MarkdownMkII.slnx")))
        {
            root = root.Parent;
        }

        Assert.NotNull(root);
        foreach (var language in new[] { "it", "en-US" })
        {
            var keys = System.Xml.Linq.XDocument.Load(Path.Combine(root.FullName, "src", "MarkdownMkII.App", "Strings", language, "Resources.resw"))
                .Root!.Elements("data").Select(element => (string?)element.Attribute("name")).ToHashSet();
            Assert.All(TemplateText.ResourceKeys, key => Assert.Contains(key, keys));
        }

        var words = TemplateText.FromResources(key => key + "!");
        Assert.Equal("TemplateBold!", words.Bold);
        Assert.Equal("TemplateMonths!", words.Months);
    }
}
