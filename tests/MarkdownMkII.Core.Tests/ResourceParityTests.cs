using System.Text.RegularExpressions;

namespace MarkdownMkII.Core.Tests;

public class ResourceParityTests
{
    // Keys built at run time: "NoteColor" + color, "Bulk" + BulkAction, "CommandCategory" + group, "SettingsOption." + value.
    private static readonly string[] DynamicPrefixes = ["NoteColor", "Bulk", "CommandCategory", "SettingsOption."];
    private static readonly Regex Call = new(@"\bStrings\.(T|Format|Get)\(");
    private static readonly Regex Literal = new("\"((?:[^\"\\\\\\r\\n]|\\\\.)*)\"");

    [Fact]
    public void Italian_And_English_Share_The_Same_Keys()
    {
        var italian = AppSources.Catalog("it").Keys.ToHashSet(StringComparer.Ordinal);
        var english = AppSources.Catalog("en-US").Keys.ToHashSet(StringComparer.Ordinal);
        Assert.True(italian.Count > 20);
        Assert.Equal(italian, english);
    }

    /// <summary>Strings.Format returns the raw template when a translation names a placeholder the code does not pass.</summary>
    [Fact]
    public void Italian_And_English_Use_The_Same_Placeholders()
    {
        var italian = AppSources.Catalog("it");
        var mismatches = AppSources.Catalog("en-US")
            .Where(entry => italian.TryGetValue(entry.Key, out var other) && !Placeholders(entry.Value).SetEquals(Placeholders(other)))
            .Select(entry => entry.Key)
            .ToList();
        Assert.True(mismatches.Count == 0, string.Join(Environment.NewLine, mismatches));
    }

    [Fact]
    public void Every_Formula_And_Diagram_Error_Code_Is_Localized()
    {
        var keys = AppSources.Catalog("it");
        var expected = Enum.GetNames<MkTeX.MathErrorCode>().Select(code => "MathError_" + code)
            .Concat(Enum.GetNames<MkMermaid.MermaidErrorCode>().Select(code => "DiagramError_" + code));
        Assert.All(expected, key => Assert.Contains(key, keys.Keys));
    }

    /// <summary>A missing key shows its own name in the interface.</summary>
    [Fact]
    public void Keys_Used_In_Code_And_Xaml_Exist()
    {
        var keys = AppSources.Catalog("en-US");
        var missing = new List<string>();
        foreach (var path in AppSources.SourceFiles("*.cs"))
        {
            missing.AddRange(CodeKeys(File.ReadAllText(path)).Where(key => !keys.ContainsKey(key)).Select(key => $"{Path.GetFileName(path)}: {key}"));
        }

        foreach (var (relative, document) in AppSources.AppXaml())
        {
            var text = document.ToString();
            missing.AddRange(XamlKeys(text).Where(key => !keys.ContainsKey(key)).Select(key => $"{relative}: {key}"));
            missing.AddRange(Uids(text).Where(uid => !keys.Keys.Any(key => key.StartsWith(uid + ".", StringComparison.Ordinal)))
                .Select(uid => $"{relative}: x:Uid {uid}"));
        }

        foreach (var path in AppSources.SourceFiles("*.appxmanifest"))
        {
            missing.AddRange(ManifestKeys(File.ReadAllText(path)).Where(key => !keys.ContainsKey(key)).Select(key => $"{Path.GetFileName(path)}: {key}"));
        }

        Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
    }

    /// <summary>Unused strings double the translation and review work and hide the real ones.</summary>
    [Fact]
    public void Every_Key_Is_Used()
    {
        var literals = AppSources.SourceFiles("*.cs").SelectMany(path => Literal.Matches(File.ReadAllText(path)).Select(m => m.Groups[1].Value)).ToHashSet(StringComparer.Ordinal);
        var xaml = AppSources.AppXaml().Select(file => file.Document.ToString()).ToList();
        literals.UnionWith(xaml.SelectMany(XamlKeys));
        literals.UnionWith(AppSources.SourceFiles("*.appxmanifest").SelectMany(path => ManifestKeys(File.ReadAllText(path))));
        var uids = xaml.SelectMany(Uids).ToHashSet(StringComparer.Ordinal);
        var dynamic = Enum.GetNames<MkTeX.MathErrorCode>().Select(code => "MathError_" + code)
            .Concat(Enum.GetNames<MkMermaid.MermaidErrorCode>().Select(code => "DiagramError_" + code))
            .Concat(MarkdownMkII.Core.Text.MarkdownTemplates.Ids.Select(id => "Template." + id))
            .ToHashSet(StringComparer.Ordinal);

        var unused = AppSources.Catalog("en-US").Keys
            .Where(key => !literals.Contains(key) && !uids.Contains(key.Split('.')[0]) && !dynamic.Contains(key)
                && !DynamicPrefixes.Any(prefix => key.StartsWith(prefix, StringComparison.Ordinal)))
            .ToList();
        Assert.True(unused.Count == 0, $"{unused.Count} unused keys:{Environment.NewLine}{string.Join(Environment.NewLine, unused)}");
    }

    private static HashSet<string> Placeholders(string text) =>
        Regex.Matches(text, @"(?<!\{)\{(\d+)[^{}]*\}").Select(m => m.Groups[1].Value).ToHashSet(StringComparer.Ordinal);

    /// <summary>Literal keys passed to Strings.T, or as the key argument of Strings.Format and Strings.Get; concatenated prefixes are skipped.</summary>
    private static IEnumerable<string> CodeKeys(string source)
    {
        foreach (Match call in Call.Matches(source))
        {
            var arguments = Arguments(source, call.Index + call.Length);
            var key = call.Groups[1].Value == "T" ? arguments.ElementAtOrDefault(0) : arguments.ElementAtOrDefault(1);
            if (key is null)
            {
                continue;
            }

            foreach (Match literal in Literal.Matches(key))
            {
                var concatenated = key[..literal.Index].TrimEnd().EndsWith('+') || key[(literal.Index + literal.Length)..].TrimStart().StartsWith('+');
                if (!concatenated)
                {
                    yield return Regex.Unescape(literal.Groups[1].Value);
                }
            }
        }
    }

    /// <summary>Top-level arguments of a call, from just after its opening parenthesis.</summary>
    private static List<string> Arguments(string source, int start)
    {
        var arguments = new List<string>();
        var depth = 0;
        var begin = start;
        for (var i = start; i < source.Length; i++)
        {
            var c = source[i];
            if (c == '"')
            {
                for (i++; i < source.Length && source[i] != '"'; i++)
                {
                    if (source[i] == '\\') i++;
                }
            }
            else if (c is '(' or '[' or '{')
            {
                depth++;
            }
            else if (c is ')' or ']' or '}' && depth > 0)
            {
                depth--;
            }
            else if (c == ')' || c == ',' && depth == 0)
            {
                arguments.Add(source[begin..i]);
                if (c == ')') break;
                begin = i + 1;
            }
        }

        return arguments;
    }

    /// <summary>Keys in x:Bind calls such as Strings.Format('Resources', 'Key', Value).</summary>
    private static IEnumerable<string> XamlKeys(string xaml) =>
        Regex.Matches(xaml, @"\bStrings\.(T|Format|Get)\(([^)]*)\)").SelectMany(call =>
        {
            var literals = Regex.Matches(call.Groups[2].Value, "'([^']*)'").Select(m => m.Groups[1].Value).ToList();
            var index = call.Groups[1].Value == "T" ? 0 : 1;
            return literals.Count > index ? [literals[index]] : Array.Empty<string>();
        });

    private static IEnumerable<string> Uids(string xaml) => Regex.Matches(xaml, "x:Uid=\"([^\"]+)\"").Select(m => m.Groups[1].Value);

    private static IEnumerable<string> ManifestKeys(string manifest) => Regex.Matches(manifest, @"ms-resource:([\w.]+)").Select(m => m.Groups[1].Value);
}
