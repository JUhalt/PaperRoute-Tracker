using System.Diagnostics;
using System.Runtime.CompilerServices;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;

namespace PaperRoute.Desktop.Shell;

// The keyboard stays where the person works while VoiceOver is on (#436, #629).
// When something of a page comes or goes, Avalonia 12.1.6 tells macOS of every
// control beside it in no order, and VoiceOver goes to the first it is given
// and takes the keyboard with it. Heard on 2026-12-26: after the first letter of
// a change, as the Unsaved changes bar came, the keyboard was on Back, where the
// next Space leaves the page; after a save it was on another button; and an
// arrow key along the tabs of Settings came back to the first.
//
// So a move a screen reader makes right after a key, after the app's own move
// of the keyboard or after a page says it changed (Changed) is taken back, once.
// A second move, or a later one, is the person's own (VoiceOver's own keys) and
// stays; so does any move while Control and Option are held, VoiceOver's own
// keys, and any move away from a button: from Discard to Save, the keyboard put
// back on Discard would throw the changes away with the next Space. A check box
// or a choice, which Avalonia also makes from its button, is no such button: a
// move from it to a button is taken back, for the keyboard went from
// Corresponding author to Back with the page's first change (2026-12-27). A move
// from it to anything else, the next box of a list too, stays.
// On macOS only: no other system's reader moves the keyboard so.
//
// One for each window, as KeyboardReturn is.
public sealed class ReaderKeyboard
{
    private static readonly ConditionalWeakTable<TopLevel, ReaderKeyboard> s_windows = [];

    private readonly TopLevel _window;
    private InputElement? _own;
    private bool _ownShown;
    private long? _since;
    private bool _givesBack;

    private ReaderKeyboard(TopLevel window)
    {
        _window = window;
        window.AddHandler(InputElement.GotFocusEvent, OnGotFocus, RoutingStrategies.Bubble, handledEventsToo: true);
        window.AddHandler(InputElement.KeyDownEvent, OnKeyDown, RoutingStrategies.Tunnel, handledEventsToo: true);
    }

    // How long after a key or a change such a move is still taken back; a test
    // gives its own, on every system.
    public TimeSpan Within { get; set; } = OperatingSystem.IsMacOS() ? TimeSpan.FromSeconds(1.5) : TimeSpan.Zero;

    public static ReaderKeyboard Of(TopLevel window)
    {
        ArgumentNullException.ThrowIfNull(window);
        return s_windows.GetValue(window, static made => new ReaderKeyboard(made));
    }

    // Something of the page came or went that no key of this moment caused: the
    // Unsaved changes bar after a slow save.
    public void Changed() => _since = Environment.TickCount64;

    // A key may bring such a move, but not Shift, Control, Option or Command by
    // itself, and with Control and Option the move that follows is meant.
    private void OnKeyDown(object? sender, KeyEventArgs e)
    {
        KeyModifiers held = e.KeyModifiers | e.Key switch
        {
            Key.LeftCtrl or Key.RightCtrl => KeyModifiers.Control,
            Key.LeftAlt or Key.RightAlt => KeyModifiers.Alt,
            _ => KeyModifiers.None,
        };
        if (held.HasFlag(KeyModifiers.Control | KeyModifiers.Alt))
        {
            _since = null;
        }
        else if (e.Key is not (Key.LeftCtrl or Key.RightCtrl or Key.LeftAlt or Key.RightAlt
            or Key.LeftShift or Key.RightShift or Key.LWin or Key.RWin))
        {
            Changed();
        }
    }

    // A reader's move comes through the control's automation peer, whose
    // SetFocusCore gives it the keyboard; nothing in the event tells. The runtime
    // may take that small method into its caller after many calls, so the call
    // from macOS itself counts too.
    private static bool IsByAReader() =>
        new StackTrace(fNeedFileInfo: false).GetFrames().Any(frame =>
            frame.GetMethod() is { Name: "SetFocusCore" or "SetFocus", DeclaringType: { } type }
            && (typeof(AutomationPeer).IsAssignableFrom(type) || type.Namespace == "Avalonia.Native.Interop.Impl"));

    private void OnGotFocus(object? sender, FocusChangedEventArgs e)
    {
        if (Within <= TimeSpan.Zero || e.Source is not InputElement source || _givesBack)
        {
            return;
        }

        bool byAReader = e.NavigationMethod == NavigationMethod.Unspecified && IsByAReader();
        if (byAReader && _since is { } since && Environment.TickCount64 - since <= Within.TotalMilliseconds
            && _own is { IsEffectivelyVisible: true, IsEffectivelyEnabled: true } own
            && (own is not Button || (own is ToggleButton && source is Button and not ToggleButton))
            && !ReferenceEquals(own, source) && ReferenceEquals(TopLevel.GetTopLevel(own), _window))
        {
            _since = null;
            Dispatcher.UIThread.Post(() => GiveBack(own, source));
            return;
        }

        _own = source;
        _ownShown = e.NavigationMethod is NavigationMethod.Tab or NavigationMethod.Directional;
        if (!byAReader)
        {
            Changed();
        }
    }

    private void GiveBack(InputElement own, InputElement taken)
    {
        if (!taken.IsKeyboardFocusWithin || !own.IsEffectivelyVisible || !own.IsEffectivelyEnabled)
        {
            return;
        }

        _givesBack = true;
        try
        {
            KeyboardReturn.Give(own, _ownShown);
        }
        finally
        {
            _givesBack = false;
        }
    }
}
