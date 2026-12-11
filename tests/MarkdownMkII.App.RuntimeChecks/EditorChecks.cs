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

        if (failures.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));
        return $"PASS: {count} line numbers from line {first + 1} match the text at offset {offset:0}; " +
            $"current-line band {(bandShown ? "aligned" : "hidden")}.";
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
