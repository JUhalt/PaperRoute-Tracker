using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.ManuscriptPage.Submissions.Assistant;
using PaperRoute.Desktop.Shared;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Responses;

// The reviewer comment editor's view (ResponseEditorView.axaml), its data
// context a ResponseEditor. Besides its bindings it has today's window keys:
// Enter in a one-line field keeps the comment (Save Comment), Esc cancels
// it; the boxes of several lines keep Enter for their own lines, and an open
// list keeps both for itself. And it puts the keyboard where the editor
// asks, once laid out, also when the editor asked before this view was shown.
public partial class ResponseEditorView : UserControl
{
    // The boxes of several lines, which keep Enter.
    private static readonly HashSet<string> s_manyLines = new(StringComparer.Ordinal)
    {
        "ResponseCommentBox",
        "ResponseActionBox",
        "ResponseDraftBox",
        "ResponseLocationBox",
        "ResponseNotesBox",
    };

    private readonly AssistantKeyboard _startingPointKeyboard;
    private ResponseEditor? _editor;

    public ResponseEditorView()
    {
        InitializeComponent();
        _startingPointKeyboard = new AssistantKeyboard(this, StartingPointPanel, SuggestButton);
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Bubble, handledEventsToo: false);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_editor is not null)
        {
            _editor.FocusRequested -= OnFocusRequested;
        }

        _editor = DataContext as ResponseEditor;
        _startingPointKeyboard.Follow(_editor?.StartingPoint);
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

        // Suggest a Starting Point's panel has its own keys (#422): none of
        // them saves or cancels the comment around it.
        if (StartingPointPanel.IsVisualAncestorOf(source))
        {
            return;
        }

        if (e.Key == Key.Enter && (WithinManyLines(source) || source is Button))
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
        string name = part switch
        {
            ResponseEditorFocus.Round => "ResponseRoundBox",
            ResponseEditorFocus.Reviewer => "ResponseReviewerBox",
            ResponseEditorFocus.Comment => "ResponseCommentBox",
            ResponseEditorFocus.Response => "ResponseDraftBox",
            ResponseEditorFocus.Save => "ResponseSave",
            _ => "ResponseDecisionBox",
        };
        StoppedSave.Show(this, Named(name), part switch
        {
            ResponseEditorFocus.Round => "ResponseRoundProblem",
            ResponseEditorFocus.Reviewer => "ResponseReviewerProblem",
            ResponseEditorFocus.Comment => "ResponseCommentProblem",
            ResponseEditorFocus.Save => "ResponseUnfinished",
            ResponseEditorFocus.Response => "ResponseOriginLine",
            _ => "ResponseDecisionProblem",
        });
        if (part == ResponseEditorFocus.Response)
        {
            ResponseDraftBox.CaretIndex = _editor.ResponseCaret;
        }
    }

    // The visible, enabled control of that name in this view.
    private Control? Named(string name) =>
        this.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible && control.IsEffectivelyEnabled);

    // The source is at or under a box of several lines, inside this view.
    private bool WithinManyLines(Visual source)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Control { Name: { } found } && s_manyLines.Contains(found))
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
