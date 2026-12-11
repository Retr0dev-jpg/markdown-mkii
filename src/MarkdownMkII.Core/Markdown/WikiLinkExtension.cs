using Markdig;
using Markdig.Helpers;
using Markdig.Parsers;
using Markdig.Renderers;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownMkII.Core.Markdown;

/// <summary>
/// Reads <c>[[target]]</c> and <c>[[target|label]]</c> before Markdig's link parser,
/// so the brackets are not split into empty references.
/// </summary>
public sealed class WikiLinkExtension : IMarkdownExtension
{
    public void Setup(MarkdownPipelineBuilder pipeline)
    {
        if (!pipeline.InlineParsers.Contains<WikiLinkInlineParser>())
        {
            pipeline.InlineParsers.Insert(0, new WikiLinkInlineParser());
        }
    }

    public void Setup(MarkdownPipeline pipeline, IMarkdownRenderer renderer)
    {
    }
}

/// <summary>A <c>[[wikilink]]</c> or <c>![[embed]]</c>; <see cref="LinkInline.Url"/> is the relative URL it points to.</summary>
public sealed class WikiLinkInline(string url, string target, string? heading, string? alias, bool isEmbed)
    : LinkInline(url, string.Empty)
{
    /// <summary>The note or file name as written; empty for a link to a heading of the same note.</summary>
    public string Target { get; } = target;

    public string? Heading { get; } = heading;

    public string? Alias { get; } = alias;

    public bool IsEmbed { get; } = isEmbed;

    /// <summary>What the link shows: the alias, or the target and heading.</summary>
    public string Text => Alias ?? (Heading is null ? Target : Target.Length == 0 ? Heading : Target + "#" + Heading);
}

public sealed class WikiLinkInlineParser : InlineParser
{
    public WikiLinkInlineParser()
    {
        OpeningCharacters = ['[', '!'];
    }

    public override bool Match(InlineProcessor processor, ref StringSlice slice)
    {
        var isEmbed = false;
        if (slice.CurrentChar == '!')
        {
            if (slice.PeekChar() != '[')
            {
                return false;
            }

            isEmbed = true;
        }
        else if (slice.CurrentChar != '[' || slice.PeekChar() != '[')
        {
            return false;
        }

        var saved = slice;
        var start = slice.Start;
        if (isEmbed)
        {
            slice.NextChar();
        }

        if (slice.CurrentChar != '[' || slice.PeekChar() != '[')
        {
            slice = saved;
            return false;
        }

        slice.NextChar();
        slice.NextChar();

        var contentStart = slice.Start;
        var pipe = -1;
        while (!slice.IsEmpty)
        {
            var current = slice.CurrentChar;
            if (current is '\n' or '\r' or '\0')
            {
                slice = saved;
                return false;
            }

            if (current == '|' && pipe < 0)
            {
                pipe = slice.Start;
            }

            if (current == ']')
            {
                // A single ']' ends the candidate: "[[1, 2], [3, 4]]" is not a link.
                var contentEnd = slice.Start;
                var link = slice.PeekChar() == ']' ? Create(slice.Text, contentStart, contentEnd, pipe, isEmbed) : null;
                if (link is null)
                {
                    slice = saved;
                    return false;
                }

                slice.NextChar();
                slice.NextChar();
                link.Span = new SourceSpan(
                    processor.GetSourcePosition(start, out var line, out var column),
                    processor.GetSourcePosition(slice.Start - 1));
                link.Line = line;
                link.Column = column;
                processor.Inline = link;
                return true;
            }

            slice.NextChar();
        }

        slice = saved;
        return false;
    }

    private static WikiLinkInline? Create(string text, int contentStart, int contentEnd, int pipe, bool isEmbed)
    {
        // Inside tables Obsidian writes the alias separator as "\|".
        var targetEnd = pipe < 0 ? contentEnd : pipe > contentStart && text[pipe - 1] == '\\' ? pipe - 1 : pipe;
        var raw = text[contentStart..targetEnd].Trim();
        var alias = pipe < 0 ? null : text[(pipe + 1)..contentEnd].Trim();
        var hash = raw.IndexOf('#');
        var target = hash >= 0 ? raw[..hash].Trim() : raw;
        var heading = hash >= 0 ? raw[(hash + 1)..].Trim() : null;
        heading = string.IsNullOrEmpty(heading) ? null : heading;
        if (target.Length == 0 && heading is null)
        {
            return null;
        }

        string relative;
        var media = target.Length > 0 && WikiIndex.IsMediaTarget(target);
        if (target.Length == 0)
        {
            relative = "#" + WikiLinks.HeadingFragment(heading!);
        }
        else
        {
            relative = media
                ? target
                : target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? target : target + ".md";
            if (!media && heading is not null)
            {
                relative += "#" + WikiLinks.HeadingFragment(heading);
            }
        }

        var link = new WikiLinkInline(relative, target, heading, string.IsNullOrEmpty(alias) ? null : alias, isEmbed)
        {
            IsImage = isEmbed && media,
            IsClosed = true
        };
        link.AppendChild(new LiteralInline(link.Text));
        return link;
    }
}
