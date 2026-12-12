using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Text;
using MarkdownMkII.Services.Localization;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    [RelayCommand]
    public async Task LinkAsync()
    {
        if (CurrentNote is not { } sourceTab) return;
        if (host is null)
        {
            return;
        }

        var url = await host.PromptAsync(Strings.T("LinkUrl"), "https://");
        if (string.IsNullOrWhiteSpace(url))
        {
            return;
        }

        ApplyEdit(sourceTab, (t, s, l) => MarkdownEditing.InsertLink(t, s, l, url.Trim()));
    }

    [RelayCommand] public void CodeFence() => ApplyEdit((t, s, l) => MarkdownEditing.InsertCodeFence(t, s, l, "csharp"));
    [RelayCommand] public void HorizontalRule() => ApplyEdit((t, s, l) => MarkdownEditing.InsertHorizontalRule(t, s));
    [RelayCommand] public void DefinitionList() => ApplyEdit(MarkdownEditing.InsertDefinitionList);

    [RelayCommand] public void InsertMath() => ApplyEdit(MarkdownEditing.InsertMath);
    [RelayCommand] public void InsertMathBlock() => ApplyEdit(MarkdownEditing.InsertMathBlock);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void InsertToc()
        => ApplyEdit((t, s, l) => MarkdownEditing.InsertTableOfContents(t, s, Strings.T("TocHeading")));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void Footnote() => ApplyEdit(MarkdownEditing.InsertFootnote);

    [RelayCommand(CanExecute = nameof(HasNote))]
    public async Task CalloutAsync()
    {
        if (CurrentNote is not { } sourceTab) return;
        if (host is null)
        {
            ApplyEdit(sourceTab, (t, s, l) => MarkdownEditing.InsertCallout(t, s, l));
            return;
        }

        var kind = await host.PickAsync(
            Strings.T("CmdCallout.Label"),
            Strings.T("CmdCallout.Label"),
            MarkdownEditing.CalloutKinds);
        if (kind is null) return;
        ApplyEdit(sourceTab, (t, s, l) => MarkdownEditing.InsertCallout(t, s, l, kind));
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public async Task InsertMermaidAsync()
    {
        if (CurrentNote is not { } sourceTab) return;
        if (host is null)
        {
            return;
        }

        var typed = await host.PickAsync(Strings.T("CmdMermaid.Label"), Strings.T("MermaidKind"), EditorRules.DiagramKinds);
        // Typed text that names no offered kind would silently insert a flowchart.
        if (EditorRules.DiagramKinds.FirstOrDefault(k => k.Equals(typed?.Trim(), StringComparison.OrdinalIgnoreCase)) is not { } kind) return;
        ApplyEdit(sourceTab, (t, s, l) => MarkdownEditing.InsertMermaid(t, s, l, kind));
    }

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void InsertBlockId() => ApplyEdit((text, start, length) => MarkdownEditing.InsertBlockId(text, start, length));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void InsertBibliography()
        => ApplyEdit((text, _, _) => MarkdownCitations.Upsert(text, Strings.T("BibliographyHeading")));

    [RelayCommand(CanExecute = nameof(HasNote))]
    public void InsertTimestamp()
        => ApplyEdit((t, s, l) => MarkdownEditing.InsertTimestamp(t, s, l, DateTimeOffset.Now));
}
