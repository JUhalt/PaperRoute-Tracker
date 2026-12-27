using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Assistant;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.ManuscriptPage.Submissions.Assistant;

// The keyboard of one of the Submissions section's assistant panels (#422,
// build 7, ASSISTLETTERS), as the Overview's lookups have it (LookupKeyboard):
// into the panel when its button opens it, is pressed again, or a step it
// waited for comes back to it; and back to that button when the panel closes,
// unless its result took the keyboard, or it went with its submission.
internal sealed class AssistantKeyboard(Control host, AssistantPanel panel, Button opener)
{
    private AssistantPlace? _place;
    private StageViewModel? _open;

    public void Follow(AssistantPlace? place)
    {
        if (ReferenceEquals(place, _place))
        {
            return;
        }

        if (_place is { } before)
        {
            before.PropertyChanged -= OnPlaceChanged;
            before.PanelFocusRequested -= OnPanelFocusRequested;
            if (before.Slot is { } slot)
            {
                slot.Closed -= OnClosed;
            }
        }

        _place = place;
        _open = place?.Panel;
        if (place is not null)
        {
            place.PropertyChanged += OnPlaceChanged;
            place.PanelFocusRequested += OnPanelFocusRequested;
            if (place.Slot is { } slot)
            {
                slot.Closed += OnClosed;
            }
        }
    }

    private void OnPlaceChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(AssistantPlace.Panel) || ReferenceEquals(_place?.Panel, _open))
        {
            return;
        }

        _open = _place?.Panel;
        if (_open is not null)
        {
            Dispatcher.UIThread.Post(IntoThePanel);
        }
    }

    private void OnPanelFocusRequested(object? sender, EventArgs e) => Dispatcher.UIThread.Post(IntoThePanel);

    private void IntoThePanel()
    {
        if (_open is null || !host.IsEffectivelyVisible)
        {
            return;
        }

        host.UpdateLayout();
        if (!panel.IsEffectivelyVisible)
        {
            return;
        }

        panel.BringIntoView();
        panel.Stage.TakeTheKeyboard();

        // Its lists reach their full height only once they are drawn: then
        // the panel is brought into view to its end, and in a window too low
        // for it the part with the keyboard is.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_open is not null && host.IsEffectivelyVisible &&
                    TopLevel.GetTopLevel(host)?.FocusManager?.GetFocusedElement() is Control focused && panel.IsVisualAncestorOf(focused))
                {
                    host.UpdateLayout();
                    panel.BringIntoView();
                    host.UpdateLayout();
                    focused.BringIntoView();
                }
            },
            DispatcherPriority.Background);
    }

    private void OnClosed(object? sender, StageSlotClosedEventArgs e)
    {
        if (_place is not { GivesTheKeyboardBack: true } place)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            if (!place.IsOpen && host.IsEffectivelyVisible && opener.IsEffectivelyVisible && opener.IsEffectivelyEnabled)
            {
                opener.BringIntoView();
                opener.Focus(NavigationMethod.Tab);
            }
        });
    }
}
