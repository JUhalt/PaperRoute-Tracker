using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.TagsLinks;

// The related link editor (LinkEditorView.axaml), its data context a
// LinkEditor. Besides its bindings it has today's dialog keys
// (ExternalLinkEditForm.vb's AcceptButton and CancelButton): Enter keeps the
// link (Done), Esc cancels. Enter in Notes keeps too, as in today's box,
// which takes several lines all the same: pasted, or with Ctrl+Enter (a box
// here that takes no Return would drop all but a pasted text's first line).
// Enter on a button is the button's own.
public partial class LinkEditorView : UserControl
{
    public LinkEditorView()
    {
        InitializeComponent();
        AddHandler(KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: false);
    }

    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        if (DataContext is not LinkEditor editor || e.KeyModifiers != KeyModifiers.None || e.Key is not (Key.Enter or Key.Escape) || e.Source is not Visual source)
        {
            return;
        }

        if (e.Key == Key.Enter && IsButton(source))
        {
            return;
        }

        System.Windows.Input.ICommand command = e.Key == Key.Enter ? editor.DoneCommand : editor.CancelCommand;
        if (command.CanExecute(null))
        {
            command.Execute(null);
        }

        e.Handled = true;
    }

    private bool IsButton(Visual source)
    {
        for (Visual? at = source; at is not null && !ReferenceEquals(at, this); at = at.GetVisualParent())
        {
            if (at is Button)
            {
                return true;
            }
        }

        return false;
    }
}
