using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Deadlines.Reminders;
using PaperRoute.Desktop.Platform;
using PaperRoute.ViewModels.Deadlines;

namespace PaperRoute.Desktop.Deadlines;

// Where the keyboard goes as the add row, a reminder's editor or Mark
// Published opens and closes (#432, build 17, DEADLINEREMIND), as Postpone's
// date choices take it: into the editor's first field (the manuscript when
// adding, the due date when editing) or onto Mark Published as each opens;
// back to + Add Reminder as the add row closes, and to its row as a row's
// editor closes, when the keyboard was in it or nowhere. Review Match opens
// its page through the launcher of the window the page is in.
public partial class DeadlinesView
{
    private void AttachReminders(DeadlinesViewModel page)
    {
        page.AddOpened += OnAddOpened;
        page.AddClosed += OnAddClosed;
        page.RowPanelOpened += OnRowPanelOpened;
        page.RowPanelClosed += OnRowPanelClosed;
        GiveLauncher();
    }

    private void DetachReminders(DeadlinesViewModel page)
    {
        page.AddOpened -= OnAddOpened;
        page.AddClosed -= OnAddClosed;
        page.RowPanelOpened -= OnRowPanelOpened;
        page.RowPanelClosed -= OnRowPanelClosed;
    }

    // The browser opens from this window; a launcher a test gave is kept.
    private void GiveLauncher()
    {
        if (_page is { Platform: null } page && TopLevel.GetTopLevel(this) is { } topLevel)
        {
            page.Platform = new AvaloniaPlatformActions(topLevel);
        }
    }

    private void OnAddOpened(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                AddRow.UpdateLayout();
                AddEditor.FirstFocus.Focus(NavigationMethod.Tab);
                AddRow.BringIntoView();
            },
            DispatcherPriority.Loaded);

    private void OnAddClosed(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (KeyboardIsInOrNowhere(AddRow))
                {
                    AddReminder.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Loaded);

    private void OnRowPanelOpened(object? sender, DeadlineRowViewModel row) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                EntriesList.UpdateLayout();
                if (StopControl(row) is not DeadlineRowView view)
                {
                    return;
                }

                Control? first = row.IsEditing ? view.FindDescendantOfType<ReminderEditorView>()?.FirstFocus
                    : row.IsMarking ? view.FindDescendantOfType<MarkPublishedView>()?.FirstFocus
                    : null;
                if (first is not null)
                {
                    first.Focus(NavigationMethod.Tab);
                    first.BringIntoView();
                }
            },
            DispatcherPriority.Loaded);

    // The keyboard goes back to the row when it was in the list, or nowhere.
    private void OnRowPanelClosed(object? sender, DeadlineRowViewModel row) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                object? focused = FocusedElement();
                if (_page is not null && (focused is null || !IsAttached(focused) || KeyboardIsInList()))
                {
                    FocusStop(_page.Rows.FirstOrDefault(candidate => candidate.Key == row.Key) ?? _page.Current);
                }
            },
            DispatcherPriority.Loaded);

    private bool KeyboardIsInOrNowhere(Control part)
    {
        object? focused = FocusedElement();
        return focused is null || !IsAttached(focused) || (focused is Avalonia.Visual visual && part.IsVisualAncestorOf(visual));
    }
}
