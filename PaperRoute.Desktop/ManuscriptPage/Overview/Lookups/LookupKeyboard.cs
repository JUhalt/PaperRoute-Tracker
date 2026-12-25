using System.ComponentModel;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.ManuscriptPage.Overview.Lookups;

// The keyboard of one of the Overview's lookups (#422, build 7, FINDDOI;
// build 7's design, 6.7): into the panel when its button opens it, or is
// pressed again while it is open; and back to that button when the panel
// closes, whether it was applied, cancelled or left with Esc. A panel closed
// because another manuscript is shown, or because the other lookup opened,
// leaves the keyboard where it is.
internal sealed class LookupKeyboard
{
    private readonly Control _host;
    private readonly LookupPanel _panel;
    private readonly Button _opener;
    private readonly string _openerName;
    private readonly Func<OverviewLookups, StageViewModel?> _own;
    private OverviewLookups? _lookups;
    private StageViewModel? _open;

    public LookupKeyboard(Control host, LookupPanel panel, Button opener, string openerName, Func<OverviewLookups, StageViewModel?> own)
    {
        _host = host;
        _panel = panel;
        _opener = opener;
        _openerName = openerName;
        _own = own;
    }

    public void Follow(OverviewLookups? lookups)
    {
        if (ReferenceEquals(lookups, _lookups))
        {
            return;
        }

        if (_lookups is { Slot: { } before })
        {
            before.PropertyChanged -= OnSlotChanged;
            before.Closed -= OnClosed;
            _lookups.PanelFocusRequested -= OnPanelFocusRequested;
        }

        _lookups = lookups;
        _open = lookups is null ? null : _own(lookups);
        if (lookups is { Slot: { } slot })
        {
            slot.PropertyChanged += OnSlotChanged;
            slot.Closed += OnClosed;
            lookups.PanelFocusRequested += OnPanelFocusRequested;
        }
    }

    private void OnSlotChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(StageSlot.Panel) || _lookups is null)
        {
            return;
        }

        StageViewModel? now = _own(_lookups);
        bool opened = now is not null && !ReferenceEquals(now, _open);
        _open = now;
        if (opened)
        {
            Dispatcher.UIThread.Post(IntoThePanel);
        }
    }

    private void OnPanelFocusRequested(object? sender, EventArgs e)
    {
        if (_open is not null)
        {
            Dispatcher.UIThread.Post(IntoThePanel);
        }
    }

    private void IntoThePanel()
    {
        if (_open is null || !_host.IsEffectivelyVisible)
        {
            return;
        }

        _host.UpdateLayout();
        _panel.BringIntoView();
        _panel.Stage.TakeTheKeyboard();

        // Its lists reach their full height only once they are drawn: then
        // the panel is brought into view to its end, and in a window too low
        // for it the part with the keyboard is.
        Dispatcher.UIThread.Post(
            () =>
            {
                if (_open is not null && _host.IsEffectivelyVisible &&
                    TopLevel.GetTopLevel(_host)?.FocusManager?.GetFocusedElement() is Control focused && _panel.IsVisualAncestorOf(focused))
                {
                    _host.UpdateLayout();
                    _panel.BringIntoView();
                    _host.UpdateLayout();
                    focused.BringIntoView();
                }
            },
            DispatcherPriority.Background);
    }

    private void OnClosed(object? sender, StageSlotClosedEventArgs e)
    {
        if (e.OpenedBy != _openerName || _lookups is not { GivesTheKeyboardBack: true } lookups)
        {
            return;
        }

        Dispatcher.UIThread.Post(() =>
        {
            // The other lookup's panel took its place, and the keyboard.
            if (lookups.Slot is { IsOpen: false } && _host.IsEffectivelyVisible && _opener.IsEffectivelyVisible && _opener.IsEffectivelyEnabled)
            {
                _opener.BringIntoView();
                _opener.Focus(NavigationMethod.Tab);
            }
        });
    }
}
