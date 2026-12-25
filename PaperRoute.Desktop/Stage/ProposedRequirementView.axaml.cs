using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Stage;

// The selected requirement of Read Author Instructions' review (#422, build
// 7, ASSISTBASE). What it shows is bound to the ProposedRequirement; the code
// here selects the requirement's words in the instructions as sent and
// brings them into view in their own box, as 1.0.x did (ShowInText,
// AuthorInstructionsForm.vb:845). The page itself stays where it is: a person
// going down the list is not taken to that box.
//
// In the two boxes Enter and Esc are the edit's, as they were in the grid's
// cells: Enter keeps what was typed and goes back to the row, which is read
// with its new words, and Esc takes back what was typed. Neither adds the
// requirements or closes the panel, which would end a review half done; Esc
// in a box with nothing to take back closes, as everywhere in the panel.
public partial class ProposedRequirementView : UserControl
{
    // What the box had when the keyboard came to it.
    private string _before = string.Empty;

    public ProposedRequirementView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Dispatcher.UIThread.Post(ShowInText);

        // The box's own scrolling has had the request by now.
        SourceBox.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= !SourceBox.IsKeyboardFocusWithin);
        foreach (TextBox box in (TextBox[])[RequirementBox, CategoryBox])
        {
            box.GotFocus += (_, _) => _before = box.Text ?? string.Empty;
            box.KeyDown += OnEditKeyDown;
        }
    }

    protected override void OnLoaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ShowInText();
    }

    private void OnEditKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Handled || e.KeyModifiers != KeyModifiers.None || sender is not TextBox box)
        {
            return;
        }

        if (e.Key == Key.Enter)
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

    private void ShowInText()
    {
        if (DataContext is not ProposedRequirement requirement || SourceBox.Text != requirement.Source)
        {
            return;
        }

        int start = requirement.SourceStart;
        int end = start + requirement.SourceLength;
        SourceBox.CaretIndex = end;
        SourceBox.CaretIndex = start;
        SourceBox.SelectionStart = start;
        SourceBox.SelectionEnd = end;
    }
}
