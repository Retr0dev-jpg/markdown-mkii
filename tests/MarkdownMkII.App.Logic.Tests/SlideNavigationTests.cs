using MarkdownMkII.ViewModels;

namespace MarkdownMkII.App.Logic.Tests;

public sealed class SlideNavigationTests
{
    private static NoteEditorViewModel Deck()
    {
        var tab = new NoteEditorViewModel { Text = "# One\n\na\n\n# Two\n\nb\n\n# Three\n\nc\n" };
        tab.Reparse();
        return tab;
    }

    [Theory]
    [InlineData(1)]
    [InlineData(-1)]
    public void FromOutsideSlideModeBothDirectionsStartAtTheFirstSlide(int delta)
    {
        var tab = Deck();

        tab.ShiftSlide(delta);

        Assert.Equal(0, tab.SlideIndex);
    }

    [Fact]
    public void InsideSlideModeStepsWrapAround()
    {
        var tab = Deck();
        tab.SlideIndex = 0;

        tab.ShiftSlide(-1);
        Assert.Equal(2, tab.SlideIndex);
        tab.ShiftSlide(1);
        Assert.Equal(0, tab.SlideIndex);
        tab.ShiftSlide(1);
        Assert.Equal(1, tab.SlideIndex);
    }

    [Fact]
    public void StepParsesTextTypedSinceTheLastParse()
    {
        var tab = Deck();
        tab.SetTextFromEditor(tab.Text + "\n# Four\n\nd\n", 0, 0);
        tab.SlideIndex = 2;

        tab.ShiftSlide(1);

        Assert.Equal(3, tab.SlideIndex);
    }

    [Fact]
    public void StepBuildsThePreviewThatAnEditorModeParseSkipped()
    {
        var tab = new NoteEditorViewModel { Text = "# One\n\na\n\n# Two\n\nb\n" };
        tab.Reparse(includePreview: false);

        tab.ShiftSlide(1);

        Assert.Equal(0, tab.SlideIndex);
    }

    [Fact]
    public void WithoutSlidesNothingChanges()
    {
        var tab = new NoteEditorViewModel { Text = "", KanbanMode = true };

        tab.ShiftSlide(1);

        Assert.Equal(-1, tab.SlideIndex);
        Assert.True(tab.KanbanMode);
    }
}
