namespace MarkdownMkII.Services;

/// <summary>
/// Waits a growing interval after each rejected password or recovery code (half a second per failure, up to
/// 10 seconds). One instance serves every dialog that checks them, so none is a faster way to guess.
/// </summary>
internal sealed class PasswordThrottle
{
    private int failures;

    public TimeSpan Delay => TimeSpan.FromMilliseconds(Math.Min(failures, 20) * 500);

    public void Record(bool accepted) => failures = accepted ? 0 : failures + 1;

    /// <summary>Runs <paramref name="check"/> after the current delay; an exception is an error, not a rejection, and is not counted.</summary>
    public async Task<bool> CheckAsync(Func<Task<bool>> check)
    {
        if (Delay > TimeSpan.Zero) await Task.Delay(Delay);
        var accepted = await check();
        Record(accepted);
        return accepted;
    }
}
