using System.Xml.Linq;

namespace MarkdownMkII.Core.Tests;

public class XamlAccessibilityTests
{
    /// <summary>A button repeated on every row of a list must say which item it acts on.</summary>
    [Fact]
    public void Buttons_In_Item_Templates_Name_Their_Item()
    {
        var violations = new List<string>();
        foreach (var (relative, document) in AppSources.AppXaml())
        {
            foreach (var button in document.Descendants().Where(e => e.Name.LocalName == "DataTemplate")
                .SelectMany(template => template.Descendants().Where(e => e.Name.LocalName.EndsWith("Button", StringComparison.Ordinal))))
            {
                var name = (string?)button.Attribute("AutomationProperties.Name");
                if (name is null || !name.Contains("{x:Bind", StringComparison.Ordinal))
                {
                    violations.Add($"{relative}: {button.Name.LocalName} {(string?)button.Attribute(XName.Get("Uid", "http://schemas.microsoft.com/winfx/2006/xaml"))}");
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
