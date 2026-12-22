using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.Shortlist;

// The shortlist's candidate editor (CandidateEditorView.axaml), its data
// context a CandidateEditor. Besides its bindings it has today's dialog keys
// (JournalCandidateForm.vb's AcceptButton and CancelButton): Enter keeps the
// journal (Add, or OK), Esc cancels. Enter in Why this journal keeps too, as
// in today's box, which takes several lines all the same: pasted, or with
// Ctrl+Enter (a box here that takes no Return would drop all but a pasted
// text's first line). An open suggestion or status list keeps both keys for
// itself.
public partial class CandidateEditorView : UserControl
{
    public CandidateEditorView()
    {
        InitializeComponent();
        // Before the boxes: the suggestion box takes Esc for itself even with
        // its list closed. An open list keeps both keys (OnKeyDown).
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: false);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not CandidateEditor editor || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Enter or Key.Escape) || e.Source is not Visual source)
        {
            return;
        }

        if (CandidateJournalBox.IsDropDownOpen || CandidateStatusBox.IsDropDownOpen)
        {
            return;
        }

        if (e.Key == Key.Enter && IsButton(source))
        {
            return;
        }

        System.Windows.Input.ICommand command = e.Key == Key.Enter ? editor.OkCommand : editor.CancelCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        e.Handled = true;
    }

    // The source is a button of this view (its own Enter runs it). A
    // question's check box is not one: Enter on it keeps the journal, as in
    // today's window, and Space ticks it.
    private bool IsButton(Visual source)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Button and not ToggleButton)
            {
                return true;
            }
        }

        return false;
    }
}
