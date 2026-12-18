namespace MarkdownMkII.Core.Tests;

/// <summary>Enforces the encoding rule in AGENTS.md: source and project files carry a UTF-8 BOM, Markdown, JSON and YAML do not.</summary>
public class RepositoryEncodingTests
{
    private static readonly string[] WithBom = [".cs", ".xaml", ".resw", ".csproj", ".props", ".targets", ".slnx", ".appxmanifest", ".manifest", ".pubxml", ".ps1"];
    private static readonly string[] WithoutBom = [".md", ".json", ".yml", ".yaml"];
    private static readonly string[] SkippedDirectories = ["bin", "obj", ".git", ".vs", ".vscode", ".idea", ".cursor", ".claude", ".artifacts", "artifacts", ".packages", "TestResults", "node_modules", "AppPackages", "BundleArtifacts"];

    [Fact]
    public void Files_Follow_The_Bom_Rule()
    {
        var root = FindRepoRoot();
        var violations = new List<string>();
        foreach (var path in Enumerate(root))
        {
            var extension = Path.GetExtension(path).ToLowerInvariant();
            var wantsBom = WithBom.Contains(extension);
            if (!wantsBom && !WithoutBom.Contains(extension))
            {
                continue;
            }

            if (HasBom(path) != wantsBom)
            {
                violations.Add(Path.GetRelativePath(root, path) + (wantsBom ? " (missing BOM)" : " (unexpected BOM)"));
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    private static IEnumerable<string> Enumerate(string directory)
    {
        foreach (var file in Directory.EnumerateFiles(directory))
        {
            yield return file;
        }

        foreach (var child in Directory.EnumerateDirectories(directory))
        {
            if (SkippedDirectories.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
            {
                continue;
            }

            foreach (var file in Enumerate(child))
            {
                yield return file;
            }
        }
    }

    private static bool HasBom(string path)
    {
        Span<byte> head = stackalloc byte[3];
        using var stream = File.OpenRead(path);
        return stream.Read(head) == 3 && head[0] == 0xEF && head[1] == 0xBB && head[2] == 0xBF;
    }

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
