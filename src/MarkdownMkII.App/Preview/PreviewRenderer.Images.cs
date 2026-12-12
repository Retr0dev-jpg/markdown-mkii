using MarkdownMkII.Core.Preview;
using MarkdownMkII.Services;
using MarkdownMkII.Services.Localization;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Controls;
using Microsoft.UI.Xaml.Controls.Primitives;
using Microsoft.UI.Xaml.Documents;
using Microsoft.UI.Xaml.Media;
using Microsoft.UI.Xaml.Media.Imaging;
using System.Runtime.InteropServices;
using Path = System.IO.Path;

namespace MarkdownMkII.Preview;

public sealed partial class PreviewRenderer
{
    private static async Task ShowAttachmentAsync(Image preview, string uri, Action failed)
    {
        if (await ArchiveAssets.AttachmentImageAsync(uri) is { } source)
        {
            preview.Source = source;
        }
        else
        {
            failed();
        }
    }

    private static async Task ShowDataImageAsync(Image preview, byte[] data, Action failed)
    {
        try
        {
            using var stream = new MemoryStream(data, writable: false);
            using var random = stream.AsRandomAccessStream();
            if (PreviewLinks.LooksLikeSvg(data))
            {
                var svg = new SvgImageSource();
                if (await svg.SetSourceAsync(random) != SvgImageSourceLoadStatus.Success)
                {
                    failed();
                    return;
                }

                preview.Source = svg;
            }
            else
            {
                var bitmap = new BitmapImage();
                await bitmap.SetSourceAsync(random);
                preview.Source = bitmap;
            }
        }
        catch (Exception ex) when (ex is COMException or ArgumentException)
        {
            // Bytes that no image codec reads fall back like an image that failed to load.
            failed();
        }
    }

    /// <summary>BitmapImage cannot decode SVG.</summary>
    private static ImageSource Source(Uri uri, bool svg, Action failed)
    {
        if (!svg)
        {
            return new BitmapImage(uri);
        }

        var source = new SvgImageSource(uri);
        source.OpenFailed += (_, _) => failed();
        return source;
    }

    /// <param name="inLink">Inside link text the enclosing button takes the click, so there is no zoom flyout.</param>
    private InlineUIContainer CreateImage(LinkInline image, bool inLink)
    {
        var container = new InlineUIContainer();
        var target = PreviewLinks.ClassifyImage(image.Url, localDocumentPath);
        if (target == ImageTarget.Network)
        {
            // Never loaded, not even with remote images on: Windows would fetch it over SMB or WebDAV.
            var network = new TextBlock { Text = image.Url, Opacity = 0.7, FontSize = inlineFontSize };
            ToolTipService.SetToolTip(network, Strings.Format(Strings.DefaultMap, "LocalFileNetworkBlocked", image.Url));
            container.Child = network;
            return container;
        }

        if (target == ImageTarget.Remote && !SettingsService.Instance.Preview.LoadRemoteImages)
        {
            if (inLink || !Uri.TryCreate(image.Url, UriKind.Absolute, out var remote))
            {
                container.Child = new TextBlock { Text = image.Url, FontSize = inlineFontSize };
                return container;
            }

            // The image stays unloaded; opening it in the browser is the user's choice.
            var blocked = new HyperlinkButton { Content = image.Url, FontSize = inlineFontSize };
            blocked.Click += async (_, _) => await OpenLinkAsync(PreviewTarget.Web, remote.AbsoluteUri, remote.AbsoluteUri, null, null);
            ToolTipService.SetToolTip(blocked, Strings.T("PreviewRemoteImageBlocked"));
            container.Child = blocked;
            return container;
        }

        // A failed image shows its alt text (or URL) instead of an empty box.
        var alt = PreviewLinks.PlainText(image.Children);
        var fallback = alt.Length > 0 ? alt : PreviewLinks.DisplayUrl(image.Url);
        var data = target == ImageTarget.Data ? PreviewLinks.DataImageBytes(image.Url) : null;
        if (target == ImageTarget.Data && data is null)
        {
            var unshown = new TextBlock { Text = fallback, TextWrapping = TextWrapping.Wrap, FontSize = inlineFontSize };
            ToolTipService.SetToolTip(unshown, Strings.Format(Strings.DefaultMap, "PreviewDataImageNotShown", PreviewLinks.MaxDataImageBytes / (1024 * 1024)));
            container.Child = unshown;
            return container;
        }

        try
        {
            var preview = new Image
            {
                MaxHeight = 360,
                Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Left
            };
            if (alt.Length > 0)
            {
                Microsoft.UI.Xaml.Automation.AutomationProperties.SetName(preview, alt);
            }

            var fontSize = inlineFontSize;
            void Fail() => container.Child = new TextBlock { Text = fallback, TextWrapping = TextWrapping.Wrap, FontSize = fontSize };
            preview.ImageFailed += (_, _) => Fail();
            if (target == ImageTarget.Attachment)
            {
                _ = ShowAttachmentAsync(preview, image.Url, Fail);
            }
            else if (data is not null)
            {
                _ = SafeTask.RunAsync("Preview", () => ShowDataImageAsync(preview, data, Fail));
            }
            else if (target == ImageTarget.Remote)
            {
                var uri = new Uri(image.Url);
                preview.Source = Source(uri, uri.AbsolutePath.EndsWith(".svg", StringComparison.OrdinalIgnoreCase), Fail);
            }
            else
            {
                var (url, document) = (image.Url, localDocumentPath);
                probes.Add((() => LinkResolver.TryResolveLocal(url, document), local =>
                {
                    if (local is null || !LinkResolver.IsSafeLocalImage(local))
                    {
                        container.Child = new TextBlock { Text = url, FontSize = fontSize };
                        return;
                    }

                    preview.Source = Source(new Uri(Path.GetFullPath(local)),
                        Path.GetExtension(local).Equals(".svg", StringComparison.OrdinalIgnoreCase), Fail);
                }));
            }

            container.Child = preview;
            if (inLink)
            {
                return container;
            }

            Flyout? flyout = null;
            preview.Tapped += (_, args) =>
            {
                args.Handled = true;
                if (preview.Source is not { } source)
                {
                    return;
                }

                flyout ??= new Flyout
                {
                    Content = new ScrollViewer
                    {
                        ZoomMode = ZoomMode.Enabled,
                        MinZoomFactor = 0.5f,
                        MaxZoomFactor = 4,
                        HorizontalScrollBarVisibility = ScrollBarVisibility.Auto,
                        VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                        Width = 720,
                        Height = 520,
                        Content = new Image { Source = source, Stretch = Stretch.Uniform }
                    },
                    Placement = FlyoutPlacementMode.Bottom
                };
                flyout.ShowAt(preview);
            };
        }
        catch (Exception ex)
        {
            DiagnosticsService.LogError("Preview", "Image not loaded", ex);
            container.Child = new TextBlock { Text = PreviewLinks.DisplayUrl(image.Url), FontSize = inlineFontSize };
        }

        return container;
    }
}
