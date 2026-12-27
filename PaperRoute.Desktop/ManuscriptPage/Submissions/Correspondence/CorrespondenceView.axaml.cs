using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Correspondence;

// The Correspondence & Files' view (CorrespondenceView.axaml), its data
// context the section's CorrespondenceList. Besides its bindings, a
// double-click on a row opens its file, as today's list did
// (SubmissionDetailsForm.vb:1664), or the editor for a row with no file;
// files dragged over the list show the copy cursor and, dropped, go to the
// list with their local paths (CorrespondenceDragEnter and
// CorrespondenceDragDrop, :2122-2200); and it puts the keyboard where the
// list asks, once laid out.
public partial class CorrespondenceView : UserControl
{
    private CorrespondenceList? _list;

    public CorrespondenceView()
    {
        InitializeComponent();
        CorrespondenceListBox.AddHandler(PointerPressedEvent, OnListPressed, RoutingStrategies.Tunnel);
        CorrespondenceDropArea.AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        CorrespondenceDropArea.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        CorrespondenceDropArea.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    // The local paths of the files a drag carries; one with no local path is
    // left out.
    public static IReadOnlyList<string> LocalPaths(IDataTransfer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return [.. (data.TryGetFiles() ?? []).Select(item => item.TryGetLocalPath()).OfType<string>().Where(path => path.Length > 0)];
    }

    // Files dropped on the list: the list asks today's question and adds them.
    public Task DropAsync(IDataTransfer data)
    {
        IReadOnlyList<string> paths = LocalPaths(data);
        return paths.Count > 0 && _list is { } list ? list.DropFilesAsync(paths) : Task.CompletedTask;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_list is not null)
        {
            _list.FocusRequested -= OnFocusRequested;
        }

        _list = DataContext as CorrespondenceList;
        if (_list is not null)
        {
            _list.FocusRequested += OnFocusRequested;
        }
    }

    // A double-click on a row: the second press of the left button, as the
    // other lists of the section take theirs.
    private void OnListPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 == 0
            && e.GetCurrentPoint(CorrespondenceListBox).Properties.IsLeftButtonPressed
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: CorrespondenceRow row }
            && _list is { } list
            && ReferenceEquals(list.SelectedRow, row))
        {
            e.Handled = list.Activate();
        }
    }

    // Files over the list: the copy cursor while the list can take them,
    // none for anything else (CorrespondenceDragEnter).
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) && _list?.AddCommand.CanExecute(null) == true
            ? DragDropEffects.Copy
            : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        _ = DropAsync(e.DataTransfer);
    }

    // The list asked for the keyboard: after layout, the control asked for
    // takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, CorrespondenceFocus part) =>
        Dispatcher.UIThread.Post(() => Focus(part), DispatcherPriority.Background);

    private void Focus(CorrespondenceFocus part)
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        Control? target = part == CorrespondenceFocus.List ? ListTarget() : null;
        target ??= AddCorrespondenceButton.IsEffectivelyEnabled ? AddCorrespondenceButton : null;
        target ??= ListTarget();
        target?.Focus(NavigationMethod.Tab);
    }

    // The selected row of the list; none selected, the Add button takes the
    // keyboard instead, as the list itself cannot.
    private Control? ListTarget()
    {
        if (!CorrespondenceListBox.IsEffectivelyVisible || !CorrespondenceListBox.IsEffectivelyEnabled || CorrespondenceListBox.ItemCount == 0)
        {
            return null;
        }

        return CorrespondenceListBox.SelectedItem is { } item && CorrespondenceListBox.ContainerFromItem(item) is Control container && container.IsEffectivelyVisible
            ? container
            : null;
    }
}
