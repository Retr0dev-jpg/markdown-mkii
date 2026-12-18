using System.Xml.Linq;

namespace MarkdownMkII.Core.Tests;

/// <summary>Reads the WinUI app sources as files, since the portable tests cannot load the app.</summary>
internal static class AppSources
{
    private static readonly string[] BuildOutputs = ["bin", "obj"];

    public static string RepoRoot { get; } = FindRepoRoot();

    public static string AppDirectory => Path.Combine(RepoRoot, "src", "MarkdownMkII.App");

    /// <summary>Files under src that match the pattern, without build outputs.</summary>
    public static IEnumerable<string> SourceFiles(string pattern) =>
        Directory.EnumerateFiles(Path.Combine(RepoRoot, "src"), pattern, SearchOption.AllDirectories)
            .Where(path => !Path.GetRelativePath(RepoRoot, path).Split(Path.DirectorySeparatorChar).Any(BuildOutputs.Contains));

    public static IEnumerable<(string Relative, XDocument Document)> AppXaml() =>
        SourceFiles("*.xaml").Where(path => path.StartsWith(AppDirectory, StringComparison.OrdinalIgnoreCase))
            .Select(path => (Path.GetRelativePath(AppDirectory, path), XDocument.Load(path)));

    /// <summary>Key and value of every string in a resw file, for "it" or "en-US".</summary>
    public static IReadOnlyDictionary<string, string> Catalog(string language) =>
        XDocument.Load(Path.Combine(AppDirectory, "Strings", language, "Resources.resw")).Root!
            .Elements("data")
            .ToDictionary(element => (string)element.Attribute("name")!, element => (string?)element.Element("value") ?? "", StringComparer.Ordinal);

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
