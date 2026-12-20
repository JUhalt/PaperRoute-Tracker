using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

namespace PaperRoute.Desktop.ManuscriptPage;

// The Overview section's view (OverviewView.axaml), its data context the
// section (ManuscriptSectionViews). When the revision deadline's decision
// editor closes, the keyboard goes back to its Set / Edit... (#427, build
// 12, DECISIONS).
public partial class OverviewView : UserControl
{
    private RevisionDeadlineEditing? _deadline;

    public OverviewView()
    {
        InitializeComponent();
    }

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_deadline is not null)
        {
            _deadline.ButtonFocusRequested -= OnButtonFocusRequested;
        }

        _deadline = (DataContext as OverviewSection)?.RevisionDeadline;
        if (_deadline is not null)
        {
            _deadline.ButtonFocusRequested += OnButtonFocusRequested;
        }
    }

    private void OnButtonFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(
            () =>
            {
                if (RevisionDeadlineButton.IsEffectivelyVisible)
                {
                    RevisionDeadlineButton.Focus(NavigationMethod.Tab);
                }
            },
            DispatcherPriority.Background);
}
