namespace MarkdownMkII.Services;

/// <summary>
/// Runs the body of an async event handler or of fire-and-forget work. A failure is logged instead of
/// reaching the dispatcher, so <c>async void</c> handlers can await it and <c>_ = SafeTask.RunAsync(...)</c> is safe.
/// Cancellation is expected and is not logged.
/// </summary>
public static class SafeTask
{
    public static async Task RunAsync(string stage, Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (OperationCanceledException)
        {
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError(stage, "Background operation failed", ex);
        }
    }
}
