using System.Reflection;
using System.Runtime.ExceptionServices;

namespace MarkdownMkII.RuntimeChecks;

/// <summary>
/// Invoke on the UI thread of the running WinUI process from Visual Studio's Immediate window.
/// Draws the sample notes with the real XAML renderers, which portable tests cannot load.
/// </summary>
public static class PreviewChecks
{
    private static readonly string[] Samples = ["Formulas and diagrams.md", "Links and images.md"];

    public static string Run(string repositoryRoot)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var app = assemblies.Single(assembly => assembly.GetName().Name == "MarkdownMkII.App");
        var core = assemblies.Single(assembly => assembly.GetName().Name == "MarkdownMkII.Core");
        var sdk = assemblies.Single(assembly => assembly.GetName().Name == "Microsoft.Windows.SDK.NET");
        var themeType = assemblies.Select(assembly => assembly.GetType("Microsoft.UI.Xaml.ElementTheme")).Single(type => type is not null)!;

        var build = core.GetType("MarkdownMkII.Core.Preview.PreviewBuilder", throwOnError: true)!
            .GetMethod("Build", [typeof(string), typeof(string), typeof(IEnumerable<string>), core.GetType("MarkdownMkII.Core.Preview.NotePreviewContext", throwOnError: true)!])!;
        var documents = Samples.ToDictionary(name => name, name => (object)build.Invoke(null,
            [File.ReadAllText(Path.Combine(repositoryRoot, "tests", "MarkdownMkII.App.RuntimeChecks", "Samples", name)), null, null, null])!);

        var failures = new List<string>();
        int formulas = 0, diagrams = 0;
        foreach (var block in ((dynamic)documents[Samples[0]]).Blocks)
        {
            switch (((object)block).GetType().Name)
            {
                case "MathBlockIr":
                    formulas++;
                    if (block.Layout.Error is not null) failures.Add($"Formula at line {block.SourceLine}: {block.Layout.Error.Code}");
                    break;
                case "DiagramBlockIr":
                    diagrams++;
                    if (block.Diagram.Error is not null) failures.Add($"Diagram at line {block.SourceLine}: {block.Diagram.Error.Code}");
                    break;
            }
        }

        if (formulas == 0 || diagrams == 0)
            failures.Add("The sample note has no formulas or diagrams.");

        var rendererType = app.GetType("MarkdownMkII.Preview.PreviewRenderer", throwOnError: true)!;
        var render = rendererType.GetMethod("Render")!;
        var renderPages = rendererType.GetMethod("RenderPages")!;
        var clearCaches = app.GetType("MarkdownMkII.Preview.PreviewCaches", throwOnError: true)!
            .GetMethod("Clear", BindingFlags.Public | BindingFlags.Static)!;
        var unbounded = Activator.CreateInstance(sdk.GetType("Windows.Foundation.Size", throwOnError: true)!,
            double.PositiveInfinity, double.PositiveInfinity)!;
        // The app theme is set on the window content, which may differ from the Windows theme.
        dynamic root = ((dynamic)app.GetType("MarkdownMkII.App", throwOnError: true)!
            .GetProperty("MainWindow", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!).Content;
        var originalTheme = root.RequestedTheme;

        var threadId = Environment.CurrentManagedThreadId;
        var exceptionCount = 0;
        void OnException(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (Environment.CurrentManagedThreadId != threadId) return;
            exceptionCount++;
            failures.Add($"{args.Exception.GetType().Name} 0x{args.Exception.HResult:X8}: {args.Exception.Message}");
        }

        void Measure(dynamic element, string where)
        {
            element.Measure((dynamic)unbounded);
            if (!(element.DesiredSize.Height > 0)) failures.Add($"{where} has no height.");
        }

        var drawings = 0;
        AppDomain.CurrentDomain.FirstChanceException += OnException;
        try
        {
            // Each theme pass ends with PreviewCaches.Clear(), as after locking protected notes.
            foreach (var theme in new[] { "Light", "Dark" })
            {
                root.RequestedTheme = (dynamic)Enum.Parse(themeType, theme);
                foreach (var (name, document) in documents)
                {
                    foreach (var zoom in new[] { 1.0, 2.0 })
                    {
                        dynamic panel = render.Invoke(Activator.CreateInstance(rendererType), [document, null, zoom])!;
                        var index = 0;
                        foreach (var child in panel.Children)
                            Measure(child, $"{theme}, {name}, zoom {zoom}: block {index++}");
                        drawings++;
                    }

                    var page = 0;
                    foreach (var printed in (System.Collections.IEnumerable)renderPages.Invoke(Activator.CreateInstance(rendererType), [document, null, 1.0])!)
                        Measure(printed, $"{theme}, {name}: print page {page++}");
                    drawings++;
                }

                clearCaches.Invoke(null, null);
            }
        }
        finally
        {
            root.RequestedTheme = originalTheme;
            AppDomain.CurrentDomain.FirstChanceException -= OnException;
        }

        if (failures.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));

        return $"PASS: {formulas} formulas and {diagrams} diagrams, linked images and formulas, {drawings} drawings " +
            $"in light and dark theme, at two zoom levels and as print pages; caches cleared, {exceptionCount} first-chance exceptions.";
    }
}
