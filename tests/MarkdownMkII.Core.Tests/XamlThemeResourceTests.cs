using System.Xml.Linq;

namespace MarkdownMkII.Core.Tests;

public class XamlThemeResourceTests
{
    private static readonly XNamespace Xaml = "http://schemas.microsoft.com/winfx/2006/xaml";

    /// <summary>
    /// A StaticResource alias, or a brush built from a theme resource, is resolved once when its dictionary is parsed:
    /// outside ThemeDictionaries it keeps the brushes of the theme active at that moment, also in high contrast.
    /// </summary>
    [Fact]
    public void Theme_Dependent_Resources_Live_In_Theme_Dictionaries()
    {
        var app = Path.Combine(ResourceParityTests.FindRepoRoot(), "src", "MarkdownMkII.App");
        var violations = new List<string>();
        foreach (var path in Directory.EnumerateFiles(app, "*.xaml", SearchOption.AllDirectories))
        {
            var relative = Path.GetRelativePath(app, path);
            if (relative.StartsWith("bin" + Path.DirectorySeparatorChar) || relative.StartsWith("obj" + Path.DirectorySeparatorChar))
            {
                continue;
            }

            foreach (var resources in XDocument.Load(path).Descendants().Where(e => e.Name.LocalName.EndsWith(".Resources", StringComparison.Ordinal)))
            {
                foreach (var resource in resources.Descendants())
                {
                    var themeDependent = resource.Name.LocalName == "StaticResource"
                        || resource.Attributes().Any(a => a.Value.StartsWith("{ThemeResource", StringComparison.Ordinal));
                    // Style setters are evaluated for each element, so they follow its theme.
                    var scoped = resource.Ancestors().TakeWhile(a => a != resources)
                        .Any(a => a.Name.LocalName is "Style" or "ResourceDictionary.ThemeDictionaries");
                    if (themeDependent && !scoped)
                    {
                        violations.Add($"{relative}: {(string?)resource.Attribute(Xaml + "Key")}");
                    }
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
