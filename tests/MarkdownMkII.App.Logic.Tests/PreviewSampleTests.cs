using MarkdownMkII.Core.Preview;
using MarkdownMkII.Preview;

namespace MarkdownMkII.App.Logic.Tests;

/// <summary>PreviewChecks draws this note with the real XAML renderer; it must keep the cases that once broke it.</summary>
public sealed class PreviewSampleTests
{
    [Fact]
    public void LinksSampleHoldsImagesAndFormulasInLinksAndNetworkTargets()
    {
        var document = PreviewBuilder.Build(File.ReadAllText(Path.Combine(FindRepoRoot(), "tests", "MarkdownMkII.App.RuntimeChecks", "Samples", "Links and images.md")));
        var inlines = document.Blocks.OfType<ParagraphBlockIr>().SelectMany(p => Flatten(p.Inlines)).ToList();
        var links = inlines.OfType<LinkInline>().Where(link => !link.IsImage).ToList();

        Assert.Contains(links, link => Flatten(link.Children).OfType<LinkInline>().Any(child => child.IsImage));
        Assert.Contains(links, link => Flatten(link.Children).OfType<MathInline>().Any(math => math.Layout.Error is null));
        Assert.Equal(2, inlines.OfType<LinkInline>().Count(image => image.IsImage && PreviewLinks.ClassifyImage(image.Url, null) == ImageTarget.Network));
        var data = inlines.OfType<LinkInline>().Where(image => image.IsImage && PreviewLinks.ClassifyImage(image.Url, null) == ImageTarget.Data).ToList();
        Assert.Equal(3, data.Count);
        Assert.Equal(2, data.Count(image => PreviewLinks.DataImageBytes(image.Url) is not null));
        Assert.Contains(links, link => PreviewLinks.Classify(link.Url) == PreviewTarget.Network);
        Assert.Contains(inlines, inline => inline is FootnoteRefInline);
        Assert.Contains(inlines, inline => inline is SuperscriptInline);
        Assert.Contains(inlines, inline => inline is SubscriptInline);
    }

    private static IEnumerable<PreviewInline> Flatten(IEnumerable<PreviewInline> inlines)
    {
        foreach (var inline in inlines)
        {
            yield return inline;
            var children = inline switch
            {
                LinkInline link => link.Children,
                StrongInline strong => strong.Children,
                EmphasisInline emphasis => emphasis.Children,
                _ => []
            };
            foreach (var child in Flatten(children))
            {
                yield return child;
            }
        }
    }

    private static string FindRepoRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null && !File.Exists(Path.Combine(directory.FullName, "MarkdownMkII.slnx")))
        {
            directory = directory.Parent;
        }

        return directory?.FullName ?? throw new DirectoryNotFoundException("MarkdownMkII.slnx");
    }
}
