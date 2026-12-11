using System.Globalization;
using MarkdownMkII.Core.Text;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class PeriodicNoteTitleTests
{
    [Theory]
    [InlineData(2025, 12, 29, "2026-W01")]
    [InlineData(2024, 12, 30, "2025-W01")]
    [InlineData(2027, 1, 1, "2026-W53")]
    [InlineData(2026, 12, 11, "2026-W50")]
    public void WeeklyTitleUsesTheIsoWeekYear(int year, int month, int day, string expected)
        => Assert.Equal(expected, EditorRules.PeriodicTitle(MarkdownTemplates.WeeklyId, new DateTime(year, month, day)));

    [Fact]
    public void TitlesIgnoreTheRegionalCalendar()
    {
        var previous = CultureInfo.CurrentCulture;
        CultureInfo.CurrentCulture = new CultureInfo("th-TH");
        try
        {
            var day = new DateTime(2026, 12, 11);
            Assert.Equal("2026-12-11", EditorRules.PeriodicTitle(MarkdownTemplates.DailyId, day));
            Assert.Equal("2026-12", EditorRules.PeriodicTitle(MarkdownTemplates.MonthlyId, day));
            Assert.Equal("2026-Q4", EditorRules.PeriodicTitle(MarkdownTemplates.QuarterlyId, day));
            Assert.Equal("2026", EditorRules.PeriodicTitle(MarkdownTemplates.YearlyId, day));
            Assert.Equal("2026-W50", EditorRules.PeriodicTitle(MarkdownTemplates.WeeklyId, day));
        }
        finally
        {
            CultureInfo.CurrentCulture = previous;
        }
    }
}
