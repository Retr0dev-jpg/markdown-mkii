using System.Reflection;
using System.Runtime.ExceptionServices;

namespace MarkdownMkII.RuntimeChecks;

/// <summary>
/// Invoke on the UI thread of the running WinUI process from Visual Studio's Immediate window.
/// Draws the sample note with the real XAML renderers, which portable tests cannot load.
/// </summary>
public static class PreviewChecks
{
    public static string Run(string repositoryRoot)
    {
        var assemblies = AppDomain.CurrentDomain.GetAssemblies();
        var app = assemblies.Single(assembly => assembly.GetName().Name == "MarkdownMkII.App");
        var core = assemblies.Single(assembly => assembly.GetName().Name == "MarkdownMkII.Core");
        var sdk = assemblies.Single(assembly => assembly.GetName().Name == "Microsoft.Windows.SDK.NET");

        var markdown = File.ReadAllText(Path.Combine(repositoryRoot,
            "tests", "MarkdownMkII.App.RuntimeChecks", "Samples", "Formulas and diagrams.md"));
        var build = core.GetType("MarkdownMkII.Core.Preview.PreviewBuilder", throwOnError: true)!
            .GetMethod("Build", [typeof(string), typeof(string), typeof(IEnumerable<string>), core.GetType("MarkdownMkII.Core.Preview.NotePreviewContext", throwOnError: true)!])!;
        dynamic document = build.Invoke(null, [markdown, null, null, null])!;

        var failures = new List<string>();
        int formulas = 0, diagrams = 0;
        foreach (var block in document.Blocks)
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
        var clearCaches = app.GetType("MarkdownMkII.Preview.PreviewCaches", throwOnError: true)!
            .GetMethod("Clear", BindingFlags.Public | BindingFlags.Static)!;
        var unbounded = Activator.CreateInstance(sdk.GetType("Windows.Foundation.Size", throwOnError: true)!,
            double.PositiveInfinity, double.PositiveInfinity)!;

        var threadId = Environment.CurrentManagedThreadId;
        var exceptionCount = 0;
        void OnException(object? sender, FirstChanceExceptionEventArgs args)
        {
            if (Environment.CurrentManagedThreadId != threadId) return;
            exceptionCount++;
            failures.Add($"{args.Exception.GetType().Name} 0x{args.Exception.HResult:X8}: {args.Exception.Message}");
        }

        double height = 0;
        AppDomain.CurrentDomain.FirstChanceException += OnException;
        try
        {
            // The second pass starts from empty caches, as after locking protected notes.
            for (var pass = 0; pass < 2; pass++)
            {
                dynamic panel = render.Invoke(Activator.CreateInstance(rendererType), [document, null, 1.0])!;
                height = 0;
                var index = 0;
                foreach (var child in panel.Children)
                {
                    child.Measure((dynamic)unbounded);
                    if (!(child.DesiredSize.Height > 0)) failures.Add($"Pass {pass + 1}: block {index} has no height.");
                    height += child.DesiredSize.Height;
                    index++;
                }

                clearCaches.Invoke(null, null);
            }
        }
        finally
        {
            AppDomain.CurrentDomain.FirstChanceException -= OnException;
        }

        if (failures.Count != 0)
            throw new InvalidOperationException(string.Join(Environment.NewLine, failures));

        return $"PASS: {formulas} formulas and {diagrams} diagrams drawn twice ({height:0} px), caches cleared, " +
            $"{exceptionCount} first-chance exceptions.";
    }
}
