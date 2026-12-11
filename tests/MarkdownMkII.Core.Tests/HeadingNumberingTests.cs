using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class HeadingNumberingTests
{
    [Fact]
    public void NumbersStartAtTheShallowestHeadingLevel()
        => Assert.Equal("## 1 Intro\n## 2 Body\n", MarkdownEditing.NumberHeadings("## Intro\n## Body\n").Text);

    [Fact]
    public void SkippedLevelsCountAsPresent()
        => Assert.Equal("# 1 A\n### 1.1.1 B\n## 1.2 C\n", MarkdownEditing.NumberHeadings("# A\n### B\n## C\n").Text);

    [Fact]
    public void NumbersThatBelongToTheTitleAreKept()
        => Assert.Equal("# 1 2024 review\n## 1.1 3 reasons to switch\n## 1.2 1.5 million users\n",
            MarkdownEditing.NumberHeadings("# 2024 review\n## 3 reasons to switch\n## 1.5 million users\n").Text);

    [Theory]
    [InlineData("# A\n## B\n## C\n# D\n")]
    [InlineData("# 2024 review\n## 3 reasons to switch\n")]
    [InlineData("## Intro\n#### Deep\n## Body\n")]
    [InlineData("## Empty\n##\n")]
    public void NumberingTwiceGivesTheSameText(string text)
    {
        var once = MarkdownEditing.NumberHeadings(text).Text;
        Assert.Equal(once, MarkdownEditing.NumberHeadings(once).Text);
    }

    [Fact]
    public void RenumberingReplacesGeneratedNumbersAfterAnInsertedHeading()
        => Assert.Equal("# 1 A\n## 1.1 New\n## 1.2 B\n# 2 C\n", MarkdownEditing.NumberHeadings("# 1 A\n## New\n## 1.1 B\n# 2 C\n").Text);

    [Fact]
    public void NumberingKeepsLineEndings()
        => Assert.Equal("# 1 A\r\n\r\n## 1.1 B\r\n", MarkdownEditing.NumberHeadings("# A\r\n\r\n## B\r\n").Text);
}
