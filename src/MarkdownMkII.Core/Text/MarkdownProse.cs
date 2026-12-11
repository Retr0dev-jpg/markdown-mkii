using System.Text;
using Markdig.Syntax;
using Markdig.Syntax.Inlines;

namespace MarkdownMkII.Core.Text;

/// <summary>The literal text of paragraphs and headings, without code, links, math, entities or escapes.</summary>
internal static class MarkdownProse
{
    /// <summary>Stands in for anything that is not prose, so it neither matches a pattern nor joins two words.</summary>
    public const char Gap = '\u0001';

    public static IEnumerable<(LeafBlock Block, string Text)> Blocks(MarkdownDocument document, bool headings)
    {
        foreach (var leaf in document.Descendants<LeafBlock>())
        {
            if (leaf.Inline is null || (!headings && leaf is HeadingBlock))
            {
                continue;
            }

            var builder = new StringBuilder();
            Append(leaf.Inline, builder);
            yield return (leaf, builder.ToString());
        }
    }

    private static void Append(ContainerInline container, StringBuilder builder)
    {
        foreach (var inline in container)
        {
            switch (inline)
            {
                case LiteralInline literal:
                    var content = literal.Content.ToString();
                    // Markdig keeps an escaped character at the start of the literal that follows it.
                    builder.Append(literal.IsFirstCharacterEscaped && content.Length > 0 ? Gap + content[1..] : content);
                    break;
                case LineBreakInline:
                    builder.Append('\n');
                    break;
                case LinkInline:
                    builder.Append(Gap);
                    break;
                case ContainerInline nested:
                    Append(nested, builder);
                    break;
                default:
                    builder.Append(Gap);
                    break;
            }
        }
    }
}
