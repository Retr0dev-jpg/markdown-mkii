namespace MarkdownMkII.Core.Tests;

public class XamlLayoutTests
{
    /// <summary>A horizontal StackPanel measures its children with infinite width, so their text never trims.</summary>
    [Fact]
    public void Trimmed_Text_Is_Not_In_A_Horizontal_Stack()
    {
        var violations = AppSources.AppXaml()
            .SelectMany(file => file.Document.Descendants()
                .Where(e => e.Name.LocalName == "TextBlock" && e.Attribute("TextTrimming") is not null
                    && e.Parent is { } parent && parent.Name.LocalName == "StackPanel" && (string?)parent.Attribute("Orientation") == "Horizontal")
                .Select(e => $"{file.Relative}: {(string?)e.Attribute(System.Xml.Linq.XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml")) ?? (string?)e.Attribute("Text")}"))
            .ToList();
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    /// <summary>12 is the smallest size of the Fluent type ramp (Caption); smaller text is hard to read.</summary>
    [Fact]
    public void Text_Is_At_Least_Caption_Size()
    {
        var violations = new List<string>();
        foreach (var (relative, document) in AppSources.AppXaml())
        {
            var sizes = document.Descendants().Where(e => e.Name.LocalName == "TextBlock").Select(e => (string?)e.Attribute("FontSize"))
                .Concat(document.Descendants().Where(e => e.Name.LocalName == "Style" && (string?)e.Attribute("TargetType") == "TextBlock")
                    .SelectMany(style => style.Elements().Where(s => (string?)s.Attribute("Property") == "FontSize").Select(s => (string?)s.Attribute("Value"))));
            violations.AddRange(sizes.Where(size => double.TryParse(size, System.Globalization.CultureInfo.InvariantCulture, out var points) && points < 12)
                .Select(size => $"{relative}: FontSize {size}"));
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }

    /// <summary>Settings rows line up only if every top-level card has an icon; cards inside an expander do not need one.</summary>
    [Fact]
    public void Top_Level_Settings_Cards_Have_An_Icon()
    {
        var violations = AppSources.AppXaml()
            .SelectMany(file => file.Document.Descendants()
                .Where(e => e.Name.LocalName is "SettingsCard" or "SettingsExpander"
                    && !e.Ancestors().Any(a => a.Name.LocalName == "SettingsExpander.Items")
                    && e.Attribute("HeaderIcon") is null && !e.Elements().Any(c => c.Name.LocalName.EndsWith(".HeaderIcon", StringComparison.Ordinal)))
                .Select(e => $"{file.Relative}: {(string?)e.Attribute(System.Xml.Linq.XName.Get("Uid", "http://schemas.microsoft.com/winfx/2006/xaml")) ?? (string?)e.Attribute("Header")}"))
            .ToList();
        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
