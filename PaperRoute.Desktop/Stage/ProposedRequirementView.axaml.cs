using Avalonia.Controls;
using Avalonia.Threading;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Stage;

// The selected requirement of Read Author Instructions' review (#422, build
// 7, ASSISTBASE). What it shows is bound to the ProposedRequirement; the code
// here selects the requirement's words in the instructions as sent and
// brings them into view in their own box, as 1.0.x did (ShowInText,
// AuthorInstructionsForm.vb:845). The page itself stays where it is: a person
// going down the list is not taken to that box.
public partial class ProposedRequirementView : UserControl
{
    public ProposedRequirementView()
    {
        InitializeComponent();
        DataContextChanged += (_, _) => Dispatcher.UIThread.Post(ShowInText);

        // The box's own scrolling has had the request by now.
        SourceBox.AddHandler(RequestBringIntoViewEvent, (_, e) => e.Handled |= !SourceBox.IsKeyboardFocusWithin);
    }

    protected override void OnLoaded(Avalonia.Interactivity.RoutedEventArgs e)
    {
        base.OnLoaded(e);
        ShowInText();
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
