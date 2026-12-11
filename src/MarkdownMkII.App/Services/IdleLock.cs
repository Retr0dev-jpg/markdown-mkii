namespace MarkdownMkII.Services;

/// <summary>
/// The idle-lock intervals offered in settings. The archive row that stores the choice is not sealed, so any
/// other value (for example written by another tool) falls back to the default instead of weakening the lock.
/// </summary>
internal static class IdleLock
{
    public const int DefaultMinutes = 5;
    public static readonly int[] Choices = [1, 5, 15, 30];

    public static int Effective(int stored) => Array.IndexOf(Choices, stored) >= 0 ? stored : DefaultMinutes;
}
