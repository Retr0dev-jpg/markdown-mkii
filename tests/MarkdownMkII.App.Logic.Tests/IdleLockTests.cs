using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class IdleLockTests
{
    [Theory]
    [InlineData(1)]
    [InlineData(5)]
    [InlineData(15)]
    [InlineData(30)]
    public void OfferedIntervalsAreKept(int minutes) => Assert.Equal(minutes, IdleLock.Effective(minutes));

    // The Protection row is not sealed, so an edited archive can hold any value.
    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    [InlineData(7)]
    [InlineData(1_000_000)]
    [InlineData(int.MaxValue)]
    public void OtherStoredValuesFallBackToTheDefault(int minutes) => Assert.Equal(5, IdleLock.Effective(minutes));

    [Fact]
    public void TheDefaultIsAnOfferedChoice() => Assert.Contains(IdleLock.DefaultMinutes, IdleLock.Choices);
}
