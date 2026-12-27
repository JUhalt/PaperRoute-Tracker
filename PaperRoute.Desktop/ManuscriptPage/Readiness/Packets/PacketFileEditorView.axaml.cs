using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

namespace PaperRoute.Desktop.ManuscriptPage.Readiness.Packets;

// The packet file editor's view (PacketFileEditorView.axaml), its data
// context a PacketFileEditor. It has 1.0.x's window keys: Enter in a
// field keeps the file (Add File, Save Changes), Esc cancels it; the
// notes keep Enter for their own lines, a button keeps Enter for itself, and
// an open list keeps both. And it puts the keyboard where the editor asks,
// once laid out, also when the editor asked before this view was shown.
public partial class PacketFileEditorView : UserControl
{
    private PacketFileEditor? _editor;

    public PacketFileEditorView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null)
        {
            _editor.FocusRequested -= OnFocusRequested;
        }

        _editor = DataContext as PacketFileEditor;
        if (_editor is not null)
        {
            _editor.FocusRequested += OnFocusRequested;
            OnFocusRequested(_editor, EventArgs.Empty);
        }
    }

    protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
    {
        base.OnAttachedToVisualTree(e);
        if (_editor is not null)
        {
            OnFocusRequested(_editor, EventArgs.Empty);
        }
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (_editor is null || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Enter or Key.Escape) || e.Source is not Visual source)
        {
            return;
        }

        if (e.Key == Key.Enter && (source is Button || ReferenceEquals(source, PacketFileNotesBox) || PacketFileNotesBox.IsVisualAncestorOf(source)))
        {
            return;
        }

        System.Windows.Input.ICommand command = e.Key == Key.Enter ? _editor.SaveCommand : _editor.CancelCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        e.Handled = true;
    }

    // The editor asked for the keyboard: after layout, the control asked
    // for takes it, shown as the keyboard's, with the editor's buttons in
    // view too where the window has room for them; a button Save stopped at,
    // with the line that says why.
    private void OnFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(TakeFocus, DispatcherPriority.Background);

    private void TakeFocus()
    {
        if (_editor is null || !IsEffectivelyVisible || _editor.TakeFocusWanted() is not { } part)
        {
            return;
        }

        UpdateLayout();
        Control target = part switch
        {
            PacketFileEditorFocus.File => PacketFileBrowse.IsEffectivelyEnabled ? PacketFileBrowse : PacketFilePathBox,
            PacketFileEditorFocus.Save => PacketFileEditorSave.IsEffectivelyEnabled ? PacketFileEditorSave : PacketFileEditorCancel,
            _ => PacketFileRoleBox,
        };
        if (part == PacketFileEditorFocus.Save)
        {
            StoppedSave.Show(this, target, "PacketFileEditorUnfinished");
        }
        else if (target.IsEffectivelyVisible && target.IsEffectivelyEnabled)
        {
            PacketFileEditorSave.BringIntoView();
            UpdateLayout();
            target.BringIntoView();
            target.Focus(NavigationMethod.Tab);
        }
    }
}
