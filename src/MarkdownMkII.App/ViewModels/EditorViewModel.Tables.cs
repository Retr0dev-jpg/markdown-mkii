using CommunityToolkit.Mvvm.Input;
using MarkdownMkII.Core.Text;

namespace MarkdownMkII.ViewModels;

public partial class EditorViewModel
{
    [RelayCommand] public void Table() => ApplyEdit((t, s, l) => MarkdownEditing.InsertTable(t, s, 2, 3));
    [RelayCommand] public void AddTableRow() => ApplyEdit((t, s, l) => MarkdownEditing.AddTableRow(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void DuplicateTableRow() => ApplyEdit((t, s, l) => MarkdownEditing.DuplicateTableRow(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void DeleteTableRow() => ApplyEdit((t, s, l) => MarkdownEditing.DeleteTableRow(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void AddTableColumn() => ApplyEdit((t, s, l) => MarkdownEditing.AddTableColumn(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void DeleteTableColumn() => ApplyEdit((t, s, l) => MarkdownEditing.DeleteTableColumn(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void MoveTableColumnLeft() => ApplyEdit((t, s, l) => MarkdownEditing.MoveTableColumn(t, s, l, -1) ?? new EditResult(t, s, l));
    [RelayCommand] public void MoveTableColumnRight() => ApplyEdit((t, s, l) => MarkdownEditing.MoveTableColumn(t, s, l, 1) ?? new EditResult(t, s, l));
    [RelayCommand] public void DuplicateTableColumn() => ApplyEdit((t, s, l) => MarkdownEditing.DuplicateTableColumn(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void TableToList() => ApplyEdit((t, s, l) => MarkdownEditing.TableToList(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void ListToTable() => ApplyEdit((t, s, l) => MarkdownEditing.ListToTable(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void MoveTableRowUp() => ApplyEdit((t, s, l) => MarkdownEditing.MoveTableRow(t, s, l, -1) ?? new EditResult(t, s, l));
    [RelayCommand] public void MoveTableRowDown() => ApplyEdit((t, s, l) => MarkdownEditing.MoveTableRow(t, s, l, 1) ?? new EditResult(t, s, l));
    [RelayCommand]
    public void CopyTable()
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        var (start, _) = host.GetSelection();
        var csv = MarkdownEditing.TableToDelimited(CurrentNote.Text, start);
        if (csv is null)
        {
            return;
        }

        _ = CopyToClipboardAsync(csv);
    }

    [RelayCommand]
    public void CopyTableTsv()
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        var (start, _) = host.GetSelection();
        var tsv = MarkdownEditing.TableToDelimited(CurrentNote.Text, start, '\t');
        if (tsv is null)
        {
            return;
        }

        _ = CopyToClipboardAsync(tsv);
    }

    [RelayCommand]
    public void CopyTableHtml()
    {
        if (CurrentNote is null || host is null)
        {
            return;
        }

        var (start, _) = host.GetSelection();
        var html = MarkdownEditing.TableToHtml(CurrentNote.Text, start);
        if (html is null)
        {
            return;
        }

        _ = CopyToClipboardAsync(html);
    }

    [RelayCommand]
    public void FormatTable() => ApplyEdit((t, s, l) => MarkdownEditing.FormatTable(t, s, l) ?? new EditResult(t, s, l));

    [RelayCommand]
    public void TableFromCsv()
        => ApplyEdit((t, s, l) => MarkdownEditing.InsertTableFromDelimited(
            t,
            s,
            l,
            l == 0 ? string.Empty : t.Substring(s, l)));
    [RelayCommand] public void AlignTableLeft() => ApplyEdit((t, s, l) => MarkdownEditing.AlignTableColumn(t, s, l, "left") ?? new EditResult(t, s, l));
    [RelayCommand] public void AlignTableCenter() => ApplyEdit((t, s, l) => MarkdownEditing.AlignTableColumn(t, s, l, "center") ?? new EditResult(t, s, l));
    [RelayCommand] public void AlignTableRight() => ApplyEdit((t, s, l) => MarkdownEditing.AlignTableColumn(t, s, l, "right") ?? new EditResult(t, s, l));
    [RelayCommand] public void SortTable() => ApplyEdit((t, s, l) => MarkdownEditing.SortTableColumn(t, s, l) ?? new EditResult(t, s, l));
    [RelayCommand] public void SortTableDescending() => ApplyEdit((t, s, l) => MarkdownEditing.SortTableColumn(t, s, l, descending: true) ?? new EditResult(t, s, l));
    [RelayCommand] public void TransposeTable() => ApplyEdit((t, s, l) => MarkdownEditing.TransposeTable(t, s, l) ?? new EditResult(t, s, l));
}
