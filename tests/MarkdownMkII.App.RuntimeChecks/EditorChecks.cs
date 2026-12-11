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

    public static string Run()
    {
        var app = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "MarkdownMkII.App");
        var window = app.GetType("MarkdownMkII.App", throwOnError: true)!.GetProperty("MainWindow")!.GetValue(null)
            ?? throw new InvalidOperationException("The main window is not open.");
        dynamic frame = Field(window, "ContentFrame");
        object? page = frame.Content;
        if (page is null || page.GetType().Name != "EditorPage") throw new InvalidOperationException("Open a note in the editor first.");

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

    /// <summary>
    /// Invoke after leaving an open note for Settings or Info. The view model can still hold the old page,
    /// which must have dropped the note's text, preview and panels, so a lock while away leaves nothing behind.
    /// </summary>
    public static string RunAfterLeaving()
    {
        var app = AppDomain.CurrentDomain.GetAssemblies().Single(assembly => assembly.GetName().Name == "MarkdownMkII.App");
        var window = app.GetType("MarkdownMkII.App", throwOnError: true)!.GetProperty("MainWindow")!.GetValue(null)
            ?? throw new InvalidOperationException("The main window is not open.");
        dynamic frame = Field(window, "ContentFrame");
        object? shown = frame.Content;
        if (shown?.GetType().Name == "EditorPage") throw new InvalidOperationException("Open Settings or Info first.");
        var viewModel = Field(window, "Editor");
        var host = viewModel.GetType().GetField("host", Members)!.GetValue(viewModel);
        if (host is null) return "PASS: the view model holds no editor page.";

        dynamic page = host;
        object document = page.EditorBox.Document;
        var getText = document.GetType().GetMethod("GetText")!;
        var arguments = new object?[] { Enum.ToObject(getText.GetParameters()[0].ParameterType, 0), null };
        getText.Invoke(document, arguments);
        var failures = new List<string>();
        if (((string?)arguments[1])?.TrimEnd('\r', '\0').Length > 0) failures.Add("The editor still holds text.");
        if (page.PreviewHost.Content is not null) failures.Add("The preview is still drawn.");
        if (page.OutlineList.ItemsSource is not null || page.OutgoingList.ItemsSource is not null || page.BacklinksList.ItemsSource is not null)
            failures.Add("The outline panels still list rows.");
        if (page.MinimapCanvas.Children.Count > 0 || page.LineNumbers.Children.Count > 0) failures.Add("The minimap or the gutter is still drawn.");
        if (((string)page.StatusPath.Text).Length > 0) failures.Add("The status bar still shows the note.");
        if (failures.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        return "PASS: the page the view model holds is empty.";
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
