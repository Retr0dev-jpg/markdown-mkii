namespace MarkdownMkII.Services;

/// <summary>Project identity shown in Information and used to open issues.</summary>
public static class AppLinks
{
    // Authors in Directory.Build.props: the SDK stamps it as the assembly company when Company is not set.
    public static readonly string Author = typeof(AppLinks).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyCompanyAttribute), false)
        .OfType<System.Reflection.AssemblyCompanyAttribute>().FirstOrDefault()?.Company ?? "";
    public const string License = "GNU General Public License v3.0";
    // RepositoryUrl in Directory.Build.props, embedded as assembly metadata.
    private static readonly string RepositoryUrl = typeof(AppLinks).Assembly
        .GetCustomAttributes(typeof(System.Reflection.AssemblyMetadataAttribute), false)
        .OfType<System.Reflection.AssemblyMetadataAttribute>()
        .FirstOrDefault(a => a.Key == "RepositoryUrl")?.Value?.TrimEnd('/') ?? "";
    public static readonly Uri Repository = new(RepositoryUrl);
    public static readonly Uri LicenseText = new(RepositoryUrl + "/blob/main/LICENSE");

    /// <summary>
    /// A new issue whose body is prefilled. GitHub rejects URLs longer than about 8 KB, and escaping can turn one
    /// character into nine, so the escaped body is kept under 6,000 characters, cut at the end of a line.
    /// </summary>
    public static Uri NewIssue(string body)
    {
        const int maxEscaped = 6000;
        var escaped = Uri.EscapeDataString(body);
        if (escaped.Length > maxEscaped)
        {
            var suffix = Uri.EscapeDataString("\n…");
            var budget = maxEscaped - suffix.Length;
            var kept = new List<string>();
            var length = 0;
            foreach (var line in body.Split('\n'))
            {
                var cost = Uri.EscapeDataString(line).Length + (kept.Count > 0 ? 3 : 0);
                if (length + cost > budget) break;
                kept.Add(line);
                length += cost;
            }
            if (kept.Count == 0)
            {
                var end = Math.Min(body.Length, budget / 9);
                if (end > 0 && char.IsHighSurrogate(body[end - 1])) end--;
                kept.Add(body[..end]);
            }
            escaped = Uri.EscapeDataString(string.Join("\n", kept)) + suffix;
        }
        return new Uri(RepositoryUrl + "/issues/new?body=" + escaped);
    }
}
