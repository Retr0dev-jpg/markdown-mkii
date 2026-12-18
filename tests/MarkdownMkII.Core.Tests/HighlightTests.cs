using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Core.Preview;

namespace MarkdownMkII.Core.Tests;

public class HighlightTests
{
    [Fact]
    public void Classifies_Heading_Code_And_Link()
    {
        var spans = MarkdownSpanClassifier.Classify("# Title\n\n`code` and [a](https://x.test)\n");
        Assert.Contains(spans, s => s.Kind == MarkdownSpanKind.Heading);
        Assert.Contains(spans, s => s.Kind == MarkdownSpanKind.Code);
        Assert.Contains(spans, s => s.Kind == MarkdownSpanKind.Link);
    }

    [Fact]
    public void Classifies_Wikilinks()
    {
        var spans = MarkdownSpanClassifier.Classify("See [[notes]] here");
        Assert.Contains(spans, s => s.Kind == MarkdownSpanKind.WikiLink);
    }

    [Fact]
    public void Tokenizer_Highlights_CSharp_Keywords()
    {
        var tokens = CodeTokenizer.Tokenize("var x = 1; // hi", "csharp");
        Assert.Contains(tokens, t => t.Kind == CodeTokenKind.Keyword);
        Assert.Contains(tokens, t => t.Kind == CodeTokenKind.Comment);
        Assert.Contains(tokens, t => t.Kind == CodeTokenKind.Number);
    }

    [Fact]
    public void Tokenizer_Highlights_Rust_And_Bash()
    {
        var rust = CodeTokenizer.Tokenize("fn main() { let x = 1; }", "rust");
        Assert.Contains(rust, t => t.Kind == CodeTokenKind.Keyword);
        var bash = CodeTokenizer.Tokenize("if true; then echo hi; fi", "bash");
        Assert.Contains(bash, t => t.Kind == CodeTokenKind.Keyword);
    }

    [Fact]
    public void Git_Output_Fences_Highlight_As_Diff()
    {
        string[] aliases =
        [
            "authordate", "logparents", "logskip", "noabbrev", "logsource", "mailmap", "logpretty", "nowalk",
            "logabbrev", "nocolor", "dateshort", "logencoding", "logfollow", "logboundary", "leftright",
            "cherrymark", "simpdec", "simpmerges", "fullhist", "ancestry", "remempty", "showpulls", "leftonly",
            "rightonly", "maxparents", "minparents", "invgrep", "fixedstr", "igncase", "allmatch", "extre", "perlre",
            "basicre", "grepreflog", "walkreflog", "logsize", "fulldiff", "fuller", "prettyfull", "prettyraw",
            "prettyemail", "prettyref", "dateiso", "daterel", "prettymedium", "prettymbox", "dateisostrict",
            "daterfc", "dateunix", "datelocal", "dateraw", "datehuman", "prettyshort", "prettyoneline",
            "dateisolocal", "datedefault", "dateiso8601", "dateisostrictlocal", "daterfc3339", "dateformat",
            "dateformatlocal", "prettyformat", "daterfclocal", "dateshortlocal", "datedefaultlocal", "prettytformat",
            "daterelativelocal", "prettyae", "dateiso8601local", "prettycn", "prettyce", "dateformatym", "prettyan",
            "dateformaty", "prettycname", "dateformatmd", "prettyaemail", "dateformathm", "prettycemail",
            "dateformathms", "prettyaname", "dateformata", "prettybody", "dateformatwd", "prettyf", "dateformatmon",
            "prettyd", "dateformatm", "prettyt", "dateformatd", "prettyp", "dateformath", "prettygd", "dateformati",
            "prettygn", "dateformatmin", "prettygs", "dateformats", "prettyge", "dateformatt", "prettyci",
            "dateformatr", "prettycd", "dateformatf", "prettycr", "dateformatz", "prettyct", "dateformatx",
            "prettyad", "dateformatp", "prettyat", "dateformatj", "prettyai", "dateformatu", "prettyas",
            "dateformatw", "prettycs", "dateformatv", "prettyn", "dateformatg", "prettye", "dateformatc",
            "prettytree", "dateformatwn", "prettygk", "dateformatb", "prettygg", "dateformatk", "prettygf",
            "dateformate", "prettygt", "dateformatns", "prettygp", "dateformatlc", "prettycl", "dateformattz",
            "prettyah", "dateformatlx", "prettych", "dateformatepoch", "prettyal", "dateformatampm", "prettyalm",
            "dateformatmdy", "prettyclm", "dateformatap", "prettygsigner", "dateformatweekday", "prettygstatus",
            "dateformatyy", "prettyghash", "dateformatusweek", "prettyglocal", "dateformattwelve", "prettygnm",
            "dateformatplus", "prettym", "dateformatn", "notes", "bisect", "describe", "showref", "sparse",
            "lsfiles", "lsremote", "revlist", "countobjects", "namerev", "foreachref", "lstree", "revparse",
            "symbolicref", "version", "mergebase", "checkignore", "diffname", "untracked", "cached", "diffcached",
            "diffstat", "stashshow", "clean", "showname", "modified", "diffcheck", "deleted", "cachedstat",
            "unmerged", "cachedns", "killed", "diffraw", "skipped", "assumed", "showstat", "oneline", "cachednum",
            "graphlog", "decorate", "cachedcheck", "firstparent", "ignorespace", "merges", "nomerge", "logrev",
            "logall", "logtopo", "logdate", "fmtpatch", "whatchanged", "logchildren", "nodecorate"
        ];
        Assert.All(aliases, alias => Assert.Equal(LanguageId.Diff, LanguageCatalog.FromInfo(alias)));
    }

    [Fact]
    public void Css_Url_Is_Not_A_Line_Comment()
    {
        var code = "/* c */ a { b: url(http://x); }";
        var tokens = CodeTokenizer.Tokenize(code, "css");
        Assert.Contains(tokens, t => t.Kind == CodeTokenKind.Comment && code.Substring(t.Start, t.Length).Contains('c'));
        Assert.DoesNotContain(tokens, t => t.Kind == CodeTokenKind.Comment && code.Substring(t.Start, t.Length).Contains("http", StringComparison.Ordinal));
    }
}
