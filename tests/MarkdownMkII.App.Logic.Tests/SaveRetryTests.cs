using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class SaveRetryTests
{
    [Fact]
    public void RetriesBackOffUpToFiveMinutesAndRestartAfterASuccess()
    {
        var policy = new SaveRetryPolicy();
        var delays = new List<TimeSpan>();
        for (var i = 0; i < 9; i++)
        {
            policy.Fail(new IOException());
            delays.Add(policy.Delay);
        }

        Assert.Equal([5, 10, 20, 40, 80, 160, 300, 300, 300], delays.Select(d => (int)d.TotalSeconds));
        policy.Succeed();
        policy.Fail(new IOException());
        Assert.Equal(SaveRetryPolicy.FirstDelay, policy.Delay);
    }

    [Fact]
    public void EachKindOfFailureIsLoggedOnceUntilASaveSucceeds()
    {
        var policy = new SaveRetryPolicy();

        Assert.True(policy.Fail(new UnauthorizedAccessException()));
        Assert.False(policy.Fail(new UnauthorizedAccessException()));
        Assert.True(policy.Fail(new IOException()));
        Assert.False(policy.Fail(new IOException()));
        policy.Succeed();
        Assert.True(policy.Fail(new IOException()));
    }
}
