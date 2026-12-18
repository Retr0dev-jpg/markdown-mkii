using MarkdownMkII.Core.Models;

namespace MarkdownMkII.Core.Editor;

public enum Splitter { EditorPreview, Outline }

/// <summary>What a finished splitter drag stores; null values stay as they were.</summary>
public readonly record struct SplitLayout(double? EditorStar, double? PreviewStar, double? OutlineWidth);

/// <summary>The editor/preview ratio and the outline width set by dragging the editor's two splitters.</summary>
public static class PaneSplit
{
    public const double MinOutlineWidth = 140;
    public const double MaxOutlineWidth = 480;

    /// <summary>The outline width while its splitter is <paramref name="delta"/> pixels right of where the drag started.</summary>
    public static double DragOutline(double startWidth, double delta)
        => Math.Clamp(startWidth - delta, MinOutlineWidth, MaxOutlineWidth);

    /// <summary>
    /// The ratio changes only after a drag of the editor/preview splitter in a split view, and the outline width
    /// only after a drag of the outline splitter while the outline is shown: a hidden pane measures 0.
    /// </summary>
    public static SplitLayout End(Splitter splitter, EditorViewMode mode, bool outlineShown, double editorSize, double previewSize, double outlineWidth)
    {
        if (splitter == Splitter.Outline)
        {
            return outlineShown ? new(null, null, Math.Clamp(outlineWidth, MinOutlineWidth, MaxOutlineWidth)) : default;
        }

        if (mode is not (EditorViewMode.Split or EditorViewMode.SplitVertical))
        {
            return default;
        }

        var editor = Math.Max(1, editorSize);
        var preview = Math.Max(1, previewSize);
        var total = editor + preview;
        return new(Math.Clamp(editor / total * 2, 0.2, 8), Math.Clamp(preview / total * 2, 0.2, 8), null);
    }
}
