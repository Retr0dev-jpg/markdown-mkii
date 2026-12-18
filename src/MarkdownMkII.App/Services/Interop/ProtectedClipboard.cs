using System.Runtime.InteropServices;
using Windows.ApplicationModel.DataTransfer;

namespace MarkdownMkII.Services.Interop;

/// <summary>
/// Clipboard writes for protected-note text: kept out of clipboard history (Win+V) and cloud clipboard, and
/// cleared on lock unless something else has been copied since.
/// </summary>
internal static class ProtectedClipboard
{
    private static uint protectedSequence;

    public static void SetContent(DataPackage package, bool isProtected)
    {
        if (!isProtected)
        {
            Clipboard.SetContent(package);
            return;
        }

        Clipboard.SetContentWithOptions(package, new ClipboardContentOptions { IsAllowedInHistory = false, IsRoamable = false });
        try
        {
            // Render every format now, so the sequence number recorded below stays the same until the next copy.
            Clipboard.Flush();
        }
        catch (COMException ex)
        {
            DiagnosticsService.LogError("Clipboard", "Clipboard flush failed", ex);
        }

        protectedSequence = GetClipboardSequenceNumber();
    }

    /// <summary>Clears the clipboard if it still holds the last protected copy. Called on lock.</summary>
    public static void ClearIfProtected()
    {
        if (protectedSequence == 0)
        {
            return;
        }

        try
        {
            if (GetClipboardSequenceNumber() == protectedSequence)
            {
                Clipboard.Clear();
            }
        }
        catch (Exception ex) when (ex is COMException or UnauthorizedAccessException)
        {
            DiagnosticsService.LogError("Clipboard", "Clipboard could not be cleared on lock", ex);
        }
        finally
        {
            protectedSequence = 0;
        }
    }

    [DllImport("user32.dll", ExactSpelling = true)]
    private static extern uint GetClipboardSequenceNumber();
}
