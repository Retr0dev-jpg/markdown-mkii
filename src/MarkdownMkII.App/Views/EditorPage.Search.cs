using MarkdownMkII.Core.Text;
using Microsoft.UI.Xaml;
using Microsoft.UI.Xaml.Automation.Peers;
using Microsoft.UI.Xaml.Input;
using Windows.System;

namespace MarkdownMkII.Views;

public sealed partial class EditorPage
{
    private FindReplaceOptions CurrentFindOptions()
    {
        var inSelection = FindInSelectionBox.IsChecked == true && findRangeLength >= 0;
        return new FindReplaceOptions
        {
            MatchCase = MatchCaseBox.IsChecked == true,
            WholeWord = WholeWordBox.IsChecked == true,
            UseRegex = RegexBox.IsChecked == true,
            WrapAround = !inSelection,
            RangeStart = inSelection ? findRangeStart : 0,
            RangeLength = inSelection ? findRangeLength : -1
        };
    }

    private void OnFindInSelectionChanged(object sender, RoutedEventArgs e)
    {
        if (FindInSelectionBox.IsChecked == true)
        {
            var (start, length) = GetSelection();
            findRangeStart = start;
            findRangeLength = length;
        }
        else
        {
            findRangeLength = -1;
        }

        UpdateFindCount();
    }

    /// <summary>Applies a new query or option; the highlight pass also counts the matches.</summary>
    private void UpdateFindCount()
    {
        // Clearing an unloaded page empties the find box: that must not erase the note's query.
        if (isApplyingText || !IsLoaded) return;
        if (ViewModel.CurrentNote is { } tab) tab.FindQuery = FindBox.Text;
        else FindCount.Text = string.Empty;
        ApplyHighlight();
        // A live region is announced only when the app raises this; here once per search, not on every highlight pass.
        if (FindCount.Text.Length > 0 && AutomationPeer.ListenerExists(AutomationEvents.LiveRegionChanged))
            FrameworkElementAutomationPeer.CreatePeerForElement(FindCount)?.RaiseAutomationEvent(AutomationEvents.LiveRegionChanged);
    }

    private void OnFindQueryChanged()
    {
        // Loading a note restores its own query; typing searches once the query settles.
        if (ViewModel.CurrentNote?.FindQuery == FindBox.Text) return;
        if (findTimer is null)
        {
            findTimer = DispatcherQueue.CreateTimer();
            findTimer.IsRepeating = false;
            findTimer.Interval = TimeSpan.FromMilliseconds(150);
            findTimer.Tick += (_, _) => UpdateFindCount();
        }
        findTimer.Stop();
        findTimer.Start();
    }

    private void OnFindPrevious(object sender, RoutedEventArgs e) => FindPrevious();

    private void OnFindNext(object sender, RoutedEventArgs e) => FindNext();

    // Focus stays in the find bar (the editor still shows the selected match): with focus in the
    // editor, the next Enter would replace the match with a line break.
    private void FindPrevious()
    {
        if (ViewModel.CurrentNote is null)
        {
            return;
        }

        var (start, _) = GetSelection();
        var match = FindReplace.FindPrevious(ViewModel.CurrentNote.Text, FindBox.Text, start, CurrentFindOptions());
        if (match is { } found)
        {
            SetSelection(found.Start, found.Length);
        }
    }

    private void FindNext()
    {
        if (ViewModel.CurrentNote is null)
        {
            return;
        }

        var (start, length) = GetSelection();
        var from = length == 0 ? start : start + length;
        var match = FindReplace.FindNext(ViewModel.CurrentNote.Text, FindBox.Text, from, CurrentFindOptions());
        if (match is { } found)
        {
            SetSelection(found.Start, found.Length);
        }
    }

    private void OnReplace(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentNote is null)
        {
            return;
        }

        var (start, length) = GetSelection();
        if (length == 0)
        {
            FindNext();
            return;
        }

        var result = FindReplace.ReplaceMatch(
            ViewModel.CurrentNote.Text,
            FindBox.Text,
            ReplaceBox.Text,
            new FindMatch(start, length),
            CurrentFindOptions());
        if (result is not { } edit)
        {
            FindNext();
            return;
        }
        ViewModel.CurrentNote.ApplyEdit(edit);
        if (FindInSelectionBox.IsChecked == true) findRangeLength += edit.SelectionLength - length;
        ApplyText(edit.Text, edit.SelectionStart, edit.SelectionLength);
    }

    private void OnReplaceAll(object sender, RoutedEventArgs e)
    {
        if (ViewModel.CurrentNote is null)
        {
            return;
        }

        var original = ViewModel.CurrentNote.Text;
        var (text, count) = FindReplace.ReplaceAll(original, FindBox.Text, ReplaceBox.Text, CurrentFindOptions());
        if (count == 0 || text == original) return;
        // Carry the selection through, as whole-document commands do, instead of jumping to the start.
        var (start, length) = GetSelection();
        var edit = ViewModel.CurrentNote.ApplyEdit(MarkdownEditing.MapSelection(original, text, start, length));
        if (FindInSelectionBox.IsChecked == true) findRangeLength += text.Length - original.Length;
        ApplyText(edit.Text, edit.SelectionStart, edit.SelectionLength);
    }

    private void OnFindClose(object sender, RoutedEventArgs e)
    {
        FindBar.Visibility = Visibility.Collapsed;
        if (ViewModel.CurrentNote is not null)
        {
            ViewModel.CurrentNote.FindBarOpen = false;
        }

        ApplyHighlight();
        // The focused box has just been hidden: give the keyboard back to the text.
        FocusEditor();
    }

    private void OnFindKeyDown(object sender, KeyRoutedEventArgs e)
    {
        if (e.Key == VirtualKey.Enter)
        {
            if (ReferenceEquals(sender, ReplaceBox)) OnReplace(sender, e);
            else if (Microsoft.UI.Input.InputKeyboardSource.GetKeyStateForCurrentThread(VirtualKey.Shift)
                         .HasFlag(Windows.UI.Core.CoreVirtualKeyStates.Down)) FindPrevious();
            else FindNext();
            e.Handled = true;
        }
        else if (e.Key == VirtualKey.Escape)
        {
            OnFindClose(sender, e);
            e.Handled = true;
        }
    }
}
