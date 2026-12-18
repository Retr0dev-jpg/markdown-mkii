namespace MarkdownMkII.Core.Highlight;

public static class CodeTokenizer
{
    private static readonly HashSet<string> CSharpKeywords =
    [
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked",
        "class", "const", "continue", "decimal", "default", "delegate", "do", "double", "else",
        "enum", "event", "explicit", "extern", "false", "finally", "fixed", "float", "for",
        "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock",
        "long", "namespace", "new", "null", "object", "operator", "out", "override", "params",
        "private", "protected", "public", "readonly", "ref", "return", "sbyte", "sealed",
        "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this", "throw",
        "true", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using",
        "virtual", "void", "volatile", "while", "record", "var", "await", "async", "required",
        "init", "file", "scoped", "when", "with", "yield"
    ];

    private static readonly HashSet<string> JsKeywords =
    [
        "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete",
        "do", "else", "export", "extends", "false", "finally", "for", "function", "if", "import",
        "in", "instanceof", "let", "new", "null", "return", "super", "switch", "this", "throw",
        "true", "try", "typeof", "var", "void", "while", "with", "yield", "async", "await",
        "of", "from", "as", "static"
    ];

    private static readonly HashSet<string> PythonKeywords =
    [
        "and", "as", "assert", "async", "await", "break", "class", "continue", "def", "del",
        "elif", "else", "except", "False", "finally", "for", "from", "global", "if", "import",
        "in", "is", "lambda", "None", "nonlocal", "not", "or", "pass", "raise", "return",
        "True", "try", "while", "with", "yield"
    ];

    private static readonly HashSet<string> SqlKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "select", "from", "where", "insert", "update", "delete", "create", "table", "index",
        "join", "left", "right", "inner", "outer", "on", "group", "by", "order", "having",
        "and", "or", "not", "null", "as", "into", "values", "set", "distinct", "limit",
        "offset", "union", "all", "case", "when", "then", "else", "end", "exists", "in"
    };

    private static readonly HashSet<string> BashKeywords =
    [
        "if", "then", "else", "elif", "fi", "for", "while", "until", "do", "done", "case",
        "esac", "function", "return", "in", "select", "time", "coproc", "export", "local",
        "readonly", "declare", "unset", "shift", "break", "continue", "echo", "printf", "test"
    ];

    private static readonly HashSet<string> RustKeywords =
    [
        "as", "async", "await", "break", "const", "continue", "crate", "dyn", "else", "enum",
        "extern", "false", "fn", "for", "if", "impl", "in", "let", "loop", "match", "mod",
        "move", "mut", "pub", "ref", "return", "self", "Self", "static", "struct", "super",
        "trait", "true", "type", "unsafe", "use", "where", "while"
    ];

    private static readonly HashSet<string> GoKeywords =
    [
        "break", "case", "chan", "const", "continue", "default", "defer", "else", "fallthrough",
        "for", "func", "go", "goto", "if", "import", "interface", "map", "package", "range",
        "return", "select", "struct", "switch", "type", "var"
    ];

    private static readonly HashSet<string> JavaKeywords =
    [
        "abstract", "assert", "boolean", "break", "byte", "case", "catch", "char", "class",
        "const", "continue", "default", "do", "double", "else", "enum", "extends", "final",
        "finally", "float", "for", "goto", "if", "implements", "import", "instanceof", "int",
        "interface", "long", "native", "new", "package", "private", "protected", "public",
        "return", "short", "static", "strictfp", "super", "switch", "synchronized", "this",
        "throw", "throws", "transient", "try", "void", "volatile", "while", "var", "record",
        "yield", "sealed", "permits"
    ];

    private static readonly HashSet<string> YamlKeywords =
    [
        "true", "false", "null", "yes", "no", "on", "off"
    ];

    private static readonly HashSet<string> CssKeywords =
    [
        "color", "background", "margin", "padding", "display", "flex", "grid", "position",
        "width", "height", "border", "font", "text", "align", "justify", "content", "important"
    ];

    private static readonly HashSet<string> PowerShellKeywords = new(StringComparer.OrdinalIgnoreCase)
    {
        "begin", "break", "catch", "class", "continue", "data", "define", "do", "dynamicparam",
        "else", "elseif", "end", "exit", "filter", "finally", "for", "foreach", "from",
        "function", "if", "in", "param", "process", "return", "switch", "throw", "trap",
        "try", "until", "using", "var", "while"
    };

    /// <summary>How a language writes strings.</summary>
    /// <param name="Quotes">Characters that open a string.</param>
    /// <param name="MultiLine">Quotes whose strings may span lines; the others stop at the end of the line.</param>
    /// <param name="Raw">Quotes whose strings have no escape character.</param>
    /// <param name="Verbatim">C#: @"..." and $"..." prefixes, with "" for a quote inside a verbatim string.</param>
    /// <param name="TripleQuotes">C# raw strings and Java text blocks: """ up to the same run of quotes, lines included.</param>
    /// <param name="Lifetimes">Rust: 'a is a lifetime or a label unless it closes like a character literal.</param>
    /// <param name="ValueQuotes">YAML and TOML: a quote opens a string only where a value starts, not inside text.</param>
    private sealed record StringRules(
        string Quotes,
        string MultiLine = "",
        string Raw = "",
        char Escape = '\\',
        bool Verbatim = false,
        bool TripleQuotes = false,
        bool Lifetimes = false,
        bool ValueQuotes = false);

    private static readonly StringRules CSharpStrings = new("\"'", Verbatim: true, TripleQuotes: true);
    private static readonly StringRules JsStrings = new("\"'`", MultiLine: "`");
    private static readonly StringRules SqlStrings = new("'\"`", MultiLine: "'\"", Raw: "'\"`");
    private static readonly StringRules PowerShellStrings = new("\"'", MultiLine: "\"'", Raw: "'", Escape: '`');
    private static readonly StringRules BashStrings = new("\"'`", Raw: "'");
    private static readonly StringRules RustStrings = new("\"'", MultiLine: "\"", Lifetimes: true);
    private static readonly StringRules GoStrings = new("\"'`", MultiLine: "`", Raw: "`");
    private static readonly StringRules JavaStrings = new("\"'", TripleQuotes: true);
    private static readonly StringRules YamlStrings = new("\"'", Raw: "'", ValueQuotes: true);
    private static readonly StringRules CssStrings = new("\"'");

    public static IReadOnlyList<Preview.CodeToken> Tokenize(string code, string? languageInfo)
        => Tokenize(code, LanguageCatalog.FromInfo(languageInfo));

    public static IReadOnlyList<Preview.CodeToken> Tokenize(string code, LanguageId language)
    {
        code ??= string.Empty;
        if (code.Length == 0 || language == LanguageId.Plain)
        {
            return code.Length == 0
                ? []
                : [new Preview.CodeToken(0, code.Length, Preview.CodeTokenKind.Plain)];
        }

        return language switch
        {
            LanguageId.Xml => TokenizeXml(code),
            LanguageId.Json => TokenizeJson(code),
            LanguageId.CSharp => TokenizeCLike(code, CSharpKeywords, "//", "/*", "*/", CSharpStrings),
            LanguageId.JavaScript or LanguageId.TypeScript => TokenizeCLike(code, JsKeywords, "//", "/*", "*/", JsStrings),
            LanguageId.Python => TokenizePython(code),
            LanguageId.Sql => TokenizeCLike(code, SqlKeywords, "--", "/*", "*/", SqlStrings),
            LanguageId.PowerShell => TokenizeCLike(code, PowerShellKeywords, "#", "<#", "#>", PowerShellStrings),
            LanguageId.Bash => TokenizeCLike(code, BashKeywords, "#", null, null, BashStrings),
            LanguageId.Rust => TokenizeCLike(code, RustKeywords, "//", "/*", "*/", RustStrings),
            LanguageId.Go => TokenizeCLike(code, GoKeywords, "//", "/*", "*/", GoStrings),
            LanguageId.Java => TokenizeCLike(code, JavaKeywords, "//", "/*", "*/", JavaStrings),
            LanguageId.Yaml => TokenizeCLike(code, YamlKeywords, "#", null, null, YamlStrings),
            LanguageId.Css => TokenizeCLike(code, CssKeywords, null, "/*", "*/", CssStrings),
            LanguageId.Markdown => TokenizeMarkdownLite(code),
            LanguageId.Diff => TokenizeDiff(code),
            _ => [new Preview.CodeToken(0, code.Length, Preview.CodeTokenKind.Plain)]
        };
    }

    private static List<Preview.CodeToken> TokenizeCLike(
        string code,
        HashSet<string> keywords,
        string? lineComment,
        string? blockOpen,
        string? blockClose,
        StringRules strings)
    {
        // Keywords are looked up by span: no string per identifier. SQL and PowerShell sets ignore case.
        var keywordLookup = keywords.GetAlternateLookup<ReadOnlySpan<char>>();
        var tokens = new List<Preview.CodeToken>();
        var i = 0;
        while (i < code.Length)
        {
            if (!string.IsNullOrEmpty(lineComment) && StartsWith(code, i, lineComment))
            {
                var lineBreak = code.AsSpan(i).IndexOfAny('\r', '\n');
                var end = lineBreak < 0 ? code.Length : i + lineBreak;

                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Comment));
                i = end;
                continue;
            }

            if (blockOpen is not null && blockClose is not null && StartsWith(code, i, blockOpen))
            {
                var end = code.IndexOf(blockClose, i + blockOpen.Length, StringComparison.Ordinal);
                end = end < 0 ? code.Length : end + blockClose.Length;
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Comment));
                i = end;
                continue;
            }

            var ch = code[i];
            if (strings.Verbatim && ch is '@' or '$' && ScanPrefixedString(code, i) is var prefixed and > 0)
            {
                tokens.Add(new Preview.CodeToken(i, prefixed - i, Preview.CodeTokenKind.String));
                i = prefixed;
                continue;
            }

            if (strings.Quotes.Contains(ch) &&
                !(strings.Lifetimes && ch == '\'' && !IsRustCharacter(code, i)) &&
                !(strings.ValueQuotes && !StartsValue(code, i)))
            {
                var end = strings.TripleQuotes && ch == '"' && CountQuotes(code, i) >= 3
                    ? ScanTripleQuoted(code, i)
                    : ScanString(code, i, ch, strings.Raw.Contains(ch) ? null : strings.Escape, strings.MultiLine.Contains(ch));
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.String));
                i = end;
                continue;
            }

            if (char.IsAsciiDigit(ch))
            {
                var end = ScanNumber(code, i);
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Number));
                i = end;
                continue;
            }

            if (IsIdentStart(ch))
            {
                var end = i + 1;
                while (end < code.Length && IsIdentPart(code[end]))
                {
                    end++;
                }

                var kind = keywordLookup.Contains(code.AsSpan(i, end - i))
                    ? Preview.CodeTokenKind.Keyword
                    : char.IsUpper(ch)
                        ? Preview.CodeTokenKind.TypeName
                        : Preview.CodeTokenKind.Plain;
                tokens.Add(new Preview.CodeToken(i, end - i, kind));
                i = end;
                continue;
            }

            if ("(){}[];,.:?=<>!&|+-*/%".Contains(ch))
            {
                tokens.Add(new Preview.CodeToken(i, 1, Preview.CodeTokenKind.Punctuation));
                i++;
                continue;
            }

            tokens.Add(new Preview.CodeToken(i, 1, Preview.CodeTokenKind.Plain));
            i++;
        }

        return MergePlain(tokens);
    }

    private static List<Preview.CodeToken> TokenizePython(string code)
    {
        var keywordLookup = PythonKeywords.GetAlternateLookup<ReadOnlySpan<char>>();
        var tokens = new List<Preview.CodeToken>();
        var i = 0;
        while (i < code.Length)
        {
            if (code[i] == '#')
            {
                var lineBreak = code.AsSpan(i).IndexOfAny('\r', '\n');
                var end = lineBreak < 0 ? code.Length : i + lineBreak;

                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Comment));
                i = end;
                continue;
            }

            if (StartsWith(code, i, "\"\"\"") || StartsWith(code, i, "'''"))
            {
                var quote = code[i..(i + 3)];
                var end = code.IndexOf(quote, i + 3, StringComparison.Ordinal);
                end = end < 0 ? code.Length : end + 3;
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.String));
                i = end;
                continue;
            }

            if (code[i] is '"' or '\'')
            {
                var end = ScanString(code, i, code[i], '\\', multiLine: false);
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.String));
                i = end;
                continue;
            }

            if (char.IsAsciiDigit(code[i]))
            {
                var end = ScanNumber(code, i);
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Number));
                i = end;
                continue;
            }

            if (IsIdentStart(code[i]))
            {
                var end = i + 1;
                while (end < code.Length && IsIdentPart(code[end]))
                {
                    end++;
                }

                var kind = keywordLookup.Contains(code.AsSpan(i, end - i))
                    ? Preview.CodeTokenKind.Keyword
                    : Preview.CodeTokenKind.Plain;
                tokens.Add(new Preview.CodeToken(i, end - i, kind));
                i = end;
                continue;
            }

            tokens.Add(new Preview.CodeToken(i, 1, Preview.CodeTokenKind.Plain));
            i++;
        }

        return MergePlain(tokens);
    }

    private static List<Preview.CodeToken> TokenizeJson(string code)
    {
        var tokens = new List<Preview.CodeToken>();
        var i = 0;
        while (i < code.Length)
        {
            if (code[i] == '"')
            {
                var end = ScanString(code, i, '"', '\\', multiLine: false);
                var kind = Preview.CodeTokenKind.String;
                var look = end;
                while (look < code.Length && char.IsWhiteSpace(code[look]))
                {
                    look++;
                }

                if (look < code.Length && code[look] == ':')
                {
                    kind = Preview.CodeTokenKind.TypeName;
                }

                tokens.Add(new Preview.CodeToken(i, end - i, kind));
                i = end;
                continue;
            }

            if (char.IsDigit(code[i]) || (code[i] == '-' && i + 1 < code.Length && char.IsDigit(code[i + 1])))
            {
                var end = i + 1;
                while (end < code.Length && (char.IsDigit(code[end]) || code[end] is '.' or 'e' or 'E' or '+' or '-'))
                {
                    end++;
                }

                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Number));
                i = end;
                continue;
            }

            if (StartsWith(code, i, "true") || StartsWith(code, i, "false") || StartsWith(code, i, "null"))
            {
                var word = StartsWith(code, i, "true") ? 4 : StartsWith(code, i, "false") ? 5 : 4;
                tokens.Add(new Preview.CodeToken(i, word, Preview.CodeTokenKind.Keyword));
                i += word;
                continue;
            }

            tokens.Add(new Preview.CodeToken(i, 1, "{}[],:".Contains(code[i]) ? Preview.CodeTokenKind.Punctuation : Preview.CodeTokenKind.Plain));
            i++;
        }

        return MergePlain(tokens);
    }

    private static List<Preview.CodeToken> TokenizeXml(string code)
    {
        var tokens = new List<Preview.CodeToken>();
        var i = 0;
        while (i < code.Length)
        {
            if (StartsWith(code, i, "<!--"))
            {
                var end = code.IndexOf("-->", i + 4, StringComparison.Ordinal);
                end = end < 0 ? code.Length : end + 3;
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Comment));
                i = end;
                continue;
            }

            if (code[i] == '<')
            {
                var end = code.IndexOf('>', i);
                end = end < 0 ? code.Length : end + 1;
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.Keyword));
                i = end;
                continue;
            }

            if (code[i] == '"')
            {
                var end = ScanString(code, i, '"', '\\', multiLine: true);
                tokens.Add(new Preview.CodeToken(i, end - i, Preview.CodeTokenKind.String));
                i = end;
                continue;
            }

            tokens.Add(new Preview.CodeToken(i, 1, Preview.CodeTokenKind.Plain));
            i++;
        }

        return MergePlain(tokens);
    }

    private static List<Preview.CodeToken> TokenizeMarkdownLite(string code)
        => [new Preview.CodeToken(0, code.Length, Preview.CodeTokenKind.Plain)];

    private static List<Preview.CodeToken> TokenizeDiff(string code)
    {
        var tokens = new List<Preview.CodeToken>();
        var i = 0;
        while (i < code.Length)
        {
            var lineStart = i;
            var newline = code.IndexOf('\n', i);
            var lineEnd = newline < 0 ? code.Length : newline;
            var line = code.AsSpan(lineStart, lineEnd - lineStart);
            var kind = Preview.CodeTokenKind.Plain;
            if (line.StartsWith("diff ", StringComparison.Ordinal) ||
                line.StartsWith("index ", StringComparison.Ordinal) ||
                line.StartsWith("+++", StringComparison.Ordinal) ||
                line.StartsWith("---", StringComparison.Ordinal) ||
                line.StartsWith("@@", StringComparison.Ordinal))
            {
                kind = Preview.CodeTokenKind.Keyword;
            }
            else if (line.Length > 0 && line[0] == '+')
            {
                kind = Preview.CodeTokenKind.TypeName;
            }
            else if (line.Length > 0 && line[0] == '-')
            {
                kind = Preview.CodeTokenKind.Comment;
            }

            if (line.Length > 0 && kind != Preview.CodeTokenKind.Plain)
            {
                tokens.Add(new Preview.CodeToken(lineStart, line.Length, kind));
            }

            i = newline < 0 ? code.Length : newline + 1;
        }

        return MergePlain(tokens);
    }

    // Digits with separators, a 0x, 0b or 0o prefix, a fraction, an exponent and a suffix: 1_000, 0xFF, 1.5e-3f, 42UL, 10px.
    private static int ScanNumber(string code, int start)
    {
        var i = start + 1;
        if (code[start] == '0' && i < code.Length && code[i] is 'x' or 'X' or 'b' or 'B' or 'o' or 'O')
        {
            i++;
            while (i < code.Length && (char.IsAsciiHexDigit(code[i]) || code[i] == '_'))
            {
                i++;
            }
        }
        else
        {
            i = SkipDigits(code, i);
            if (i + 1 < code.Length && code[i] == '.' && char.IsAsciiDigit(code[i + 1]))
            {
                i = SkipDigits(code, i + 1);
            }

            if (i < code.Length && code[i] is 'e' or 'E')
            {
                var exponent = i + 1 < code.Length && code[i + 1] is '+' or '-' ? i + 2 : i + 1;
                if (exponent < code.Length && char.IsAsciiDigit(code[exponent]))
                {
                    i = SkipDigits(code, exponent);
                }
            }
        }

        while (i < code.Length && (char.IsAsciiLetterOrDigit(code[i]) || code[i] == '_'))
        {
            i++;
        }

        return i;
    }

    private static int SkipDigits(string code, int i)
    {
        while (i < code.Length && (char.IsAsciiDigit(code[i]) || code[i] == '_'))
        {
            i++;
        }

        return i;
    }

    private static int ScanString(string code, int start, char quote, char? escape, bool multiLine)
    {
        var i = start + 1;
        while (i < code.Length)
        {
            var ch = code[i];
            if (ch == escape && i + 1 < code.Length)
            {
                i += 2;
                continue;
            }

            if (ch == quote)
            {
                return i + 1;
            }

            if (!multiLine && ch is '\r' or '\n')
            {
                return i;
            }

            i++;
        }

        return code.Length;
    }

    // C#: @"verbatim" (spanning lines, "" for a quote), $"interpolated", $@"both" and $"""raw"""; -1 when no string starts here.
    private static int ScanPrefixedString(string code, int start)
    {
        var quote = start;
        var verbatim = false;
        while (quote < code.Length && quote - start < 3 && code[quote] is '@' or '$')
        {
            verbatim |= code[quote] == '@';
            quote++;
        }

        if (quote >= code.Length || code[quote] != '"')
        {
            return -1;
        }

        if (CountQuotes(code, quote) >= 3)
        {
            return ScanTripleQuoted(code, quote);
        }

        if (!verbatim)
        {
            return ScanString(code, quote, '"', '\\', multiLine: false);
        }

        for (var i = quote + 1; i < code.Length; i++)
        {
            if (code[i] != '"')
            {
                continue;
            }

            if (i + 1 < code.Length && code[i + 1] == '"')
            {
                i++;
                continue;
            }

            return i + 1;
        }

        return code.Length;
    }

    // """raw""" or a text block: it ends at the next run of as many quotes as opened it.
    private static int ScanTripleQuoted(string code, int start)
    {
        var count = CountQuotes(code, start);
        var close = code.IndexOf(new string('"', count), start + count, StringComparison.Ordinal);
        return close < 0 ? code.Length : close + count;
    }

    private static int CountQuotes(string code, int start)
    {
        var end = start;
        while (end < code.Length && code[end] == '"')
        {
            end++;
        }

        return end - start;
    }

    // 'x', '\n' and '\u{1F600}' are characters; 'a alone is a lifetime or a loop label.
    private static bool IsRustCharacter(string code, int start)
    {
        var i = start + 1;
        if (i >= code.Length)
        {
            return false;
        }

        if (code[i] == '\\')
        {
            var close = i + 2 < code.Length ? code.IndexOf('\'', i + 2) : -1;
            return close > 0 && close - i <= 10 && code.AsSpan(i, close - i).IndexOfAny('\r', '\n') < 0;
        }

        var length = char.IsHighSurrogate(code[i]) ? 2 : 1;
        return code[i] is not ('\'' or '\r' or '\n') && i + length < code.Length && code[i + length] == '\'';
    }

    // A value starts at the beginning of a line or after ':', '-', '[', '{', ',', '=' or '?' (YAML and TOML).
    private static bool StartsValue(string code, int quote)
    {
        var i = quote - 1;
        while (i >= 0 && code[i] is ' ' or '\t')
        {
            i--;
        }

        return i < 0 || code[i] is '\r' or '\n' or ':' or '-' or '[' or '{' or ',' or '=' or '?';
    }

    private static bool StartsWith(string code, int index, string value)
        => index + value.Length <= code.Length && code.AsSpan(index, value.Length).SequenceEqual(value);

    private static bool IsIdentStart(char ch) => char.IsLetter(ch) || ch == '_';

    private static bool IsIdentPart(char ch) => char.IsLetterOrDigit(ch) || ch == '_';

    private static List<Preview.CodeToken> MergePlain(List<Preview.CodeToken> tokens)
    {
        if (tokens.Count < 2)
        {
            return tokens;
        }

        var merged = new List<Preview.CodeToken>(tokens.Count);
        var current = tokens[0];
        for (var i = 1; i < tokens.Count; i++)
        {
            var next = tokens[i];
            if (current.Kind == next.Kind && current.Start + current.Length == next.Start)
            {
                current = new Preview.CodeToken(current.Start, current.Length + next.Length, current.Kind);
            }
            else
            {
                merged.Add(current);
                current = next;
            }
        }

        merged.Add(current);
        return merged;
    }
}
