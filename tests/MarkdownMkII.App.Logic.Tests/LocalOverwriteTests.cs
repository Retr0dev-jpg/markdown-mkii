using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class LocalOverwriteTests
{
    [Fact]
    public void OverwriteConsentLapsesWhenTheFileChangesAgain()
    {
        var seen = new DateTime(2026, 12, 11, 10, 0, 0, DateTimeKind.Utc);
        var consent = new LocalOverwriteConsent(@"C:\notes\a.md", seen);

        Assert.True(consent.Allows(@"C:\NOTES\A.md", seen));
        Assert.False(consent.Allows(@"C:\notes\a.md", seen.AddSeconds(3)));
        Assert.False(consent.Allows(@"C:\notes\b.md", seen));
    }
}
