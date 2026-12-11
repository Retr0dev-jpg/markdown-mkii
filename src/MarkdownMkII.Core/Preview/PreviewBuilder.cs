using Markdig.Extensions.CustomContainers;
using Markdig.Extensions.DefinitionLists;
using Markdig.Extensions.Figures;
using Markdig.Extensions.Footnotes;
using Markdig.Extensions.Mathematics;
using Markdig.Extensions.Tables;
using Markdig.Extensions.TaskLists;
using Markdig.Extensions.Yaml;
using Markdig.Renderers.Html;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;
using MarkdownMkII.Core.Highlight;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;
using MdEmphasis = Markdig.Syntax.Inlines.EmphasisInline;
using MdLink = Markdig.Syntax.Inlines.LinkInline;
using MdCode = Markdig.Syntax.Inlines.CodeInline;
using MdLineBreak = Markdig.Syntax.Inlines.LineBreakInline;
using MdMathInline = Markdig.Extensions.Mathematics.MathInline;

namespace MarkdownMkII.Core.Preview;

public static class PreviewBuilder
{
    /// <summary>Relative media in an archive note: <c>attachment-name://{noteId}/{fileName}</c>, resolved by attachment name.</summary>
    public const string AttachmentNameScheme = "attachment-name://";
    public const int MaxTableRows = 50;
    public const int MaxTableColumns = 20;

    // Typing rebuilds the preview several times a second and each local link probes the disk, a network round trip for a
    // document on a share. Results are reused for a few seconds, which is also how long a new or deleted file can go
    // unnoticed. Archive notes never use it: their targets come from possibly protected text.
    private static readonly ExpiringCache<(string Kind, string? Document, string Folders, string Target), string?> LocalLinks =
        new(TimeSpan.FromSeconds(3), 4096);

    public static PreviewDocument Build(string markdown, string? documentPath = null, IEnumerable<string>? vaultFolders = null, NotePreviewContext? notes = null)
    {
        markdown ??= string.Empty;
        var document = Markdig.Markdown.Parse(markdown, PipelineFactory.Preview);
        return Build(document, markdown, documentPath, vaultFolders, notes);
    }

    public static PreviewDocument Build(MarkdownDocument document, string markdown, string? documentPath = null, IEnumerable<string>? vaultFolders = null, NotePreviewContext? notes = null)
    {
        var ctx = BuildContext.Create(document, markdown, documentPath, vaultFolders, notes);
        var blocks = new List<PreviewBlock>();
        IReadOnlyDictionary<string, string> frontMatter = new Dictionary<string, string>();
        string? frontMatterRaw = null;

        foreach (var block in document)
        {
            if (block is YamlFrontMatterBlock yaml)
            {
                frontMatterRaw = yaml.Lines.ToString();
                FrontMatter.TryParse(frontMatterRaw, out frontMatter);
                blocks.Add(new FrontMatterIr(frontMatter, frontMatterRaw, Line(block), EndLine(block, ctx)));
                continue;
            }

            var converted = ConvertBlock(block, ctx);
            if (converted is not null)
            {
                blocks.Add(converted);
            }
        }

        return new PreviewDocument(blocks, frontMatter, frontMatterRaw);
    }

    /// <param name="DocumentPath">Local mode: the file being converted, which embeds and relative links resolve against.</param>
    /// <param name="NoteId">Archive mode: the note being converted, which self-embeds and relative media belong to.</param>
    private readonly record struct BuildContext(
        LineMap Lines,
        string? DocumentPath,
        IReadOnlyList<string>? Folders,
        BuildState State,
        IReadOnlySet<string> Expanding,
        int Depth, NotePreviewContext? Notes = null, string? NoteId = null)
    {
        public const int MaxEmbedDepth = 4;
        public const int MaxEmbeds = 32;

        public static BuildContext Create(MarkdownDocument syntax, string text, string? documentPath, IEnumerable<string>? folders, NotePreviewContext? notes = null)
        {
            var lines = new LineMap(text);
            var state = new BuildState(syntax, text, lines);
            // The document being previewed is already expanding: embedding it in itself is a cycle.
            var expanding = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            if (!string.IsNullOrEmpty(documentPath))
            {
                documentPath = DocumentKey(documentPath);
                state.Snapshots[documentPath] = text;
                expanding.Add(documentPath);
            }

            if (notes is not null)
            {
                expanding.Add(notes.CurrentId);
            }

            return new BuildContext(
                lines,
                documentPath,
                folders as IReadOnlyList<string> ?? folders?.ToList(),
                state,
                expanding,
                0, notes, notes?.CurrentId);
        }
    }

    /// <summary>State shared by a build and its nested embeds.</summary>
    private sealed class BuildState(MarkdownDocument rootSyntax, string rootText, LineMap rootLines)
    {
        private readonly Dictionary<string, (LineMap Lines, IReadOnlyList<OutlineNode> Nodes)> outlines = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Text of the previewed document, unsaved changes included.</summary>
        public string RootText => rootText;

        /// <summary>Full text of each local document read so far, keyed by full path.</summary>
        public Dictionary<string, string> Snapshots { get; } = new(StringComparer.OrdinalIgnoreCase);

        /// <summary>Embeds the note may still expand, repeated and nested ones included.</summary>
        public int EmbedsLeft { get; set; } = BuildContext.MaxEmbeds;

        /// <summary>Headings of a document, found once per build; the previewed document reuses its syntax tree.</summary>
        public (LineMap Lines, IReadOnlyList<OutlineNode> Nodes) Outline(string document, string markdown)
        {
            if (!outlines.TryGetValue(document, out var outline))
            {
                var root = ReferenceEquals(markdown, rootText);
                var lines = root ? rootLines : new LineMap(markdown);
                var syntax = root ? rootSyntax : Markdig.Markdown.Parse(markdown, PipelineFactory.Preview);
                outline = (lines, TocExtractor.Extract(syntax, lines.LineCount, lines));
                outlines[document] = outline;
            }

            return outline;
        }
    }

    private static PreviewBlock? ConvertBlock(Block block, BuildContext ctx)
    {
        return block switch
        {
            HeadingBlock heading => new HeadingBlockIr(
                heading.Level,
                heading.TryGetAttributes()?.Id ?? string.Empty,
                ConvertInlines(heading.Inline, ctx),
                ctx.Lines.LineOfOffset(heading.Span.Start),
                EndLine(heading, ctx)),
            ParagraphBlock paragraph => new ParagraphBlockIr(
                ConvertInlines(paragraph.Inline, ctx),
                Line(paragraph),
                EndLine(paragraph, ctx)),
            QuoteBlock quote => new QuoteBlockIr(
                ConvertChildren(quote, ctx),
                Line(quote),
                EndLine(quote, ctx)),
            ListBlock list => ConvertList(list, ctx),
            MathBlock math => ConvertMath(math.Lines.ToString().Trim(), Line(math), EndLine(math, ctx)),
            FencedCodeBlock fence => ConvertFence(fence.Info, fence.Lines.ToString(), Line(fence), EndLine(fence, ctx)),
            CodeBlock code => ConvertFence(null, code.Lines.ToString(), Line(code), EndLine(code, ctx)),
            Table table => ConvertTable(table, ctx),
            ThematicBreakBlock rule => new ThematicBreakIr(Line(rule), EndLine(rule, ctx)),
            Figure figure => new FigureBlockIr(
                ConvertChildren(figure, ctx),
                figure.OfType<FigureCaption>().Select(c => ConvertInlines(c.Inline, ctx)).FirstOrDefault(),
                Line(figure),
                EndLine(figure, ctx)),
            DefinitionList definitions => ConvertDefinitions(definitions, ctx),
            CustomContainer container => new CustomContainerIr(
                container.Info,
                ConvertChildren(container, ctx),
                Line(container),
                EndLine(container, ctx)),
            FootnoteGroup footnotes => ConvertFootnotes(footnotes, ctx),
            LinkReferenceDefinitionGroup => null,
            _ when block is ContainerBlock container => new QuoteBlockIr(
                ConvertChildren(container, ctx),
                Line(block),
                EndLine(block, ctx)),
            _ => new HtmlStubIr(block.GetType().Name, string.Empty, Line(block), EndLine(block, ctx))
        };
    }

    private static ListBlockIr ConvertList(ListBlock list, BuildContext ctx)
    {
        var items = new List<ListItemIr>(list.Count);
        var kind = list.IsOrdered && list.BulletType is 'a' or 'A' or 'i' or 'I' ? list.BulletType : '1';
        var start = list.IsOrdered ? ListBlockIr.ParseStart(list.OrderedStart, kind) : 1;

        foreach (var item in list.OfType<ListItemBlock>())
        {
            bool? check = null;
            // Only the item's own first paragraph can carry its checkbox, not a nested list's paragraph.
            var paragraph = item.Count > 0 ? item[0] as ParagraphBlock : null;
            var task = paragraph?.Inline?.FindDescendants<TaskList>().FirstOrDefault();
            if (task is not null)
            {
                check = task.Checked;
            }

            items.Add(new ListItemIr(check, ConvertChildren(item, ctx), Line(item)));
        }

        return new ListBlockIr(list.IsOrdered, start, items, Line(list), EndLine(list, ctx), kind, list.OrderedDelimiter == ')' ? ')' : '.');
    }

    private static QuoteBlockIr ConvertFootnotes(FootnoteGroup group, BuildContext ctx)
    {
        var children = new List<PreviewBlock>();
        foreach (var footnote in group.OfType<Footnote>())
        {
            var label = footnote.Label?.TrimStart('^') ?? footnote.Order.ToString();
            children.Add(new FootnoteBlockIr(
                label,
                ConvertChildren(footnote, ctx),
                Line(footnote),
                EndLine(footnote, ctx)));
        }

        return new QuoteBlockIr(children, Line(group), EndLine(group, ctx));
    }

    private static DefinitionListIr ConvertDefinitions(DefinitionList list, BuildContext ctx)
    {
        // Markdig nests the terms inside each DefinitionItem; several terms share its definitions.
        var items = new List<DefinitionItemIr>();
        foreach (var item in list.OfType<DefinitionItem>())
        {
            var terms = new List<PreviewInline>();
            var definitions = new List<PreviewBlock>();
            foreach (var child in item)
            {
                if (child is DefinitionTerm term)
                {
                    if (terms.Count > 0) terms.Add(new LineBreakInline(true));
                    terms.AddRange(ConvertInlines(term.Inline, ctx));
                }
                else if (ConvertBlock(child, ctx) is { } block)
                {
                    definitions.Add(block);
                }
            }

            items.Add(new DefinitionItemIr(terms, definitions));
        }

        return new DefinitionListIr(items, Line(list), EndLine(list, ctx));
    }

    private static TableBlockIr ConvertTable(Table table, BuildContext ctx)
    {
        var alignments = table.ColumnDefinitions
            .Select(d => d.Alignment switch
            {
                TableColumnAlign.Center => TableAlignment.Center,
                TableColumnAlign.Right => TableAlignment.Right,
                _ => TableAlignment.Left
            })
            .ToList();

        var header = new List<IReadOnlyList<IReadOnlyList<PreviewInline>>>();
        var rows = new List<IReadOnlyList<IReadOnlyList<PreviewInline>>>();
        var totalRows = 0;
        var bodyRows = 0;
        var totalColumns = alignments.Count;

        foreach (var row in table.OfType<TableRow>())
        {
            totalRows++;
            totalColumns = Math.Max(totalColumns, row.Count);
            var isHeader = row.IsHeader && header.Count == 0;
            // Rows that are not shown are only counted: their links, embeds and formulas are never resolved.
            if (!isHeader && ++bodyRows > MaxTableRows)
            {
                continue;
            }

            var cells = row.OfType<TableCell>()
                .Take(MaxTableColumns)
                .Select(cell => (IReadOnlyList<PreviewInline>)cell.Descendants<ParagraphBlock>()
                    .SelectMany((paragraph, index) => (index == 0 ? Array.Empty<PreviewInline>() : [new LineBreakInline(true)]).Concat(ConvertInlines(paragraph.Inline, ctx)))
                    .ToList())
                .ToList();
            (isHeader ? header : rows).Add(cells);
        }

        var truncated = bodyRows > MaxTableRows || totalColumns > MaxTableColumns;
        return new TableBlockIr(
            new TableGridIr(alignments, header, rows, truncated, totalRows, totalColumns),
            Line(table),
            EndLine(table, ctx));
    }

    private static PreviewBlock ConvertFence(string? language, string code, int start, int end)
    {
        code = code.TrimEnd('\r', '\n');
        if (DiagramSource.FromFence(language, code) is { } source)
        {
            return new DiagramBlockIr(source, language, RenderCache.Diagram(source), start, end);
        }

        var tokens = CodeTokenizer.Tokenize(code, language);
        return new CodeBlockIr(language, code, tokens, start, end);
    }

    private static MathBlockIr ConvertMath(string expression, int start, int end) =>
        new(expression, RenderCache.Math(expression, display: true), start, end);

    private static List<PreviewBlock> ConvertChildren(ContainerBlock container, BuildContext ctx)
    {
        var list = new List<PreviewBlock>();
        foreach (var child in container)
        {
            if (child is FigureCaption)
            {
                continue;
            }

            var converted = ConvertBlock(child, ctx);
            if (converted is not null)
            {
                list.Add(converted);
            }
        }

        return list;
    }

    private static IReadOnlyList<PreviewInline> ConvertInlines(ContainerInline? inline, BuildContext ctx)
    {
        if (inline is null)
        {
            return [];
        }

        var list = new List<PreviewInline>();
        foreach (var child in inline)
        {
            list.AddRange(ConvertInline(child, ctx));
        }

        return list;
    }

    private static IEnumerable<PreviewInline> ConvertInline(Inline inline, BuildContext ctx)
    {
        switch (inline)
        {
            case LiteralInline literal:
                foreach (var piece in ExpandWikilinks(literal.Content.ToString(), ctx))
                {
                    yield return piece;
                }

                yield break;
            case MdEmphasis emphasis:
                yield return WrapEmphasis(emphasis, ConvertInlines(emphasis, ctx));
                yield break;
            case MdCode code:
                yield return new CodeInline(code.Content);
                yield break;
            case MdLink link:
                if (string.Equals(link.Title, "embed", StringComparison.Ordinal))
                {
                    var (path, heading) = LinkResolver.SplitFragment(link.Url ?? string.Empty);
                    if (WikiIndex.IsMediaTarget(path))
                    {
                        var media = ResolveMediaEmbed(path, link.Url, ctx);
                        yield return new LinkInline(media, null, WikiIndex.IsImageTarget(path), ConvertInlines(link, ctx));
                        yield break;
                    }
                    yield return BuildEmbed(path, heading, ResolveUrl(link.Url, ctx), ctx);
                    yield break;
                }

                var url = link.IsImage ? ResolveMediaUrl(link.Url, ctx) : ResolveUrl(link.Url, ctx);
                yield return new LinkInline(url, link.Title, link.IsImage, ConvertInlines(link, ctx));
                yield break;
            case MdLineBreak br:
                yield return new LineBreakInline(br.IsHard);
                yield break;
            case HtmlEntityInline entity:
                yield return new TextInline(entity.Transcoded.ToString());
                yield break;
            case MdMathInline math:
                var expression = math.Content.ToString();
                yield return new MathInline(expression, RenderCache.Math(expression, display: math.DelimiterCount > 1));
                yield break;
            case AutolinkInline auto:
                yield return new LinkInline(auto.IsEmail ? "mailto:" + auto.Url : auto.Url, null, false, [new TextInline(auto.Url)]);
                yield break;
            case FootnoteLink { IsBackLink: false } footnote:
                yield return new FootnoteRefInline(footnote.Footnote.Label?.TrimStart('^') ?? footnote.Footnote.Order.ToString());
                yield break;
            case FootnoteLink:
                yield break;
            case TaskList:
                yield break;
            case ContainerInline container:
                foreach (var child in ConvertInlines(container, ctx))
                {
                    yield return child;
                }

                yield break;
            default:
                if (inline is LeafInline leaf)
                {
                    yield return new TextInline(leaf.ToString() ?? string.Empty);
                }

                yield break;
        }
    }

    private static IEnumerable<PreviewInline> ExpandWikilinks(string text, BuildContext ctx)
    {
        if (string.IsNullOrEmpty(text))
        {
            yield break;
        }

        var hits = WikiLinks.Find(text).ToList();
        if (hits.Count == 0)
        {
            yield return new TextInline(text);
            yield break;
        }

        var cursor = 0;
        foreach (var hit in hits)
        {
            if (hit.Start > cursor)
            {
                yield return new TextInline(text[cursor..hit.Start]);
            }

            var relative = WikiIndex.IsMediaTarget(hit.Target)
                ? hit.Target
                : hit.Target.Length == 0
                    ? (hit.Heading is { Length: > 0 } ? "#" + hit.Heading : "#")
                    : hit.Target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? hit.Target : hit.Target + ".md";
            if (hit.Heading is { Length: > 0 } &&
                hit.Target.Length > 0 &&
                !WikiIndex.IsMediaTarget(hit.Target))
            {
                relative += "#" + hit.Heading;
            }

            var url = ResolveUrl(relative, ctx);
            if (hit.Target.Length == 0)
            {
                if (hit.IsEmbed)
                {
                    yield return BuildEmbed(string.Empty, hit.Heading, url, ctx);
                }
                else
                {
                    yield return new LinkInline(relative, null, false, [new TextInline(hit.Label)]);
                }
            }
            else if (WikiIndex.IsMediaTarget(hit.Target))
            {
                var media = ResolveMediaEmbed(hit.Target, hit.Target, ctx);
                yield return new LinkInline(media, hit.Label, hit.IsEmbed && WikiIndex.IsImageTarget(hit.Target), [new TextInline(hit.Label)]);
            }
            else if (hit.IsEmbed)
            {
                yield return BuildEmbed(hit.Target.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? hit.Target : hit.Target + ".md", hit.Heading, url, ctx);
            }
            else
            {
                yield return new LinkInline(url, null, false, [new TextInline(hit.Label)]);
            }
            cursor = hit.Start + hit.Length;
        }

        if (cursor < text.Length)
        {
            yield return new TextInline(text[cursor..]);
        }
    }

    private static PreviewInline WrapEmphasis(MdEmphasis emphasis, IReadOnlyList<PreviewInline> children)
    {
        return (emphasis.DelimiterChar, emphasis.DelimiterCount) switch
        {
            ('*', 2) or ('_', 2) => new StrongInline(children),
            // ""Title"" is a citation, which the export renders as <cite>.
            ('*', 1) or ('_', 1) or ('"', 2) => new EmphasisInline(children),
            ('~', 2) => new StrikethroughInline(children),
            ('~', 1) => new SubscriptInline(children),
            ('^', _) => new SuperscriptInline(children),
            ('+', 2) => new InsertedInline(children),
            ('=', 2) => new MarkedInline(children),
            _ => emphasis.DelimiterCount >= 2 ? new StrongInline(children) : new EmphasisInline(children)
        };
    }

    /// <param name="target">The embedded path as linked, for example Note.md or notes.txt; empty for the current note.</param>
    private static WikiEmbedInline BuildEmbed(string target, string? heading, string url, BuildContext ctx)
    {
        var path = (target ?? string.Empty).Trim();
        target = path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? path[..^3] : path;
        if (ctx.Depth >= BuildContext.MaxEmbedDepth || ctx.State.EmbedsLeft <= 0)
        {
            return new WikiEmbedInline(target, heading, url, [], true);
        }

        // The cycle key is the document, or the document and section: a section may embed a sibling section, but
        // nothing may embed a document or a section that is already being expanded.
        string key, markdown, title, embedUrl, missingUrl;
        string? documentPath = null, noteId = null;
        if (ctx.Notes is not null)
        {
            var note = ctx.Notes.Resolve(path.Length == 0 ? ctx.NoteId ?? ctx.Notes.CurrentId : path);
            if (note is null)
            {
                return new WikiEmbedInline(target, heading, url, [], true);
            }

            // The current note embeds its own sections from the text being edited, like a local file.
            markdown = note.Id == ctx.Notes.CurrentId ? ctx.State.RootText : note.Markdown;
            (key, noteId, title, embedUrl, missingUrl) = (note.Id, note.Id, note.Title, "note://" + note.Id, url);
        }
        else
        {
            var resolved = path.Length == 0 ? ctx.DocumentPath : CachedLocal("embed", path, ctx, () => ResolveLocalDocument(path, ctx));
            if (string.IsNullOrEmpty(resolved))
            {
                return new WikiEmbedInline(target, heading, url, [], true);
            }

            documentPath = key = embedUrl = missingUrl = DocumentKey(resolved);
            title = target;
            if ((string.IsNullOrEmpty(heading) && ctx.Expanding.Contains(key)) || !TryReadSnapshot(ctx.State.Snapshots, key, out markdown))
            {
                return new WikiEmbedInline(target, heading, key, [], true);
            }
        }

        if (!string.IsNullOrEmpty(heading))
        {
            if (FindSection(ctx.State, key, markdown, heading) is not { } section)
            {
                return new WikiEmbedInline(target, heading, missingUrl, [], true);
            }

            markdown = section.Text;
            key += "#" + section.Key;
        }

        if (ctx.Expanding.Contains(key))
        {
            return new WikiEmbedInline(target, heading, missingUrl, [], true);
        }

        ctx.State.EmbedsLeft--;
        var expanding = new HashSet<string>(ctx.Expanding, StringComparer.OrdinalIgnoreCase) { key };
        // Source maps describe the extracted fragment; shared snapshots always retain full documents.
        var nested = new BuildContext(new LineMap(markdown), documentPath, documentPath is null ? null : ctx.Folders, ctx.State, expanding, ctx.Depth + 1, ctx.Notes, noteId);
        var blocks = new List<PreviewBlock>();
        foreach (var block in Markdig.Markdown.Parse(markdown, PipelineFactory.Preview))
        {
            if (block is not YamlFrontMatterBlock && ConvertBlock(block, nested) is { } converted)
            {
                blocks.Add(converted);
            }
        }

        return new WikiEmbedInline(title, heading, embedUrl, blocks, false);
    }

    /// <summary>
    /// Text and key (unique within the document) of a section, or null when the document has no such heading or block.
    /// Block references need no parse; headings come from the document's outline, found once per build.
    /// </summary>
    private static (string Text, string Key)? FindSection(BuildState state, string document, string markdown, string heading)
    {
        heading = heading.Trim();
        if (heading.StartsWith('^'))
        {
            return WikiIndex.ContainsHeading(markdown, heading) ? (WikiIndex.ExtractHeadingSection(markdown, heading), heading.ToLowerInvariant()) : null;
        }

        var (lines, nodes) = state.Outline(document, markdown);
        var node = nodes.FirstOrDefault(candidate => MatchesHeading(candidate, heading));
        return node is null
            ? null
            : (lines.Text[lines.OffsetOfLine(node.SourceLine)..lines.OffsetOfLine(node.SourceEndLine + 1)], "L" + node.SourceLine);
    }

    // Same matching as WikiIndex.ExtractHeadingSection: title, id or anchor, ignoring case.
    private static bool MatchesHeading(OutlineNode node, string heading)
        => string.Equals(node.Title, heading, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(node.Id, heading, StringComparison.OrdinalIgnoreCase) ||
           string.Equals(MarkdownEditing.HeadingAnchor(node.Title), MarkdownEditing.HeadingAnchor(heading), StringComparison.OrdinalIgnoreCase);

    private static bool TryReadSnapshot(Dictionary<string, string> snapshots, string path, out string markdown)
    {
        if (snapshots.TryGetValue(path, out markdown!))
        {
            return true;
        }

        try
        {
            var info = new FileInfo(path);
            if (!info.Exists || info.Length > 200_000)
            {
                return false;
            }

            markdown = File.ReadAllText(path);
            snapshots[path] = markdown;
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static string DocumentKey(string path)
    {
        try
        {
            return Path.GetFullPath(path);
        }
        catch (ArgumentException)
        {
            return path;
        }
        catch (NotSupportedException)
        {
            return path;
        }
    }

    // A media embed resolves against the document and vault folders; a network target is never probed.
    private static string ResolveMediaEmbed(string target, string? url, BuildContext ctx)
    {
        string? Resolve() => LocalPaths.IsNetworkPath(target) ? null : WikiIndex.Resolve(target, ctx.DocumentPath, ctx.Folders);
        return (ctx.Notes is null ? CachedLocal("media", target, ctx, Resolve) : Resolve()) ?? ResolveMediaUrl(url, ctx);
    }

    private static string? CachedLocal(string kind, string target, BuildContext ctx, Func<string?> resolve)
        => LocalLinks.GetOrAdd((kind, ctx.DocumentPath, ctx.Folders is { Count: > 0 } folders ? string.Join('|', folders) : string.Empty, target), _ => resolve());

    // Archive notes have no folder: a relative image can only name an attachment, never another note.
    private static string ResolveMediaUrl(string? url, BuildContext ctx)
    {
        if (ctx.Notes is null) return ResolveUrl(url, ctx);
        url ??= string.Empty;
        if (url.Length == 0 || LocalPaths.IsNetworkPath(url) || LinkResolver.HasScheme(url) || Path.IsPathFullyQualified(url)) return url;
        var (path, _) = LinkResolver.SplitFragment(url);
        var name = Path.GetFileName(Uri.UnescapeDataString(path).Replace('\\', '/'));
        return name.Length == 0 ? url : AttachmentNameScheme + Uri.EscapeDataString(ctx.NoteId ?? ctx.Notes.CurrentId) + "/" + Uri.EscapeDataString(name);
    }

    private static string ResolveUrl(string? url, BuildContext ctx)
    {
        if (ctx.Notes is not null)
        {
            if (string.IsNullOrWhiteSpace(url) || url.StartsWith('#') || IsArchiveScheme(url) || LocalPaths.IsNetworkPath(url)) return url ?? string.Empty;
            var (target, fragment) = LinkResolver.SplitFragment(url);
            if (target.EndsWith(".md", StringComparison.OrdinalIgnoreCase)) target = target[..^3];
            return "wiki://" + Uri.EscapeDataString(target) + (fragment is null ? "" : "#" + fragment);
        }

        url ??= string.Empty;
        // URLs with a scheme (http:, mailto:, file:, data:, ...) and network targets stay as written: the renderer
        // decides what to do with them, and a network target is treated like a remote resource.
        if (url.Length == 0 || url.StartsWith('#') || LinkResolver.HasScheme(url) || LocalPaths.IsNetworkPath(url))
        {
            return url;
        }

        return CachedLocal("url", url, ctx, () => ResolveLocalUrl(url, ctx))!;
    }

    private static string ResolveLocalUrl(string url, BuildContext ctx)
    {
        var (path, heading) = LinkResolver.SplitFragment(url);
        var query = path.IndexOf('?');
        path = Uri.UnescapeDataString(query < 0 ? path : path[..query]);
        var full = LinkResolver.LocalPath(path, ctx.DocumentPath);
        if (DocumentStore.IsMarkdown(path) || !Path.HasExtension(path))
        {
            var resolved = ResolveLocalDocument(path, ctx)
                ?? (full is not null && Directory.Exists(full) ? full : null)
                ?? MissingDocumentPath(path, full, ctx);
            return LocalUrl(resolved, heading);
        }

        return full is not null ? LocalUrl(full, heading) : heading is null ? path : path + "#" + heading;
    }

    /// <summary>
    /// Existing file a local link or embed names, or null. The file as written wins (LICENSE, notes.txt); a .md or
    /// extensionless target then resolves as a note, and <c>[[notes.txt]]</c>, which the wikilink parser turns into
    /// notes.txt.md, finally falls back to the file it names.
    /// </summary>
    private static string? ResolveLocalDocument(string path, BuildContext ctx)
    {
        if (path.Length == 0 || LocalPaths.IsNetworkPath(path))
        {
            return null;
        }

        if (LinkResolver.LocalPath(path, ctx.DocumentPath) is { } full && File.Exists(full))
        {
            return full;
        }

        var markdownFile = path.EndsWith(".md", StringComparison.OrdinalIgnoreCase);
        if (!markdownFile && Path.HasExtension(path))
        {
            return null;
        }

        var stem = markdownFile ? path[..^3] : path;
        if (stem.StartsWith('/') || stem.StartsWith('\\'))
        {
            // Root-relative: anchored to the document's drive, never to the process's current drive.
            if (LinkResolver.LocalPath(stem, ctx.DocumentPath) is not { } anchored)
            {
                return null;
            }

            stem = anchored;
        }

        if (stem.Length > 0 && WikiIndex.Resolve(stem.Replace('\\', '/'), ctx.DocumentPath, ctx.Folders) is { } note)
        {
            return note;
        }

        return markdownFile && LinkResolver.LocalPath(stem, ctx.DocumentPath) is { } literal && File.Exists(literal) ? literal : null;
    }

    // Where a missing document would be: a .md or extensionless target is a note, other Markdown files keep their name.
    private static string MissingDocumentPath(string path, string? full, BuildContext ctx)
    {
        if (!path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) && Path.HasExtension(path))
        {
            return full ?? path;
        }

        var file = path.EndsWith(".md", StringComparison.OrdinalIgnoreCase) ? path : path + ".md";
        return LinkResolver.LocalPath(file, ctx.DocumentPath) ?? file.Replace('\\', '/');
    }

    // Titles can contain a colon ("Re: Budget"), so an archive link stays unchanged only with a name:// scheme or one of
    // these opaque schemes; any other target is a note title.
    private static bool IsArchiveScheme(string url)
        => LinkResolver.HasScheme(url) && url.AsSpan(url.IndexOf(':')).StartsWith("://", StringComparison.Ordinal) ||
           OpaqueSchemes.Any(scheme => url.StartsWith(scheme, StringComparison.OrdinalIgnoreCase));

    private static readonly string[] OpaqueSchemes = ["mailto:", "note:", "wiki:", "attachment:", "file:", "data:"];

    private static string LocalUrl(string path, string? heading)
    {
        // A literal hash in a filename must not become an anchor in the rendered URL.
        var url = path.Contains('#') && Path.IsPathFullyQualified(path) ? LinkResolver.ToFileUri(path) : path;
        return heading is null ? url : url + "#" + heading;
    }

    private static int Line(MarkdownObject obj) => obj.Line;

    private static int EndLine(Block block, BuildContext ctx)
    {
        var end = block.Span.End;
        foreach (var child in block.Descendants<Block>()) end = Math.Max(end, child.Span.End);
        return Math.Max(block.Line, ctx.Lines.LineOfOffset(end));
    }
}
