using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Stage;

// The selected comment of Read Decision Letter's review (#422, build 7,
// ASSISTLETTERS). What it shows is bound to the ProposedComment; the code
// here selects the comment's words in the letter as sent and brings them into
// view in their own box, as 1.0.x did (ShowInLetter, DecisionLetterForm.vb:882),
// and leaves the page where it is.
//
// Enter and Esc in the boxes are the edit's (as ProposedRequirementView):
// Enter in the reviewer's box goes back to the row, in the comment's box it
// is a new line, and Esc takes back what was typed. Neither adds the comments
// or closes the panel; Esc with nothing to take back closes, as everywhere in
// the panel.
public partial class ProposedCommentView : UserControl
{
    // What the box had when the keyboard came to it.
    private string _before = string.Empty;

    public ProposedCommentView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Dispatcher.UIThread.Post(ShowInLetter);

        // The box's own scrolling has had the request by now.
        LetterSourceBox.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= !LetterSourceBox.IsKeyboardFocusWithin);
        foreach (TextBox box in (TextBox[])[LetterReviewerBox, LetterCommentBox])
        {
            box.GotFocus += (_, _) => _before = box.Text ?? string.Empty;
            box.KeyDown += OnEditKeyDown;
        }
    }

    protected override void OnLoaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ShowInLetter();
    }

    private void OnEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || sender is not TextBox box)
        {
            return;
        }

        if (e.Key == Key.Enter && !box.AcceptsReturn)
        {
            e.Handled = true;
            this.FindAncestorOfType<StagePanel>()?.KeyboardPlace?.Focus(NavigationMethod.Tab);
        }
        else if (e.Key == Key.Escape && (box.Text ?? string.Empty) != _before)
        {
            e.Handled = true;
            box.Text = _before;
        }
    }

    private void ShowInLetter()
    {
        if (DataContext is not ProposedComment comment || LetterSourceBox.Text != comment.Letter)
        {
            return;
        }

        int start = comment.SourceStart;
        int end = start + comment.SourceLength;
        LetterSourceBox.CaretIndex = end;
        LetterSourceBox.CaretIndex = start;
        LetterSourceBox.SelectionStart = start;
        LetterSourceBox.SelectionEnd = end;
    }
}
