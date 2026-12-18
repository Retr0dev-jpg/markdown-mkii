using System.Globalization;

namespace MarkdownMkII.Core.Text;

/// <summary>The words the templates write into a note; the app passes them in the interface language.</summary>
public sealed record TemplateText(
    string Bold,
    string Italic,
    string Code,
    string Notes,
    string Attendees,
    string Agenda,
    string Actions,
    string Weeks,
    string Months)
{
    public static TemplateText English { get; } =
        new("Bold", "italic", "code", "Notes", "Attendees", "Agenda", "Action items", "Weeks", "Months");

    /// <summary>The app resource keys of the words, in the order of the constructor.</summary>
    public static IReadOnlyList<string> ResourceKeys { get; } =
    [
        "TemplateBold", "TemplateItalic", "TemplateCode", "TemplateNotes", "TemplateAttendees",
        "TemplateAgenda", "TemplateActions", "TemplateWeeks", "TemplateMonths"
    ];

    public static TemplateText FromResources(Func<string, string> lookup)
    {
        var words = ResourceKeys.Select(lookup).ToArray();
        return new(words[0], words[1], words[2], words[3], words[4], words[5], words[6], words[7], words[8]);
    }
}

public static class MarkdownTemplates
{
    public const string BlankId = "blank";

    public const string StarterId = "starter";

    public const string DailyId = "daily";

    public const string MeetingId = "meeting";

    public const string ZettelId = "zettel";

    public const string WeeklyId = "weekly";

    public const string MonthlyId = "monthly";

    public const string YearlyId = "yearly";

    public const string QuarterlyId = "quarterly";

    public static IReadOnlyList<string> Ids { get; } =
        [BlankId, StarterId, DailyId, MeetingId, ZettelId, WeeklyId, MonthlyId, YearlyId, QuarterlyId];

    public static string NormalizeId(string? id)
        => Ids.Contains((id ?? string.Empty).Trim(), StringComparer.OrdinalIgnoreCase)
            ? (id ?? StarterId).Trim().ToLowerInvariant()
            : StarterId;

    public static string Render(string? id, string title, TemplateText? text = null)
    {
        var now = DateTimeOffset.Now;
        var resolved = TitleOrDefault(title);
        var raw = NormalizeId(id) switch
        {
            BlankId => Blank(resolved),
            DailyId => Daily(resolved, text: text),
            MeetingId => Meeting(resolved, now, text),
            ZettelId => Zettel(resolved, now),
            WeeklyId => Weekly(resolved, now),
            MonthlyId => Monthly(resolved, now, text),
            YearlyId => Yearly(resolved, now, text),
            QuarterlyId => Quarterly(resolved, now, text),
            _ => Starter(resolved, text)
        };
        return Expand(raw, resolved, now);
    }

    public static string Expand(string markdown, string title, DateTimeOffset? now = null)
    {
        markdown ??= string.Empty;
        var stamp = now ?? DateTimeOffset.Now;
        var expanded = markdown
            .Replace("{{title}}", title, StringComparison.OrdinalIgnoreCase)
            .Replace("{{date}}", stamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{{time}}", stamp.ToString("HH:mm", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{{week}}", WeeklyStem(stamp.DateTime), StringComparison.OrdinalIgnoreCase)
            .Replace("{{month}}", stamp.ToString("yyyy-MM", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{{year}}", stamp.ToString("yyyy", CultureInfo.InvariantCulture), StringComparison.OrdinalIgnoreCase)
            .Replace("{{quarter}}", QuarterlyStem(stamp.DateTime), StringComparison.OrdinalIgnoreCase)
            .Replace("{{uuid}}", Guid.NewGuid().ToString("N")[..8], StringComparison.OrdinalIgnoreCase);
        return FrontMatter.EnsureCreated(expanded, stamp);
    }

    public static string Blank(string title)
        => "# " + TitleOrDefault(title) + "\n\n";

    public static string Starter(string title, TemplateText? text = null)
    {
        text ??= TemplateText.English;
        title = TitleOrDefault(title);
        return Lines(
            "---",
            "title: " + title,
            "---",
            "",
            "# " + title,
            "",
            "- [ ] ",
            "- [ ] ",
            "",
            "## ",
            "",
            "**" + text.Bold + "**, *" + text.Italic + "*, `" + text.Code + "`, [link](https://example.com).",
            "",
            "```csharp",
            "Console.WriteLine(\"Markdown MkII\");",
            "```",
            "");
    }

    public static string Daily(string? title = null, DateTimeOffset? now = null, TemplateText? text = null)
    {
        text ??= TemplateText.English;
        var stamp = now ?? DateTimeOffset.Now;
        var day = stamp.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        title = string.IsNullOrWhiteSpace(title) ? day : title.Trim();
        if (DateTime.TryParseExact(
                title,
                "yyyy-MM-dd",
                CultureInfo.InvariantCulture,
                DateTimeStyles.None,
                out var parsed))
        {
            day = parsed.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        }

        return Lines("---", "title: " + title, "date: " + day, "tags: daily", "---", "", "# " + title, "", "- [ ] ", "", "## " + text.Notes, "", "");
    }

    public static string Meeting(string title, DateTimeOffset? now = null, TemplateText? text = null)
    {
        text ??= TemplateText.English;
        title = TitleOrDefault(title);
        var day = (now ?? DateTimeOffset.Now).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
        return Lines(
            "---",
            "title: " + title,
            "date: " + day,
            "tags: meeting",
            "---",
            "",
            "# " + title,
            "",
            "## " + text.Attendees,
            "",
            "- ",
            "",
            "## " + text.Agenda,
            "",
            "1. ",
            "",
            "## " + text.Notes,
            "",
            "",
            "## " + text.Actions,
            "",
            "- [ ] ");
    }

    public static string Zettel(string title, DateTimeOffset? now = null)
    {
        title = TitleOrDefault(title);
        var stamp = now ?? DateTimeOffset.Now;
        var id = stamp.ToString("yyyyMMddHHmm", CultureInfo.InvariantCulture);
        return Lines("---", "title: " + title, "id: " + id, "---", "", "# " + title, "", "");
    }

    public static string Weekly(string? title = null, DateTimeOffset? now = null)
    {
        var stamp = now ?? DateTimeOffset.Now;
        var stem = WeeklyStem(stamp.DateTime);
        title = string.IsNullOrWhiteSpace(title) ? stem : title.Trim();
        var monday = stamp.Date.AddDays(-(((int)stamp.DayOfWeek + 6) % 7));
        var days = Enumerable.Range(0, 7).Select(i => "- [[" + monday.AddDays(i).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) + "]]");
        return Lines(["---", "title: " + title, "tags: weekly", "---", "", "# " + title, "", .. days, ""]);
    }

    public static string Monthly(string? title = null, DateTimeOffset? now = null, TemplateText? text = null)
    {
        text ??= TemplateText.English;
        var stamp = now ?? DateTimeOffset.Now;
        var stem = stamp.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        title = string.IsNullOrWhiteSpace(title) ? stem : title.Trim();
        return Lines("---", "title: " + title, "tags: monthly", "---", "", "# " + title, "", "## " + text.Weeks, "", "- [[" + WeeklyStem(stamp.DateTime) + "]]", "");
    }

    public static string Yearly(string? title = null, DateTimeOffset? now = null, TemplateText? text = null)
    {
        text ??= TemplateText.English;
        var stamp = now ?? DateTimeOffset.Now;
        var stem = stamp.ToString("yyyy", CultureInfo.InvariantCulture);
        title = string.IsNullOrWhiteSpace(title) ? stem : title.Trim();
        var months = Enumerable.Range(1, 12)
            .Select(month => "- [[" + stem + "-" + month.ToString("00", CultureInfo.InvariantCulture) + "]]");
        return Lines(["---", "title: " + title, "tags: yearly", "---", "", "# " + title, "", "## " + text.Months, "", .. months, ""]);
    }

    public static string Quarterly(string? title = null, DateTimeOffset? now = null, TemplateText? text = null)
    {
        text ??= TemplateText.English;
        var stamp = now ?? DateTimeOffset.Now;
        var stem = QuarterlyStem(stamp.DateTime);
        title = string.IsNullOrWhiteSpace(title) ? stem : title.Trim();
        var year = stamp.Year;
        var quarter = ((stamp.Month - 1) / 3) + 1;
        var startMonth = ((quarter - 1) * 3) + 1;
        var months = Enumerable.Range(startMonth, 3).Select(month =>
            "- [[" + year.ToString("0000", CultureInfo.InvariantCulture) + "-" +
            month.ToString("00", CultureInfo.InvariantCulture) + "]]");
        return Lines(["---", "title: " + title, "tags: quarterly", "---", "", "# " + title, "", "## " + text.Months, "", .. months, ""]);
    }

    public static string QuarterlyStem(DateTime date)
    {
        var year = date.Year.ToString("0000", CultureInfo.InvariantCulture);
        var quarter = ((date.Month - 1) / 3) + 1;
        return year + "-Q" + quarter.ToString(CultureInfo.InvariantCulture);
    }

    public static string WeeklyStem(DateTime date)
    {
        var year = ISOWeek.GetYear(date);
        var week = ISOWeek.GetWeekOfYear(date);
        return year.ToString("0000", CultureInfo.InvariantCulture)
               + "-W"
               + week.ToString("00", CultureInfo.InvariantCulture);
    }

    // Built line by line: string literals would carry the source file's line endings into the note.
    private static string Lines(params IEnumerable<string> lines) => string.Join('\n', lines);

    private static string TitleOrDefault(string title)
        => string.IsNullOrWhiteSpace(title) ? "Untitled" : title.Trim();
}
