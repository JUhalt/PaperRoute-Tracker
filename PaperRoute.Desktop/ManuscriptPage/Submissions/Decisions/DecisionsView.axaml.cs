using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Decisions;

// The Editorial History's view (DecisionsView.axaml), its data context the
// section's DecisionsList. Besides its bindings, a double-click on a row
// edits it, as today's list did (SubmissionDetailsForm.vb:1070), and it puts
// the keyboard where the list asks, once laid out.
public partial class DecisionsView : UserControl
{
    private DecisionsList? _decisions;

    public DecisionsView()
    {
        InitializeComponent();
        DecisionList.AddHandler(DoubleTappedEvent, OnRowDoubleTapped, RoutingStrategies.Bubble);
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
    }

    private void OnRowDoubleTapped(object? sender, TappedEventArgs e)
    {
        if (_decisions is { SelectedRow: not null } decisions && e.Source is Control source && source.FindAncestorOfType<ListBoxItem>(includeSelf: true) is not null &&
            decisions.EditCommand.CanExecute(null))
        {
            decisions.EditCommand.Execute(null);
            e.Handled = true;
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

    // The selected row of the list, else the list itself.
    private Control? ListTarget()
    {
        if (!DecisionList.IsEffectivelyVisible || !DecisionList.IsEffectivelyEnabled || DecisionList.ItemCount == 0)
        {
            return null;
        }

        return DecisionList.SelectedItem is { } item && DecisionList.ContainerFromItem(item) is Control container && container.IsEffectivelyVisible
            ? container
            : DecisionList;
    }
}
