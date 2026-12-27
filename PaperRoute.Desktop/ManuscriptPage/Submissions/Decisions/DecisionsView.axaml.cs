using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Decisions;

// The Editorial History's view (DecisionsView.axaml), its data context the
// section's DecisionsList. Besides its bindings, a double-click on a row
// edits it, as today's list did (SubmissionDetailsForm.vb:1070), and it puts
// the keyboard where the list asks, once laid out.
public partial class DecisionsView : UserControl
{
    private readonly AssistantKeyboard _letterKeyboard;
    private DecisionsList? _decisions;

    public DecisionsView()
    {
        InitializeComponent();
        _letterKeyboard = new AssistantKeyboard(this, LetterPanel, ReadLetterButton);
        DecisionList.AddHandler(PointerPressedEvent, OnListPressed, RoutingStrategies.Tunnel);
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_decisions is not null)
        {
            _decisions.FocusRequested -= OnFocusRequested;
        }

        _decisions = DataContext as DecisionsList;
        if (_decisions is not null)
        {
            _decisions.FocusRequested += OnFocusRequested;
        }

        _letterKeyboard.Follow(_decisions?.Letter);
    }

    // A double-click on a row edits it: the second press of the left
    // button, not the toolkit's double-tap gesture, which comes even when
    // the library's wait has held the presses (design W-2), as the
    // Library's double-click does.
    private void OnListPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 == 0
            && e.GetCurrentPoint(DecisionList).Properties.IsLeftButtonPressed
            && (e.Source as Visual)?.FindAncestorOfType<ListBoxItem>(includeSelf: true) is { DataContext: DecisionRow row }
            && _decisions is { } decisions
            && ReferenceEquals(decisions.SelectedRow, row)
            && decisions.EditCommand.CanExecute(null))
        {
            e.Handled = true;
            decisions.EditCommand.Execute(null);
        }
    }

    // The list asked for the keyboard: after layout, the control asked for
    // takes it, shown as the keyboard's.
    private void OnFocusRequested(object? sender, DecisionsFocus part) =>
        Dispatcher.UIThread.Post(() => Focus(part), DispatcherPriority.Background);

    private void Focus(DecisionsFocus part)
    {
        if (!IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        Control? target = part == DecisionsFocus.List ? ListTarget() : null;
        target ??= AddDecisionButton.IsEffectivelyEnabled ? AddDecisionButton : null;
        target?.Focus(NavigationMethod.Tab);
    }

    // The selected row of the list; none selected, the Add button takes the
    // keyboard instead, as the list itself cannot.
    private Control? ListTarget()
    {
        if (!DecisionList.IsEffectivelyVisible || !DecisionList.IsEffectivelyEnabled || DecisionList.ItemCount == 0)
        {
            return null;
        }

        return DecisionList.SelectedItem is { } item && DecisionList.ContainerFromItem(item) is Control container && container.IsEffectivelyVisible
            ? container
            : null;
    }
}
