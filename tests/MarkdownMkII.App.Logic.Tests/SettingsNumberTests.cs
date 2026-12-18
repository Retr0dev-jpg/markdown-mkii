using MarkdownMkII.Services;
using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class SettingsNumberTests
{
    // A NumberBox whose text is deleted pushes NaN through its two-way binding.
    [Fact]
    public void ClearingANumberBoxKeepsEverySettingAndShowsItAgain()
    {
        var settings = SettingsService.Instance;
        var vm = new SettingsViewModel();
        var (tab, font, line, zoom) = (settings.Editor.TabSize, settings.Editor.FontSize, settings.Editor.LineHeight, settings.Preview.Zoom);

        vm.TabSize = double.NaN;
        vm.FontSize = double.NaN;
        vm.LineHeight = double.NaN;
        vm.PreviewZoom = double.NaN;

        Assert.Equal(tab, vm.TabSize);
        Assert.Equal(font, vm.FontSize);
        Assert.Equal(line, vm.LineHeight);
        Assert.Equal(zoom, vm.PreviewZoom);
        Assert.Equal((tab, font, line, zoom), (settings.Editor.TabSize, settings.Editor.FontSize, settings.Editor.LineHeight, settings.Preview.Zoom));
    }
}
