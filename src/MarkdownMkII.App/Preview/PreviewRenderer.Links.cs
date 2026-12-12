using MarkdownMkII.Core.Preview;
using MarkdownMkII.Core.Services;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services;
using MarkdownMkII.ViewModels;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Windows.System;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
    private Microsoft.UI.Xaml.Documents.Inline CreateLink(LinkInline link, EditorViewModel? editor)
    {
        var url = link.Url ?? string.Empty;
        var target = PreviewLinks.Classify(url, localDocumentPath);
        var (path, _) = LinkResolver.SplitFragment(url);
        if (target == PreviewTarget.Other && path.StartsWith("file:", StringComparison.OrdinalIgnoreCase) &&
            Uri.TryCreate(path, UriKind.Absolute, out var localUri))
            path = localUri.LocalPath;
        var sourcePath = embeddedDocumentPath;
        var children = link.Children.SelectMany(child => CreateInlines(child, editor, inLink: true)).ToList();
        if (children.Count == 0)
        {
            children.Add(new Run { Text = PreviewLinks.DisplayUrl(url) });
        }

        var local = target == PreviewTarget.Other && !string.IsNullOrEmpty(path) && DocumentStore.IsMarkdown(path);
        if (children.Any(HoldsElements))
        {
            // A Hyperlink cannot contain an InlineUIContainer (images, formulas): the link becomes a button around them.
            var paragraph = new Paragraph();
            foreach (var child in children)
            {
                paragraph.Inlines.Add(child);
            }

            var content = new RichTextBlock { IsTextSelectionEnabled = false, FontSize = inlineFontSize };
            content.Blocks.Add(paragraph);
            var button = new HyperlinkButton { Content = content, Padding = new Thickness(0) };
            if (local)
            {
                MarkIfMissing(path, brush => button.Foreground = brush);
            }

            button.Click += async (_, _) => await OpenLinkAsync(target, url, path, sourcePath, editor);
            ToolTipService.SetToolTip(button, PreviewLinks.DisplayUrl(url));
            Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(button, PreviewLinks.PlainText(link.Children));
            return new InlineUIContainer { Child = button };
        }

        var hyper = new Hyperlink();
        hyper.Click += async (_, _) => await OpenLinkAsync(target, url, path, sourcePath, editor);
        foreach (var child in children)
        {
            hyper.Inlines.Add(child);
        }

        if (local)
        {
            MarkIfMissing(path, brush => hyper.Foreground = brush);
        }

        return hyper;
    }

    /// <summary>A link to a Markdown file that does not exist is drawn in the critical color.</summary>
    private void MarkIfMissing(string path, Action<Brush> mark)
    {
        // Even File.Exists on a network path opens a session with that host.
        if (LocalPaths.IsNetworkPath(path))
        {
            return;
        }

        var critical = palette.Brush("SystemFillColorCriticalBrush");
        probes.Add((() => File.Exists(path) ? path : null, found =>
        {
            if (found is null)
            {
                mark(critical);
            }
        }));
    }

    private static bool HoldsElements(Microsoft.UI.Xaml.Documents.Inline inline) => inline switch
    {
        InlineUIContainer or Hyperlink => true,
        Span span => span.Inlines.Any(HoldsElements),
        _ => false
    };

    private static async Task OpenLinkAsync(PreviewTarget target, string url, string path, string? sourcePath, EditorViewModel? editor)
    {
        try
        {
            switch (target)
            {
                case PreviewTarget.Anchor when editor is not null:
                    var anchor = url.TrimStart('#');
                    if (sourcePath is not null) await editor.OpenTargetAsync(sourcePath + "#" + anchor);
                    else editor.GoToHeading(anchor);
                    break;
                case PreviewTarget.Web:
                    await Launcher.LaunchUriAsync(new Uri(url));
                    break;
                case PreviewTarget.Attachment:
                    await ArchiveAssets.OpenAsync(path);
                    break;
                case PreviewTarget.Network:
                    await LocalFileLauncher.ExplainNetworkPathAsync(url);
                    break;
                case PreviewTarget.Other when editor is not null:
                    await editor.OpenTargetAsync(url);
                    break;
            }
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Preview", "Link not opened", ex);
        }
    }
}
