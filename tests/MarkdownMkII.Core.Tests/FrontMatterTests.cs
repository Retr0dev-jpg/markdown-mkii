using MarkdownMkII.Core.Text;

namespace MarkdownMkII.Core.Tests;

public class FrontMatterTests
{
    [Fact]
    public void Parses_Simple_Yaml()
    {
        Assert.True(FrontMatter.TryParse("title: Hello\nauthor: 'Ada'\n", out var fields));
        Assert.Equal("Hello", fields["title"]);
        Assert.Equal("Ada", fields["author"]);
    }

    [Fact]
    public void Upsert_Inserts_And_Updates_Fields()
    {
        var inserted = FrontMatter.Upsert("# Hello\n", "title", "Note");
        Assert.StartsWith("---\ntitle: Note\n---", inserted);
        Assert.Contains("# Hello", inserted);
        var updated = FrontMatter.Upsert("---\ntitle: Old\n---\n# Body\n", "title", "New");
        Assert.Contains("title: New", updated);
        Assert.Contains("# Body", updated);
        Assert.DoesNotContain("title: Old", updated);
    }

    private const string Rich = "---\ntitle: \"Hello: world\"\ndescription: |\n  Keep this\n  hello: world\n# comment\ntags:\n  - one\n  - two\n---\n\nBody\n";

    [Fact]
    public void Upsert_Preserves_Every_Other_Line()
    {
        var next = FrontMatter.Upsert(Rich, "project", "x");
        Assert.Equal(Rich.Replace("  - two\n---", "  - two\nproject: x\n---"), next);
    }

    [Fact]
    public void Parse_Reads_Block_Scalars_And_Lists_Without_Inventing_Keys()
    {
        Assert.True(FrontMatter.TrySplit(Rich, out var fields, out var body));
        Assert.Equal("Hello: world", fields["title"]);
        Assert.Equal("Keep this\nhello: world", fields["description"]);
        Assert.False(fields.ContainsKey("hello"));
        Assert.Equal(["one", "two"], FrontMatter.List(fields, "tags"));
        Assert.Equal("Body\n", body);
    }

    [Fact]
    public void Updating_A_Multiline_Value_Replaces_Only_That_Entry()
    {
        var next = FrontMatter.Upsert(Rich, "description", "short");
        Assert.Contains("description: short\n# comment\ntags:\n  - one", next);
        Assert.DoesNotContain("Keep this", next);
        Assert.EndsWith("---\n\nBody\n", next);
    }

    [Fact]
    public void Leading_Thematic_Break_Keeps_The_Body()
    {
        const string text = "---\n\nIntro: still the note\n\n---\n\nAfter";
        var next = FrontMatter.EnsureStatus(text);
        Assert.Contains("Intro: still the note", next);
        Assert.EndsWith("---\n\nAfter", next);
    }

    [Fact]
    public void Lists_Respect_Quotes()
    {
        var next = FrontMatter.EnsureAlias("---\naliases: [\"red, blue\", green]\n---\n", "new");
        Assert.Contains("aliases: [\"red, blue\", green, new]", next);
        FrontMatter.TrySplit(next, out var fields, out _);
        Assert.Equal(["red, blue", "green", "new"], FrontMatter.Aliases(fields));
    }

    [Fact]
    public void Sort_Rename_And_Remove_Keep_Values_And_Comments()
    {
        const string text = "---\n# about b\nb: 2\na: |\n  line\n---\nBody";
        Assert.Equal("---\na: |\n  line\n# about b\nb: 2\n---\nBody", FrontMatter.SortKeys(text));
        Assert.Equal("---\n# about b\nb: 2\nz: |\n  line\n---\nBody", FrontMatter.RenameKey(text, "a", "z"));
        Assert.Equal("---\n# about b\nb: 2\n---\nBody", FrontMatter.RemoveKey(text, "a"));
    }

    [Fact]
    public void Values_That_Yaml_Would_Misread_Are_Quoted_And_Read_Back()
    {
        var next = FrontMatter.Upsert("# Note\n", "title", "Ratio: 3 #1");
        Assert.StartsWith("---\ntitle: \"Ratio: 3 #1\"\n---", next);
        FrontMatter.TrySplit(next, out var fields, out _);
        Assert.Equal("Ratio: 3 #1", fields["title"]);
    }

    [Fact]
    public void Block_Scalars_Keep_Hash_Lines_And_Other_Values_Drop_Comments()
    {
        Assert.True(FrontMatter.TryParse(
            "notes: |\n  # Heading\n  text\n# margin comment\ntitle: Hello # note\ntags: [a, b] # todo\nquoted: \"a # b\" # c\nitems:\n  - x # first\n  - y\nempty: # nothing\nlink: https://x.com/#top\n",
            out var fields));
        Assert.Equal("# Heading\ntext", fields["notes"]);
        Assert.Equal("Hello", fields["title"]);
        Assert.Equal(["a", "b"], FrontMatter.List(fields, "tags"));
        Assert.Equal("a # b", fields["quoted"]);
        Assert.Equal(["x", "y"], FrontMatter.List(fields, "items"));
        Assert.Equal(string.Empty, fields["empty"]);
        Assert.Equal("https://x.com/#top", fields["link"]);
    }

    [Fact]
    public void Quoted_Block_List_Items_Keep_A_Hash()
    {
        const string text = "---\naliases:\n  - \"Issue #42\"\n  - 'Chapter #3' # comment\n  - x # first\n---\n";
        FrontMatter.TrySplit(text, out var fields, out _);
        Assert.Equal(["Issue #42", "Chapter #3", "x"], FrontMatter.Aliases(fields));
        Assert.Contains("aliases: [\"Issue #42\", \"Chapter #3\", x, New]", FrontMatter.EnsureAlias(text, "New"));
    }

    [Fact]
    public void Flow_Lists_And_Quoted_Values_May_Span_Lines()
    {
        Assert.True(FrontMatter.TryParse("tags: [a,\n  b]\ntitle: \"Hello\n  # world\"\nnext: x\n", out var fields));
        Assert.Equal(["a", "b"], FrontMatter.List(fields, "tags"));
        Assert.Equal("Hello # world", fields["title"]);
        Assert.Equal("x", fields["next"]);
    }

    [Fact]
    public void A_Quoted_Value_Is_One_List_Item_And_Separators_Are_Quoted_When_Written()
    {
        FrontMatter.TrySplit("---\naliases: \"Smith, John\"\n---\n", out var fields, out _);
        Assert.Equal(["Smith, John"], FrontMatter.Aliases(fields));
        Assert.Contains("aliases: [\"Smith, John\", New]", FrontMatter.EnsureAlias("---\naliases: \"Smith, John\"\n---\n", "New"));

        var block = FrontMatter.EnsureAlias("---\naliases:\n  - \"Rock; live\"\n  - a|b\n---\n", "New");
        Assert.Contains("aliases: [\"Rock; live\", \"a|b\", New]", block);
        FrontMatter.TrySplit(block, out var reread, out _);
        Assert.Equal(["Rock; live", "a|b", "New"], FrontMatter.Aliases(reread));

        FrontMatter.TrySplit("---\nkanban: Inbox, Doing\n---\n", out var plain, out _);
        Assert.Equal(["Inbox", "Doing"], FrontMatter.List(plain, "kanban"));
    }

    [Fact]
    public void List_Helpers_Write_Back_To_The_Spelling_Already_There()
    {
        Assert.Equal("---\ncssclasses: [wide, dark]\n---\n", FrontMatter.EnsureCssclass("---\ncssclasses: [wide]\n---\n", "dark"));
        Assert.Equal("---\nalias: [Old, New]\n---\n", FrontMatter.EnsureAlias("---\nalias: Old\n---\n", "New"));
        Assert.Equal("---\ntitle: x\naliases: [New]\n---\n", FrontMatter.EnsureAlias("---\ntitle: x\n---\n", "New"));
    }

    [Fact]
    public void Bracketed_Values_Are_Quoted_Unless_They_Are_A_Plain_List()
    {
        var title = FrontMatter.Upsert(string.Empty, "title", "[WIP] Plan [2]");
        Assert.Equal("---\ntitle: \"[WIP] Plan [2]\"\n---\n", title);
        FrontMatter.TrySplit(title, out var fields, out _);
        Assert.Equal("[WIP] Plan [2]", fields["title"]);
        Assert.Equal("---\nrelated: \"[[Other note]]\"\n---\n", FrontMatter.Upsert(string.Empty, "related", "[[Other note]]"));
        Assert.Equal("---\ntags: [a, b]\n---\n", FrontMatter.Upsert(string.Empty, "tags", "[a, b]"));
        Assert.Equal("---\ndraft: true\n---\n", FrontMatter.Upsert(string.Empty, "draft", "true"));
        Assert.Equal("---\naliases: [\"a[1]\"]\n---\n", FrontMatter.EnsureAlias(string.Empty, "a[1]"));
    }

    [Fact]
    public void Apostrophes_And_Escaped_Quotes_In_Items_Keep_A_Flow_List()
    {
        var tags = FrontMatter.Upsert(string.Empty, "tags", "[don't-forget, todo]");
        Assert.Equal("---\ntags: [don't-forget, todo]\n---\n", tags);
        FrontMatter.TrySplit(tags, out var fields, out _);
        Assert.Equal(["don't-forget", "todo"], FrontMatter.List(fields, "tags"));
        Assert.Equal(["don't-forget", "todo"], MarkdownTags.Extract(string.Empty, fields));

        Assert.Equal("---\naliases: [\"5\\\" screen\"]\n---\n", FrontMatter.Upsert(string.Empty, "aliases", "[\"5\\\" screen\"]"));
        FrontMatter.TrySplit("---\naliases: ['It''s', \"5\\\" x\", a'b]\n---\n", out var quoted, out _);
        Assert.Equal(["It's", "5\" x", "a'b"], FrontMatter.Aliases(quoted));
    }

    [Fact]
    public void Ids_That_Look_Like_Numbers_Stay_Strings()
    {
        Assert.Equal("---\nid: \"12345678\"\n---\n", FrontMatter.EnsureId(string.Empty, "12345678"));
        Assert.Equal("---\nid: \"1234e567\"\n---\n", FrontMatter.EnsureId(string.Empty, "1234e567"));
        Assert.Equal("---\nid: a1b2c3d4\n---\n", FrontMatter.EnsureId(string.Empty, "a1b2c3d4"));
        FrontMatter.TrySplit(FrontMatter.EnsureId(string.Empty, "12345678"), out var fields, out _);
        Assert.Equal("12345678", FrontMatter.Id(fields));
    }

    [Fact]
    public void Keys_Yaml_Would_Misread_Are_Quoted_And_Found_Again()
    {
        var once = FrontMatter.Upsert("Body\n", "#status", "x");
        Assert.Equal("---\n\"#status\": x\n---\nBody\n", once);
        var twice = FrontMatter.Upsert(once, "#status", "y");
        Assert.Equal("---\n\"#status\": y\n---\nBody\n", twice);
        FrontMatter.TrySplit(twice, out var fields, out _);
        Assert.Equal("y", fields["#status"]);

        var keys = FrontMatter.Upsert(FrontMatter.Upsert(FrontMatter.Upsert(FrontMatter.Upsert(string.Empty, "- a", "1"), "[x]", "2"), "a: b", "3"), "plain", "4");
        Assert.Equal("---\n\"- a\": 1\n\"[x]\": 2\n\"a: b\": 3\nplain: 4\n---\n", keys);
        FrontMatter.TrySplit(keys, out var parsed, out _);
        Assert.Equal(["- a", "[x]", "a: b", "plain"], parsed.Keys);

        Assert.Equal("---\n\"#new\": x\n---\nBody", FrontMatter.RenameKey("---\nold: x\n---\nBody", "old", "#new"));
        Assert.Equal("---\nb: 2\n---\n", FrontMatter.RemoveKey("---\n\"a: b\": 1\nb: 2\n---\n", "a: b"));
    }

    [Fact]
    public void A_Generated_Description_Never_Ends_Inside_A_Surrogate_Pair()
    {
        var described = FrontMatter.EnsureDescription(new string('a', 159) + "\U0001F600 tail");
        FrontMatter.TrySplit(described, out var fields, out _);
        Assert.Equal(new string('a', 159), fields["description"]);
    }

    [Fact]
    public void Removing_The_Last_Key_Keeps_Comments()
    {
        Assert.Equal("---\n# keep me\n---\nBody", FrontMatter.RemoveKey("---\n# keep me\ntitle: x\n---\nBody", "title"));
        Assert.Equal("---\n# keep me\n---\nBody", FrontMatter.StripEmptyKeys("---\n# keep me\nempty:\n---\nBody"));
        Assert.Equal("Body", FrontMatter.RemoveKey("---\ntitle: x\n\n---\nBody", "title"));
    }

    [Fact]
    public void Rename_Can_Change_Only_The_Case_Of_A_Key()
    {
        Assert.Equal("---\ntitle: x\n---\nBody", FrontMatter.RenameKey("---\nTitle: x\n---\nBody", "Title", "title"));
        Assert.Equal("---\na: 1\nb: 2\n---\n", FrontMatter.RenameKey("---\na: 1\nb: 2\n---\n", "a", "B"));
    }
}
