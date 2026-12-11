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

    /// <summary>Outside a SettingsCard, which names its content from the header, a ComboBox needs its own label.</summary>
    [Fact]
    public void Combo_Boxes_Have_A_Label()
    {
        var strings = AppSources.Catalog("en-US");
        var violations = new List<string>();
        foreach (var (relative, document) in AppSources.AppXaml())
        {
            foreach (var box in document.Descendants().Where(e => e.Name.LocalName == "ComboBox"))
            {
                var uid = (string?)box.Attribute(XName.Get("Uid", "http://schemas.microsoft.com/winfx/2006/xaml"));
                var labelled = box.Ancestors().Any(a => a.Name.LocalName == "SettingsCard")
                    || box.Attribute("Header") is not null || box.Attribute("AutomationProperties.Name") is not null
                    || uid is not null && (strings.ContainsKey(uid + ".Header")
                        || strings.ContainsKey(uid + ".[using:Microsoft.UI.Xaml.Automation]AutomationProperties.Name"));
                if (!labelled)
                {
                    violations.Add($"{relative}: {(string?)box.Attribute(XName.Get("Name", "http://schemas.microsoft.com/winfx/2006/xaml"))}");
                }
            }
        }

        Assert.True(violations.Count == 0, string.Join(Environment.NewLine, violations));
    }
}
