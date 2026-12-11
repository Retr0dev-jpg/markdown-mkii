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
}
