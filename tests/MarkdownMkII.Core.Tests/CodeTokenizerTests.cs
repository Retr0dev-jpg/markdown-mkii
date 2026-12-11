using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

public class CodeTokenizerTests
{
    private static List<string> Texts(string code, string language, CodeTokenKind kind)
        => CodeTokenizer.Tokenize(code, language).Where(token => token.Kind == kind).Select(token => code.Substring(token.Start, token.Length)).ToList();

    private static CodeTokenKind KindAt(string code, string language, int index)
        => CodeTokenizer.Tokenize(code, language).Single(token => index >= token.Start && index < token.Start + token.Length).Kind;

    [Fact]
    public void Rust_Lifetimes_Are_Not_Strings_But_Characters_Are()
    {
        const string code = "fn longest<'a>(x: &'a str, y: &'a str) -> &'a str { let c = 'x'; let n = '\\n'; x }";
        Assert.Equal(["'x'", "'\\n'"], Texts(code, "rust", CodeTokenKind.String));
        Assert.Equal(CodeTokenKind.Keyword, KindAt(code, "rust", code.IndexOf("let", StringComparison.Ordinal)));
    }

    [Fact]
    public void PowerShell_Uses_The_Backtick_As_Escape_And_Not_As_A_Quote()
    {
        const string code = "Get-Item `\n  -Path $p\n$s = \"a`\"b\"\n$t = 'C:\\temp\\'\nreturn $s";
        Assert.Equal(["\"a`\"b\"", "'C:\\temp\\'"], Texts(code, "powershell", CodeTokenKind.String));
        Assert.Equal(CodeTokenKind.Keyword, KindAt(code, "powershell", code.IndexOf("return", StringComparison.Ordinal)));
    }

    [Fact]
    public void CSharp_Verbatim_Interpolated_And_Raw_Strings_End_Where_They_Should()
    {
        const string code = "var p = @\"C:\\temp\\\"; var q = @\"say \"\"hi\"\"\"; var r = $@\"{p}\\\"; var s = \"\"\"\nHe said \"hi\"\n\"\"\"; var t = 1;";
        Assert.Equal(["@\"C:\\temp\\\"", "@\"say \"\"hi\"\"\"", "$@\"{p}\\\"", "\"\"\"\nHe said \"hi\"\n\"\"\""], Texts(code, "csharp", CodeTokenKind.String));
        Assert.Equal(CodeTokenKind.Keyword, KindAt(code, "csharp", code.LastIndexOf("var", StringComparison.Ordinal)));
    }

    [Fact]
    public void Yaml_Apostrophes_Inside_Text_Do_Not_Open_Strings()
    {
        const string code = "title: Don't panic\nnext: 'quoted'\nlist:\n  - 'item'\nflag: true\n";
        Assert.Equal(["'quoted'", "'item'"], Texts(code, "yaml", CodeTokenKind.String));
        Assert.Equal(CodeTokenKind.Keyword, KindAt(code, "yaml", code.IndexOf("true", StringComparison.Ordinal)));
    }

    [Theory]
    [InlineData("csharp", "var s = \"abc\nvar t = 1;")]
    [InlineData("bash", "echo it's\necho done")]
    [InlineData("python", "x = 'abc\nif y: pass")]
    [InlineData("json", "{\"a\": \"b\n, \"c\": true}")]
    public void Unterminated_Strings_Stop_At_The_End_Of_The_Line(string language, string code)
    {
        var secondLine = code.IndexOf('\n') + 1;
        Assert.All(CodeTokenizer.Tokenize(code, language).Where(token => token.Kind == CodeTokenKind.String),
            token => Assert.True(token.Start + token.Length <= secondLine, code.Substring(token.Start, token.Length)));
    }

    [Theory]
    [InlineData("javascript", "const s = `a\nb`;", "`a\nb`")]
    [InlineData("go", "s := `a\\\nb`", "`a\\\nb`")]
    [InlineData("python", "s = '''a\nb'''", "'''a\nb'''")]
    [InlineData("java", "String s = \"\"\"\n  a\n  \"\"\";", "\"\"\"\n  a\n  \"\"\"")]
    [InlineData("sql", "SELECT 'a\nb' FROM t", "'a\nb'")]
    public void Multi_Line_Strings_Span_Their_Lines(string language, string code, string expected)
        => Assert.Contains(expected, Texts(code, language, CodeTokenKind.String));

    [Theory]
    [InlineData("csharp", "x = 0xFF + 1e-5 + 1.5f + 10_000 + 0b1010 + 1.0e10 + 42UL;", new[] { "0xFF", "1e-5", "1.5f", "10_000", "0b1010", "1.0e10", "42UL" })]
    [InlineData("rust", "for i in 1..10 { let x = 2u8; }", new[] { "1", "10", "2u8" })]
    [InlineData("python", "a = 0xff + 1e3 + 3.14j", new[] { "0xff", "1e3", "3.14j" })]
    [InlineData("css", "a { margin: 10px 1.5em; }", new[] { "10px", "1.5em" })]
    public void Numbers_Include_Prefixes_Exponents_And_Suffixes(string language, string code, string[] expected)
        => Assert.Equal(expected, Texts(code, language, CodeTokenKind.Number));

    [Fact]
    public void Sql_And_PowerShell_Keywords_Ignore_Case()
    {
        Assert.Equal(["SELECT", "from", "Where"], Texts("SELECT x from t Where y = 1", "sql", CodeTokenKind.Keyword));
        Assert.Equal(["Function", "RETURN"], Texts("Function f { RETURN 1 }", "powershell", CodeTokenKind.Keyword));
    }

    [Fact]
    public void Json_Keys_Xml_Tags_And_Diff_Lines_Are_Classified()
    {
        Assert.Equal(["\"key\""], Texts("{\"key\": \"value\", \"n\" : 1}", "json", CodeTokenKind.TypeName).Take(1));
        Assert.Equal(["<a href=\"x\">", "</a>"], Texts("<a href=\"x\">t</a><!-- c -->", "xml", CodeTokenKind.Keyword));
        Assert.Equal(["<!-- c -->"], Texts("<a href=\"x\">t</a><!-- c -->", "xml", CodeTokenKind.Comment));
        Assert.Equal(["+added"], Texts("@@ -1 +1 @@\n+added\n-removed\n context", "diff", CodeTokenKind.TypeName));
        Assert.Equal(["-removed"], Texts("@@ -1 +1 @@\n+added\n-removed\n context", "diff", CodeTokenKind.Comment));
    }

    [Fact]
    public void Tokens_Are_Ordered_Non_Overlapping_And_Inside_The_Code_For_Any_Input()
    {
        const string alphabet = "abcXYZ_09 \t\n\r'\"`\\@$#/*-+.:;,{}[]()<>|=!?%&^~";
        string[] edges = ["'", "'\\", "x = '\\", "\"", "\"\\", "@", "@\"", "$@", "@$\"", "\"\"\"", "\"\"\"\"", "0x", "1e", "1e-", "1.", "`", "'a", "- '"];
        var random = new Random(20261211);
        foreach (var language in Enum.GetValues<LanguageId>())
        {
            foreach (var edge in edges)
            {
                Assert.All(CodeTokenizer.Tokenize(edge, language), token => Assert.True(token.Start + token.Length <= edge.Length));
            }

            for (var sample = 0; sample < 200; sample++)
            {
                var code = new string(Enumerable.Range(0, random.Next(1, 120)).Select(_ => alphabet[random.Next(alphabet.Length)]).ToArray());
                var end = 0;
                foreach (var token in CodeTokenizer.Tokenize(code, language))
                {
                    Assert.True(token.Length > 0 && token.Start >= end && token.Start + token.Length <= code.Length, $"{language}: {token} in {code}");
                    end = token.Start + token.Length;
                }
            }
        }
    }
}

[Collection(RenderCacheCollection.Name)]
public class CodeTokenCacheTests
{
    private static IReadOnlyList<CodeToken> Tokens(string markdown)
        => Assert.IsType<CodeBlockIr>(Assert.Single(PreviewBuilder.Build(markdown).Blocks)).Tokens;

    [Fact]
    public void Code_Blocks_Reuse_Their_Tokens_Until_The_Cache_Is_Cleared()
    {
        const string markdown = "```csharp\nvar cached = 20261211;\n```\n";
        var first = Tokens(markdown);

        Assert.Same(first, Tokens(markdown));
        RenderCache.Clear();
        Assert.NotSame(first, Tokens(markdown));
    }

    [Fact]
    public void Huge_Code_Blocks_Are_Not_Kept()
    {
        var markdown = "```csharp\n" + string.Concat(Enumerable.Repeat("var x = 1;\n", 5_000)) + "```\n";
        Assert.NotSame(Tokens(markdown), Tokens(markdown));
    }
}
