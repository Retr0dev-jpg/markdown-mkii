using MarkdownMkII.Services;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class PasswordThrottleTests
{
    [Fact]
    public void EachWrongPasswordWaitsLongerUpToTenSeconds()
    {
        var throttle = new PasswordThrottle();
        Assert.Equal(TimeSpan.Zero, throttle.Delay);
        for (var i = 0; i < 3; i++) throttle.Record(accepted: false);
        Assert.Equal(TimeSpan.FromSeconds(1.5), throttle.Delay);
        for (var i = 0; i < 30; i++) throttle.Record(accepted: false);
        Assert.Equal(TimeSpan.FromSeconds(10), throttle.Delay);
        throttle.Record(accepted: true);
        Assert.Equal(TimeSpan.Zero, throttle.Delay);
    }

    [Fact]
    public async Task OnlyRejectedPasswordsCountNotErrors()
    {
        var throttle = new PasswordThrottle();
        await Assert.ThrowsAsync<InvalidOperationException>(() => throttle.CheckAsync(() => throw new InvalidOperationException()));
        Assert.Equal(TimeSpan.Zero, throttle.Delay);
        Assert.False(await throttle.CheckAsync(() => Task.FromResult(false)));
        Assert.Equal(TimeSpan.FromSeconds(0.5), throttle.Delay);
    }

    [Fact]
    public async Task ACheckWaitsTheCurrentDelayFirst()
    {
        var throttle = new PasswordThrottle();
        throttle.Record(accepted: false);
        var started = System.Diagnostics.Stopwatch.StartNew();
        Assert.True(await throttle.CheckAsync(() => Task.FromResult(true)));
        Assert.True(started.Elapsed >= TimeSpan.FromMilliseconds(450));
        Assert.Equal(TimeSpan.Zero, throttle.Delay);
    }
}
