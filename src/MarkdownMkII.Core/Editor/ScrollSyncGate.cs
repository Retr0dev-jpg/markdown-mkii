namespace MarkdownMkII.Core.Editor;

public enum ScrollPane { Editor, Preview }

/// <summary>
/// Decides when the editor and the preview follow each other's scrolling. A pane the app scrolled
/// reports its own events later and asynchronously; they are echoes until that pane's final event,
/// so they never start a sync back. User scrolls queue at most one pending sync, run once per frame.
/// </summary>
public sealed class ScrollSyncGate
{
    private bool editorEcho, previewEcho;
    private ScrollPane? pending;

    /// <summary>The pane whose user scroll waits to be applied to the other pane.</summary>
    public ScrollPane? Pending => pending;

    /// <summary>Call before the app scrolls <paramref name="pane"/> to follow the other one.</summary>
    public void Driving(ScrollPane pane)
    {
        SetEcho(pane, true);
        if (pending == pane) pending = null;
    }

    /// <summary>The scroll requested by <see cref="Driving"/> did not move the pane, so no event will arrive.</summary>
    public void Settled(ScrollPane pane) => SetEcho(pane, false);

    /// <summary>Wheel, pointer or keyboard input on a pane: what follows is the user's scroll, not an echo.</summary>
    public void UserInput(ScrollPane pane) => SetEcho(pane, false);

    /// <summary>Records a ViewChanged event; true when it queued a sync that was not already pending.</summary>
    public bool Changed(ScrollPane pane, bool intermediate)
    {
        if (IsEcho(pane))
        {
            if (!intermediate) SetEcho(pane, false);
            return false;
        }
        if (intermediate) return false;
        var queued = pending is null;
        pending = pane;
        return queued;
    }

    /// <summary>Returns and clears the pending sync source.</summary>
    public ScrollPane? Take()
    {
        var source = pending;
        pending = null;
        return source;
    }

    public void Reset()
    {
        editorEcho = previewEcho = false;
        pending = null;
    }

    private bool IsEcho(ScrollPane pane) => pane == ScrollPane.Editor ? editorEcho : previewEcho;

    private void SetEcho(ScrollPane pane, bool value)
    {
        if (pane == ScrollPane.Editor) editorEcho = value;
        else previewEcho = value;
    }
}
