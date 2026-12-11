using System.Reflection;

namespace MarkdownMkII.RuntimeChecks;

/// <summary>
/// Invoke on the UI thread of the running WinUI process from Visual Studio's Immediate window, with a
/// long note open in the editor. Compares the line numbers and the current-line band on screen with
/// the editor's own line positions, which portable tests cannot lay out.
/// </summary>
public static class EditorChecks
{
    private const BindingFlags Members = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;

    private static object? leftPage;

    public static string Run()
    {
        var page = ShownEditorPage(MainWindow());

        dynamic scroller = Field(page, "editorScroller");
        dynamic editor = Field(page, "EditorBox");
        var lineNumbers = Field(page, "LineNumbers");
        dynamic canvas = lineNumbers;
        var lineTop = page.GetType().GetMethod("EditorLineTop", Members)!;
        double Top(int line) => (double)lineTop.Invoke(page, [line])!;
        var rowBaseline = (double)Field(page, "rowBaseline");
        var labelBaseline = (double)Field(page, "labelBaseline");
        var getTop = lineNumbers.GetType().GetMethod("GetTop", BindingFlags.Public | BindingFlags.Static)!;

        double offset = scroller.VerticalOffset;
        double viewport = editor.ActualHeight;
        double row = editor.FontSize * 1.35;
        var failures = new List<string>();
        int first = 0, previous = 0, count = 0;
        foreach (var child in canvas.Children)
        {
            var line = int.Parse((string)child.Text) - 1;
            var expected = Top(line) - offset;
            var shown = (double)getTop.Invoke(null, [child])! - rowBaseline + labelBaseline;
            if (Math.Abs(shown - expected) > 1) failures.Add($"Line {line + 1}: number at {shown:0.#}, text at {expected:0.#}.");
            if (expected + row <= 0 || expected >= viewport) failures.Add($"Line {line + 1} is numbered but outside the viewport ({expected:0.#}).");
            if (count > 0 && line <= previous) failures.Add($"Line {line + 1} follows line {previous + 1}.");
            if (count == 0)
            {
                first = line;
                if (line > 0 && Top(line - 1) < Top(line) && Top(line - 1) - offset + row > 0)
                    failures.Add($"Line {line} is visible but has no number.");
            }
            previous = line;
            count++;
        }
        if (count == 0) failures.Add("No line numbers are shown.");

        dynamic band = Field(page, "CurrentLineHighlight");
        var bandShown = band.Visibility.ToString() == "Visible";
        if (bandShown)
        {
            dynamic note = Field(Field(page, "ViewModel"), "CurrentNote");
            int caret = editor.Document.Selection.StartPosition;
            int caretLine = note.Metrics.Lines.LineOfOffset(caret);
            dynamic transform = Field(page, "CurrentLineOffset");
            double bandTop = transform.Y;
            var expected = Top(caretLine) - offset;
            if (Math.Abs(bandTop - expected) > 1) failures.Add($"Current-line band at {bandTop:0.#}, caret line {caretLine + 1} at {expected:0.#}.");
        }

        // After dragging either splitter the work area must still follow the window, and a hidden outline takes no room.
        dynamic workGrid = Field(page, "WorkGrid");
        foreach (var column in workGrid.ColumnDefinitions)
        {
            if (column.Width.GridUnitType.ToString() != "Star") failures.Add($"The work area is fixed at {column.ActualWidth:0} px.");
            break;
        }
        dynamic outlinePanel = Field(page, "OutlinePanel");
        dynamic outlineColumn = Field(page, "OutlineColumn");
        if (outlinePanel.Visibility.ToString() != "Visible" && outlineColumn.ActualWidth > 0)
            failures.Add($"The hidden outline still takes {outlineColumn.ActualWidth:0} px.");

        if (failures.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        return $"PASS: {count} line numbers from line {first + 1} match the text at offset {offset:0}; " +
            $"current-line band {(bandShown ? "aligned" : "hidden")}; panes follow the window.";
    }

    /// <summary>Invoke with a note open in the editor, just before leaving it; <see cref="RunAfterLeaving"/> then inspects that page.</summary>
    public static string RememberPage()
    {
        leftPage = ShownEditorPage(MainWindow());
        return "Now switch to Settings or Info, pause again, and evaluate RunAfterLeaving().";
    }

    /// <summary>
    /// Invoke after leaving the page that <see cref="RememberPage"/> saw for Settings or Info. The view model must have
    /// let it go, and the page must have dropped the note's text, preview and panels, so a lock while away leaves nothing behind.
    /// </summary>
    public static string RunAfterLeaving()
    {
        var window = MainWindow();
        dynamic frame = Field(window, "ContentFrame");
        object? shown = frame.Content;
        if (shown?.GetType().Name == "EditorPage") throw new InvalidOperationException("Open Settings or Info first.");
        // The view model's own reference is cleared on unload, so it cannot lead to the page left behind.
        var page = leftPage ?? throw new InvalidOperationException("Evaluate RememberPage() with a note open in the editor first.");
        leftPage = null;

        var failures = new List<string>();
        var viewModel = Field(window, "Editor");
        if (viewModel.GetType().GetField("host", Members)!.GetValue(viewModel) is not null) failures.Add("The view model still holds an editor page.");
        // The named controls are private to the app assembly: dynamic binding from here cannot reach them.
        dynamic editor = Field(page, "EditorBox");
        object document = editor.Document;
        var getText = document.GetType().GetMethod("GetText")!;
        var arguments = new object?[] { Enum.ToObject(getText.GetParameters()[0].ParameterType, 0), null };
        getText.Invoke(document, arguments);
        if (((string?)arguments[1])?.TrimEnd('\r', '\0').Length > 0) failures.Add("The editor still holds text.");
        dynamic preview = Field(page, "PreviewHost");
        if (preview.Content is not null) failures.Add("The preview is still drawn.");
        dynamic outline = Field(page, "OutlineList"), outgoing = Field(page, "OutgoingList"), backlinks = Field(page, "BacklinksList");
        if (outline.ItemsSource is not null || outgoing.ItemsSource is not null || backlinks.ItemsSource is not null)
            failures.Add("The outline panels still list rows.");
        dynamic minimap = Field(page, "MinimapCanvas"), gutter = Field(page, "LineNumbers");
        if (minimap.Children.Count > 0 || gutter.Children.Count > 0) failures.Add("The minimap or the gutter is still drawn.");
        dynamic status = Field(page, "StatusPath");
        if (((string)status.Text).Length > 0) failures.Add("The status bar still shows the note.");
        if (failures.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        return "PASS: the view model let the editor page go, and the page is empty.";
    }

    private static object MainWindow()
    {
        var app = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "MarkdownMkII.App");
        return app.GetType("MarkdownMkII.App", throwOnError: true)!.GetProperty("MainWindow")!.GetValue(null)
            ?? throw new InvalidOperationException("The main window is not open.");
    }

    private static object ShownEditorPage(object window)
    {
        dynamic frame = Field(window, "ContentFrame");
        object? page = frame.Content;
        if (page is null || page.GetType().Name != "EditorPage") throw new InvalidOperationException("Open a note in the editor first.");
        return page;
    }

    private static object Field(object target, string name)
    {
        for (var type = target.GetType(); type is not null; type = type.BaseType)
        {
            MemberInfo? member = type.GetField(name, Members) ?? (MemberInfo?)type.GetProperty(name, Members);
            if (member is null) continue;
            var value = member is FieldInfo field ? field.GetValue(target) : ((PropertyInfo)member).GetValue(target);
            return value ?? throw new InvalidOperationException($"{name} is not set yet.");
        }
        throw new MissingMemberException(target.GetType().Name, name);
    }
}
