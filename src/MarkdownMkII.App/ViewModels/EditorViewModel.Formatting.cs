using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Markdown;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    [RelayCommand] public void Bold() => ApplyEdit(MarkdownEditing.ToggleBold);
    [RelayCommand] public void Italic() => ApplyEdit(MarkdownEditing.ToggleItalic);
    [RelayCommand] public void Strike() => ApplyEdit(MarkdownEditing.ToggleStrikethrough);
    [RelayCommand] public void InlineCode() => ApplyEdit(MarkdownEditing.ToggleInlineCode);
    [RelayCommand] public void Highlight() => ApplyEdit(MarkdownEditing.ToggleHighlight);
    [RelayCommand] public void Superscript() => ApplyEdit(MarkdownEditing.ToggleSuperscript);
    [RelayCommand] public void Subscript() => ApplyEdit(MarkdownEditing.ToggleSubscript);
    [RelayCommand] public void Inserted() => ApplyEdit(MarkdownEditing.ToggleInserted);
    [RelayCommand] public void Heading1() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleHeading(t, s, l, 1));
    [RelayCommand] public void Heading2() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleHeading(t, s, l, 2));
    [RelayCommand] public void Heading3() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleHeading(t, s, l, 3));
    [RelayCommand] public void Heading4() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleHeading(t, s, l, 4));
    [RelayCommand] public void Heading5() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleHeading(t, s, l, 5));
    [RelayCommand] public void Heading6() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleHeading(t, s, l, 6));
    [RelayCommand] public void CycleHeading() => ApplyEdit(MarkdownEditing.CycleHeading);
    [RelayCommand] public void PromoteHeading() => ApplyEdit((t, s, l) => MarkdownEditing.ShiftHeadingLevel(t, s, l, -1));
    [RelayCommand] public void DemoteHeading() => ApplyEdit((t, s, l) => MarkdownEditing.ShiftHeadingLevel(t, s, l, 1));
    [RelayCommand] public void BulletList() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleList(t, s, l, false));
    [RelayCommand] public void NumberedList() => ApplyEdit((t, s, l) => MarkdownEditing.ToggleList(t, s, l, true));
    [RelayCommand] public void TaskList() => ApplyEdit(MarkdownEditing.ToggleTaskItem);
    [RelayCommand] public void CheckTasks() => ApplyEdit((t, s, l) => MarkdownEditing.SetTasksChecked(t, s, l, true));
    [RelayCommand] public void UncheckTasks() => ApplyEdit((t, s, l) => MarkdownEditing.SetTasksChecked(t, s, l, false));
    [RelayCommand] public void Quote() => ApplyEdit(MarkdownEditing.ToggleQuote);
    [RelayCommand] public void NestQuote() => ApplyEdit(MarkdownEditing.NestQuote);
    [RelayCommand] public void UnnestQuote() => ApplyEdit(MarkdownEditing.UnnestQuote);

    [RelayCommand] public void MoveLineUp() => ApplyEdit((t, s, l) => MarkdownEditing.MoveLines(t, s, l, -1));
    [RelayCommand] public void MoveLineDown() => ApplyEdit((t, s, l) => MarkdownEditing.MoveLines(t, s, l, 1));
    [RelayCommand] public void MoveHeadingUp() => ApplyEdit((t, s, l) => MarkdownEditing.MoveHeadingSection(t, s, -1) ?? MarkdownEditing.MoveLines(t, s, l, -1));
    [RelayCommand] public void MoveHeadingDown() => ApplyEdit((t, s, l) => MarkdownEditing.MoveHeadingSection(t, s, 1) ?? MarkdownEditing.MoveLines(t, s, l, 1));
    [RelayCommand] public void SelectHeading() => ApplyEdit((t, s, l) => MarkdownEditing.SelectHeadingSection(t, s) ?? new EditResult(t, s, l));

    [RelayCommand] public void DuplicateLine() => ApplyEdit(MarkdownEditing.DuplicateLines);
    [RelayCommand] public void DeleteLine() => ApplyEdit(MarkdownEditing.DeleteLines);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void FormatDocument() => ApplyEdit((t, s, l) => MarkdownEditing.FormatDocument(t));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ToggleComment() => ApplyEdit(MarkdownEditing.ToggleHtmlComment);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void SortLines() => ApplyEdit(MarkdownEditing.SortSelectedLines);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ReverseLines() => ApplyEdit(MarkdownEditing.ReverseSelectedLines);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void SortList() => ApplyEdit((t, s, l) => MarkdownEditing.SortListItems(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void DuplicateListItem()
        => ApplyEdit((t, s, l) => MarkdownEditing.DuplicateListItem(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void MoveListItemUp()
        => ApplyEdit((t, s, l) => MarkdownEditing.MoveListItem(t, s, l, -1) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void MoveListItemDown()
        => ApplyEdit((t, s, l) => MarkdownEditing.MoveListItem(t, s, l, 1) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void DeleteListItem()
        => ApplyEdit((t, s, l) => MarkdownEditing.DeleteListItem(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ConvertToOrderedList()
        => ApplyEdit((t, s, l) => MarkdownEditing.ConvertList(t, s, l, ordered: true) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ConvertToBulletList()
        => ApplyEdit((t, s, l) => MarkdownEditing.ConvertList(t, s, l, ordered: false) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void CycleBulletMarker()
        => ApplyEdit((t, s, l) => MarkdownEditing.CycleBulletMarker(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void IndentList()
        => ApplyEdit((t, s, l) => MarkdownEditing.IndentList(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void OutdentList()
        => ApplyEdit((t, s, l) => MarkdownEditing.OutdentList(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void QuoteToCallout()
        => ApplyEdit((t, s, l) => MarkdownEditing.QuoteToCallout(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void CalloutToQuote()
        => ApplyEdit((t, s, l) => MarkdownEditing.CalloutToQuote(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void CycleCalloutKind()
        => ApplyEdit((t, s, l) => MarkdownEditing.CycleCalloutKind(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void LinesToTaskList()
        => ApplyEdit((t, s, l) => MarkdownEditing.LinesToTaskList(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void TaskListToLines()
        => ApplyEdit((t, s, l) => MarkdownEditing.TaskListToLines(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void StripTrailingWhitespace()
        => ApplyEdit((t, _, _) => new EditResult(MarkdownEditing.StripTrailingWhitespace(t), 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void JoinLines() => ApplyEdit(MarkdownEditing.JoinLines);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ReflowParagraph() => ApplyEdit(MarkdownEditing.ReflowParagraph);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void Uppercase() => ApplyEdit((t, s, l) => MarkdownEditing.ChangeCase(t, s, l, upper: true));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void Lowercase() => ApplyEdit((t, s, l) => MarkdownEditing.ChangeCase(t, s, l, upper: false));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void TitleCase() => ApplyEdit(MarkdownEditing.TitleCase);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void SentenceCase() => ApplyEdit(MarkdownEditing.SentenceCase);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void Typographer() => ApplyEdit((t, _, _) => MarkdownEditing.ApplyTypographer(t));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ConvertWikilinks()
        => ApplyEdit((text, _, _) => new EditResult(WikiLinks.ToMarkdownLinks(text), 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void ConvertMarkdownLinks()
        => ApplyEdit((text, _, _) => new EditResult(WikiLinks.ToWikilinks(text), 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void UnwrapWikilinks()
        => ApplyEdit((text, _, _) => new EditResult(WikiLinks.Unwrap(text), 0, 0));

    [RelayCommand]
    public void WrapDetails() => ApplyEdit((t, s, l) => MarkdownEditing.WrapDetails(t, s, l));

    [RelayCommand]
    public void UnwrapDetails() => ApplyEdit((t, s, l) => MarkdownEditing.UnwrapDetails(t, s) ?? new EditResult(t, s, l));

    [RelayCommand]
    public void NormalizeListMarkers() => ApplyEdit((t, s, l) => MarkdownEditing.NormalizeListMarkers(t));

    [RelayCommand]
    public void ToSetextHeading() => ApplyEdit((t, s, l) => MarkdownEditing.ToSetextHeading(t, s) ?? new EditResult(t, s, l));

    [RelayCommand]
    public void FromSetextHeading() => ApplyEdit((t, s, l) => MarkdownEditing.FromSetextHeading(t, s) ?? new EditResult(t, s, l));

    [RelayCommand]
    public void DuplicateHeading() => ApplyEdit((t, s, l) => MarkdownEditing.DuplicateHeadingSection(t, s) ?? new EditResult(t, s, l));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void AssignMissingBlockIds()
        => ApplyEdit((text, _, _) => MarkdownEditing.AssignMissingBlockIds(text) ?? new EditResult(text, 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void StripBlockIds()
        => ApplyEdit((text, _, _) => MarkdownEditing.StripBlockIds(text) ?? new EditResult(text, 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void UnwrapFence()
        => ApplyEdit((text, start, length) => MarkdownEditing.UnwrapFence(text, start, length) ?? new EditResult(text, start, length));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public async Task SetFenceLanguageAsync()
    {
        if (CurrentNote is not { } sourceTab) return;
        if (host is null)
        {
            return;
        }

        var language = await host.PromptAsync(Strings.T("FenceLanguageTitle"), "csharp");
        if (language is null)
        {
            return;
        }

        ApplyEdit(sourceTab, (text, start, _) => MarkdownEditing.SetFenceLanguage(text, start, language.Trim()) ?? new EditResult(text, start, 0));
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void StripHtmlComments()
        => ApplyEdit((text, _, _) => MarkdownEditing.StripHtmlComments(text) ?? new EditResult(text, 0, 0));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void NumberHeadings()
        => ApplyEdit((text, _, _) => MarkdownEditing.NumberHeadings(text));
}
