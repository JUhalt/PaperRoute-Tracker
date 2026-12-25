using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Stage;
using PaperRoute.ViewModels.ManuscriptPage.Readiness.Letters;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.ManuscriptPage.Readiness.Letters;

// Draft Cover Letter... and its panel (CoverLetterView.axaml). The code here
// is the keyboard (build 7's design, 6.7), as the Overview's lookups have it
// (LookupKeyboard): into the panel when the button opens it, or is pressed
// again while it is open, or when the page's Save stopped on the letter; and
// back to the button when the panel closes, but not when it went because
// another manuscript is shown or the page was discarded.
public partial class CoverLetterView : UserControl
{
    private CoverLetterDrafting? _drafting;
    private StageViewModel? _open;

    public CoverLetterView()
    {
        InitializeComponent();
    }

    // The Stage panel, for the page's own keyboard place; null while none is open.
    public StagePanel? Stage => _drafting is { IsOpen: true } && CoverLetterPanel.IsEffectivelyVisible ? CoverLetterPanel : null;

    protected override void OnDataContextChanged(EventArgs e)
    {
        base.OnDataContextChanged(e);
        if (_drafting is not null)
        {
            _drafting.PropertyChanged -= OnDraftingChanged;
            _drafting.PanelFocusRequested -= OnPanelFocusRequested;
            if (_drafting.Slot is { } before)
            {
                before.Closed -= OnClosed;
            }
        }

        _drafting = DataContext as CoverLetterDrafting;
        _open = _drafting?.Panel;
        if (_drafting is not null)
        {
            _drafting.PropertyChanged += OnDraftingChanged;
            _drafting.PanelFocusRequested += OnPanelFocusRequested;
            if (_drafting.Slot is { } slot)
            {
                slot.Closed += OnClosed;
            }
        }
    }

    private void OnDraftingChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(CoverLetterDrafting.Panel) || ReferenceEquals(_drafting?.Panel, _open))
        {
            return;
        }

        _open = _drafting?.Panel;
        if (_open is not null)
        {
            Dispatcher.UIThread.Post(IntoThePanel);
        }
    }

    // After the section is shown, when Save brought the person here from another.
    private void OnPanelFocusRequested(object? sender, EventArgs e) =>
        Dispatcher.UIThread.Post(IntoThePanel, DispatcherPriority.Background);

    private void IntoThePanel()
    {
        if (_open is null || !IsEffectivelyVisible)
        {
            return;
        }

        UpdateLayout();
        CoverLetterPanel.BringIntoView();
        CoverLetterPanel.TakeTheKeyboard();

        // Its boxes reach their full height only once they are drawn: then
        // the panel is brought into view to its end, and in a window too low
        // for it the part with the keyboard is.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_open is not null && IsEffectivelyVisible &&
                    TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is Control focused && CoverLetterPanel.IsVisualAncestorOf(focused))
                {
                    UpdateLayout();
                    CoverLetterPanel.BringIntoView();
                    UpdateLayout();
                    focused.BringIntoView();
                }
            },
            DispatcherPriority.Background);
    }

    private void OnClosed(object? sender, StageSlotClosedEventArgs e)
    {
        if (_drafting is not { GivesTheKeyboardBack: true } drafting)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (!drafting.IsOpen && IsEffectivelyVisible && DraftCoverLetter is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true })
            {
                DraftCoverLetter.BringIntoView();
                DraftCoverLetter.Focus(NavigationMethod.Tab);
            }
        });
    }
}
