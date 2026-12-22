using System.Globalization;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Correspondence;

// The correspondence editor's view (CorrespondenceEditorView.axaml), its
// data context a CorrespondenceEditor. Besides its bindings it has today's
// window keys: Enter in a one-line field keeps the item (Add Item, Save
// Changes), Esc cancels it; the notes box keeps Enter for its own lines, a
// button keeps Enter for itself, and an open list or calendar keeps both.
// It tells the editor while the date box holds typed text it has not taken
// yet. And it puts the keyboard where the editor asks, once laid out, also
// when the editor asked before this view was shown.
public partial class CorrespondenceEditorView : UserControl
{
    private CorrespondenceEditor? _editor;

    public CorrespondenceEditorView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
        CorrespondenceDateBox.PropertyChanged += OnDateBoxChanged;
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null)
        {
            _editor.FocusRequested -= OnFocusRequested;
        }

        _editor = DataContext as CorrespondenceEditor;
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

        if (e.Key == Key.Enter && (Within(source, CorrespondenceNotesBox) || source is Button))
        {
            return;
        }

        Run(e.Key == Key.Enter ? _editor.SaveCommand : _editor.CancelCommand);
        e.Handled = true;
    }

    // The date box takes typed text as its date only when the keyboard leaves
    // it, or on Enter. Until then the editor knows that something is typed.
    private void OnDateBoxChanged(object? sender, AvaloniaPropertyChangedEventArgs e)
    {
        if (_editor is null
            || (e.Property != CalendarDatePicker.TextProperty
                && e.Property != CalendarDatePicker.SelectedDateProperty
                && e.Property != IsKeyboardFocusWithinProperty))
        {
            return;
        }

        bool taken = DateTime.TryParse(CorrespondenceDateBox.Text, CultureInfo.CurrentCulture, DateTimeStyles.None, out DateTime typed)
            && typed.Date == CorrespondenceDateBox.SelectedDate?.Date;
        _editor.HasTypedDate = CorrespondenceDateBox.IsKeyboardFocusWithin && !taken;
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
        Control target = part switch
        {
            CorrespondenceEditorFocus.Title => CorrespondenceTitleBox,
            CorrespondenceEditorFocus.File => CorrespondenceBrowse.IsEffectivelyEnabled ? CorrespondenceBrowse : CorrespondenceFileBox,
            CorrespondenceEditorFocus.Source => CorrespondenceSourceBox,
            CorrespondenceEditorFocus.Save => CorrespondenceSave.IsEffectivelyEnabled ? CorrespondenceSave : CorrespondenceCancel,
            _ => CorrespondenceTypeBox,
        };
        if (target.IsEffectivelyVisible && target.IsEffectivelyEnabled)
        {
            StoppedSave.Show(this, target, part switch
            {
                CorrespondenceEditorFocus.Title => "CorrespondenceTitleProblem",
                CorrespondenceEditorFocus.File => "CorrespondenceFileProblem",
                CorrespondenceEditorFocus.Source => "CorrespondenceSourceProblem",
                _ => "CorrespondenceUnfinished",
            });
        }
    }

    // The source is at or under the control given, inside this view.
    private bool Within(Visual source, Control control)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (ReferenceEquals(at, control))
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
