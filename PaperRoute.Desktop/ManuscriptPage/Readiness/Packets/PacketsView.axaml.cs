using System.ComponentModel;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform.Storage;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.Desktop.ManuscriptPage.Readiness.Packets;

// The packets' view (PacketsView.axaml), its data context the section's
// PacketsList. Besides its bindings: a double-click on a packet or a file
// edits it, as in 1.0.x's vault; files dragged over the file list show the
// copy cursor and, dropped, go to the list with their local paths; and the
// keyboard goes where the list asks, once laid out, also when the list asked
// before this view was shown (from the Versions or the Submissions section).
// A line that says why a step did nothing is scrolled into view.
public partial class PacketsView : UserControl
{
    private PacketsList? _list;

    public PacketsView()
    {
        InitializeComponent();
        PacketListBox.AddHandler(PointerPressedEvent, OnPacketPressed, RoutingStrategies.Tunnel);
        PacketFileListBox.AddHandler(PointerPressedEvent, OnFilePressed, RoutingStrategies.Tunnel);
        PacketFileDropArea.AddHandler(DragDrop.DragEnterEvent, OnDragOver);
        PacketFileDropArea.AddHandler(DragDrop.DragOverEvent, OnDragOver);
        PacketFileDropArea.AddHandler(DragDrop.DropEvent, OnDrop);
    }

    // The files a drop carries go to the list, which asks how to keep them;
    // one with no local path is left out.
    public Task DropAsync(IDataTransfer data)
    {
        ArgumentNullException.ThrowIfNull(data);
        List<string> paths = [.. (data.TryGetFiles() ?? []).Select(item => item.TryGetLocalPath()).OfType<string>().Where(path => path.Length > 0)];
        return paths.Count > 0 && _list is { } list ? list.DropFilesAsync(paths) : Task.CompletedTask;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_list is not null)
        {
            _list.FocusRequested -= OnFocusRequested;
            _list.PropertyChanged -= OnListChanged;
        }

        _list = DataContext as PacketsList;
        if (_list is not null)
        {
            _list.FocusRequested += OnFocusRequested;
            _list.PropertyChanged += OnListChanged;
            OnFocusRequested(_list, EventArgs.Empty);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_list is not null)
        {
            OnFocusRequested(_list, EventArgs.Empty);
        }
    }

    private void OnPacketPressed(object? sender, PointerPressedEventArgs e)
    {
        if (_list is { } list && IsSecondPress(e, PacketListBox, list.SelectedRow))
        {
            e.Handled = Run(list.EditPacketCommand);
        }
    }

    private void OnFilePressed(object? sender, PointerPressedEventArgs e)
    {
        if (_list is { } list && IsSecondPress(e, PacketFileListBox, list.SelectedFile))
        {
            e.Handled = Run(list.EditFileCommand);
        }
    }

    // The second press of a double-click with the left button on the
    // selected row, as the page's other lists take theirs.
    private static bool IsSecondPress(PointerPressedEventArgs e, ListBox box, PacketRow? selected) =>
        e.ClickCount % 2 == 0
        && e.GetCurrentPoint(box).Properties.IsLeftButtonPressed
        && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: PacketRow row }
        && ReferenceEquals(selected, row);

    // Files over the list: the copy cursor while the list can take them,
    // none for anything else.
    private void OnDragOver(object? sender, DragEventArgs e)
    {
        e.DragEffects = e.DataTransfer.Contains(DataFormat.File) && _list?.CanDrop == true ? DragDropEffects.Copy : DragDropEffects.None;
        e.Handled = true;
    }

    private void OnDrop(object? sender, DragEventArgs e)
    {
        e.Handled = true;
        _ = DropAsync(e.DataTransfer);
    }

    // The packets' line, or the files', says something else.
    private void OnListChanged(object? sender, PropertyChangedEventArgs e)
    {
        TextBlock? line = e.PropertyName switch
        {
            nameof(PacketsList.Message) => PacketsMessage,
            nameof(PacketsList.FileMessage) => PacketFilesMessage,
            _ => null,
        };
        if (line is not null)
        {
            Dispatcher.UIThread.Post(() => ShowLine(line), DispatcherPriority.Background);
        }
    }

    private void ShowLine(TextBlock line)
    {
        if (line.IsEffectivelyVisible)
        {
            UpdateLayout();
            line.BringIntoView();
        }
    }

    // The list asked for the keyboard: after layout, the control asked for
    // takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(TakeFocus, DispatcherPriority.Background);

    private void TakeFocus()
    {
        if (_list is null || !IsEffectivelyVisible || _list.TakeFocusWanted() is not { } part)
        {
            return;
        }

        UpdateLayout();
        if (part is PacketsFocus.Check or PacketsFocus.Record && IsKeyboardElsewhere())
        {
            // The person went on while the files were read.
            return;
        }

        Control? target = part switch
        {
            PacketsFocus.List => RowOf(PacketListBox),
            PacketsFocus.Files => RowOf(PacketFileListBox),
            PacketsFocus.AddFile => Usable(AddPacketFileButton),
            PacketsFocus.Delete => Usable(DeletePacketButton),
            PacketsFocus.Remove => Usable(RemovePacketFileButton),
            PacketsFocus.Stop => Usable(StopCheckingButton),
            PacketsFocus.Check => Usable(CheckFilesButton),
            PacketsFocus.Record => Usable(RecordFingerprintButton),
            PacketsFocus.Export => Usable(ExportPacketButton),
            _ => Usable(NewPacketButton),
        };
        target ??= RowOf(PacketListBox) ?? Usable(NewPacketButton);
        target?.BringIntoView();
        target?.Focus(NavigationMethod.Tab);
    }

    // Something else that is shown and on has the keyboard, not the Stop
    // button that goes when the files are read.
    private bool IsKeyboardElsewhere() =>
        TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } focused
        && focused is not TopLevel
        && !PacketIntegrityButtons.IsVisualAncestorOf(focused);

    private static Control? Usable(Control control) => control.IsEffectivelyVisible && control.IsEffectivelyEnabled ? control : null;

    // The selected row of the list, else the list itself; none for an empty one.
    private static Control? RowOf(ListBox box)
    {
        if (Usable(box) is null || box.ItemCount == 0)
        {
            return null;
        }

        return box.SelectedItem is { } item && box.ContainerFromItem(item) is Control container && container.IsEffectivelyVisible ? container : box;
    }

    // A command run by the pointer: only while it can, as its button runs it.
    private static bool Run(System.Windows.Input.ICommand command)
    {
        if (!command.CanExecute(null))
        {
            return false;
        }

        command.Execute(null);
        return true;
    }
}
