using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Decisions;

// The decision editor's view (DecisionEditorView.axaml), its data context a
// DecisionEditor. Besides its bindings it has today's dialog keys: Enter in
// a field keeps the decision (Add Decision, Save Changes, Record and Save),
// Esc cancels it; the notes box keeps Enter for its own lines, and an open
// list or calendar keeps both for itself. And it puts the keyboard where
// the editor asks, once laid out, also when the editor asked before this
// view was shown.
public partial class DecisionEditorView : UserControl
{
    private DecisionEditor? _editor;

    public DecisionEditorView()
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

        _editor = DataContext as DecisionEditor;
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

        if (e.Key == Key.Enter && (Within(source, "DecisionNotesBox") || source is Button))
        {
            return;
        }

        Run(e.Key == Key.Enter ? _editor.SaveCommand : _editor.CancelCommand);
        e.Handled = true;
    }

    // The editor asked for the keyboard: after layout, the control asked
    // for takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(TakeFocus, DispatcherPriority.Background);

    private void TakeFocus()
    {
        if (_editor is null || !IsEffectivelyVisible)
        {
            return;
        }

        if (_editor.TakeFocusWanted() is not { } part)
        {
            return;
        }

        UpdateLayout();
        Control? target = part == DecisionEditorFocus.Save ? Named("DecisionSave") : Named("DecisionBox");
        StoppedSave.Show(this, target, "DecisionUnfinished");
    }

    // The visible, enabled control of that name in this view.
    private Control? Named(string name) =>
        this.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible && control.IsEffectivelyEnabled);

    // The source is at or under a control of that name, inside this view.
    private bool Within(Visual source, string name)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Control { Name: { } found } && found == name)
            {
                return true;
            }
        }

        return false;
    }

    // A command run by a key: only while it can, as its button runs it.
    private static void Run(System.Windows.Input.ICommand command)
    {
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }
    }
}
