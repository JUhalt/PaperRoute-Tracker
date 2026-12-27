using System.Diagnostics;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Threading;
using Avalonia.VisualTree;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels.Notices;

namespace PaperRoute.Desktop;

// Makes Orca follow the app on Linux (#442). Without it a stock Orca is silent:
// Avalonia 12.1.6 gives the application no parent, so Orca takes it for unknown
// and drops its events (AvaloniaUI/Avalonia issue 22697), and it reports neither
// the first activation of a window nor a move of the keyboard to a control
// nobody has read yet (issue 23188). Its AT-SPI also has no live regions, so a
// line marked as live said nothing. This gives the application its parent,
// reports the first activation, gives the control the keyboard moves to its
// place on the accessibility bus just before the library looks for it, says
// that control again when its window becomes active, and announces each change
// of a live line, the window's voice among them (Shared/WindowVoice.cs), and
// each item of a menu or an opened list.
//
// It works only while Avalonia's AT-SPI server runs, and does nothing for a
// move or a line unless a screen reader listens. If a part of the library is
// not as expected, or anything goes wrong, it stops and the app goes on as it
// would without it. Once Avalonia has mended both issues, only the live lines
// still need it, until Avalonia has live regions on Linux.
//
// Where the accessibility bus could not be reached as the app started, Avalonia
// ends its server when the reader is turned off and makes another when it is
// turned on again. A window that was open already is then as silent as Avalonia
// alone leaves it, at least until the next window opens.
public sealed class AtSpiFollower
{
    private static bool s_registered;
    private static bool s_stopped;
    private static AvaloniaAtSpi? s_atSpi;
    private static AtSpiFollower? s_current;

    private readonly AvaloniaAtSpi _atSpi;
    private readonly object _server;
    private readonly Func<bool> _isListenedTo;
    private readonly HashSet<Control> _changed = [];
    private readonly UiThreadDebouncer _status = new(Dispatcher.UIThread);
    private bool _isKnown;
    private bool _isStarted;

    public AtSpiFollower(AvaloniaAtSpi atSpi, object server)
    {
        ArgumentNullException.ThrowIfNull(atSpi);
        _atSpi = atSpi;
        _server = server;
        _isListenedTo = atSpi.Listening(server);
    }

    // Once for the process, on Linux only: class handlers outlive the application.
    public static void Register()
    {
        if (s_registered || !OperatingSystem.IsLinux())
        {
            return;
        }

        s_registered = true;

        // The keyboard's move is raised here before Avalonia's keyboard device
        // reports it to the library's window (KeyboardDevice.SetFocusedElement).
        // A move in a menu goes on to the window under it, which is not the
        // control's own.
        InputElement.GotFocusEvent.AddClassHandler<TopLevel>(
            (window, e) => Safely(
                e.Source is Control source && TopLevel.GetTopLevel(source) == window ? source : null,
                static (follower, control) => follower.KeyboardWentTo(control)),
            RoutingStrategies.Bubble,
            handledEventsToo: true);
        WindowBase.IsActiveProperty.Changed.AddClassHandler<Window>(
            (window, _) => Safely(window, static (follower, changed) => Watch(follower.WindowActivatedAsync((Window)changed))));
        FollowLines(LineChanged);
    }

    // The changes a live line is said for; the tests end theirs again.
    public static IReadOnlyList<IDisposable> FollowLines(Action<Control> changed) =>
    [
        TextBlock.TextProperty.Changed.AddClassHandler<TextBlock>((line, _) => changed(line)),
        AutomationProperties.NameProperty.Changed.AddClassHandler<Control>((line, _) => changed(line)),
        Visual.IsVisibleProperty.Changed.AddClassHandler<Control>((line, _) => changed(line)),
    ];

    // Called as the peer of a window is made. On Linux only the AT-SPI server
    // asks for one, just before it takes the window in and, with the first,
    // tells the desktop of the application: so the parent is there in time.
    public static void WindowRead(Window window, AutomationPeer peer)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (!s_registered || s_stopped)
        {
            return;
        }

        try
        {
            s_atSpi ??= AvaloniaAtSpi.Find(out _);
            if (s_atSpi is null)
            {
                s_stopped = true;
                return;
            }

            if (s_atSpi.RunningServer() is not { } server)
            {
                return;
            }

            if (!ReferenceEquals(s_current?._server, server))
            {
                s_current = new AtSpiFollower(s_atSpi, server);
                Watch(s_current.GiveApplicationItsParentAsync());
            }

            if (!s_current._isKnown)
            {
                Watch(s_current.ReportFirstActivationAsync(window, peer));
            }
        }
        catch (Exception exception)
        {
            Stop(exception);
        }
    }

    public Task GiveApplicationItsParentAsync() => _atSpi.GiveApplicationItsParentAsync(_server);

    // The window became active before the desktop knew of it, so the library
    // said nothing: once the desktop knows, the window and what is in it are
    // said. A window that becomes active later is reported by the library.
    public async Task ReportFirstActivationAsync(Window window, AutomationPeer peer)
    {
        ArgumentNullException.ThrowIfNull(window);
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        if (_atSpi.Embedding(_server) is { } embedding)
        {
            await embedding;
        }

        if (!_atSpi.IsEmbedded(_server))
        {
            return;
        }

        _isKnown = true;
        if (window.IsActive && _atSpi.NodeOf(_server, peer) is { } node)
        {
            _atSpi.SayActivated(_server, node);
            SayInside(window);
        }
    }

    // A dialog gives a control the keyboard as it opens, before it is active,
    // and Orca hears a control only in an active window. So the control is
    // said once the library has said the window; Orca says nothing twice.
    public async Task WindowActivatedAsync(Window window)
    {
        ArgumentNullException.ThrowIfNull(window);
        await Dispatcher.UIThread.InvokeAsync(static () => { }, DispatcherPriority.Background);
        if (_isKnown && window.IsActive)
        {
            SayInside(window);
        }
    }

    // The control with the keyboard, and as the app starts the lines that say
    // something already, such as how many manuscripts were loaded. The voice's
    // words are of a change that is over, and a line may say them too.
    private void SayInside(Window window)
    {
        if (window.FocusManager?.GetFocusedElement() is Control focused && KeyboardMoved(focused) is { } node)
        {
            _atSpi.SayFocused(_server, node);
        }

        bool isFirst = !_isStarted;
        _isStarted = true;
        if (isFirst && _isListenedTo())
        {
            foreach (Control line in window.GetVisualDescendants().OfType<Control>()
                .Where(control => control is not WindowVoice && AutomationProperties.GetLiveSetting(control) != AutomationLiveSetting.Off))
            {
                LiveLineChanged(line);
            }
        }
    }

    // Orca hears a control only in an active window, and the window of a menu
    // or of an opened list never is one: its item is announced by name.
    public void KeyboardWentTo(Control control)
    {
        KeyboardMoved(control);
        if (_isKnown && _isListenedTo() && TopLevel.GetTopLevel(control) is PopupRoot)
        {
            Say(control, AutomationLiveSetting.Assertive);
        }
    }

    // Gives the control with the keyboard its place on the accessibility bus:
    // the children of each element around it are read, from the window down,
    // as a screen reader would, and nothing else is. The library then finds
    // it and reports the move.
    public object? KeyboardMoved(Control control)
    {
        if (!_isKnown || !_isListenedTo())
        {
            return null;
        }

        AutomationPeer moved = ControlAutomationPeer.CreatePeerForElement(control);
        if (_atSpi.NodeOf(_server, moved) is { } there)
        {
            return there;
        }

        var around = new Stack<AutomationPeer>();
        for (AutomationPeer? peer = moved; peer is not null; peer = peer.GetParent())
        {
            around.Push(peer);
        }

        object? node = null;
        foreach (AutomationPeer peer in around)
        {
            // A list gives its rows as its own children, so what lies between
            // them has no place: the next element inside is looked for then.
            if (node is not null)
            {
                _atSpi.ReadChildren(node);
            }

            node = _atSpi.NodeOf(_server, peer) ?? node;
        }

        return _atSpi.NodeOf(_server, moved);
    }

    // A live line's text changed, or the line came to be shown. One that comes
    // with its page, or changes while its page is out of sight, is part of the
    // page, not a change; a notice (a named group) is new whenever it comes. What changes before the first window is
    // active is said as it stands then. The status line is said once it has
    // settled, so that no older text of it comes after a newer one (StatusLine).
    public void LiveLineChanged(Control line)
    {
        if (!_isStarted || !_isListenedTo() || (line is TextBlock && !line.IsLoaded) || PageHost.IsOutOfSight(line))
        {
            return;
        }

        if (line is StatusLine)
        {
            _status.Restart(StatusLine.Settles, () => SayLater(line));
        }
        else
        {
            SayLater(line);
        }
    }

    private void SayLater(Control line)
    {
        if (_changed.Add(line) && _changed.Count == 1)
        {
            Dispatcher.UIThread.Post(SayChangedLines, DispatcherPriority.Background);
        }
    }

    private void SayChangedLines()
    {
        try
        {
            Control[] lines = [.. _changed];
            _changed.Clear();
            foreach (Control line in lines)
            {
                if (line.IsEffectivelyVisible && SettingOf(line) is not AutomationLiveSetting.Off and var setting)
                {
                    Say(line, setting);
                }
            }
        }
        catch (Exception exception)
        {
            Stop(exception);
        }
    }

    // How soon a line is said: a notice as the window's voice says it on other
    // systems, any other line by its own setting.
    private static AutomationLiveSetting SettingOf(Control line) =>
        line is Border { DataContext: StandingNotice notice } ? NoticeStripView.SettingOf(notice) : AutomationProperties.GetLiveSetting(line);

    // Announces the element's name, as from the window it belongs to: Orca
    // takes every event of a window that has a frame.
    private void Say(Control control, AutomationLiveSetting politeness)
    {
        TopLevel? window = TopLevel.GetTopLevel(control);
        while (window is PopupRoot popup)
        {
            window = popup.ParentTopLevel;
        }

        string name = ControlAutomationPeer.CreatePeerForElement(control).GetName();
        if (window is not null && !string.IsNullOrWhiteSpace(name)
            && _atSpi.NodeOf(_server, ControlAutomationPeer.CreatePeerForElement(window)) is { } node)
        {
            _atSpi.Announce(node, name, (int)politeness);
        }
    }

    private static void LineChanged(Control line)
    {
        if (s_current is not null && AutomationProperties.GetLiveSetting(line) != AutomationLiveSetting.Off)
        {
            Safely(line, static (follower, changed) => follower.LiveLineChanged(changed));
        }
    }

    private static void Safely(Control? control, Action<AtSpiFollower, Control> action)
    {
        if (s_current is not { } follower || control is null)
        {
            return;
        }

        try
        {
            action(follower, control);
        }
        catch (Exception exception)
        {
            Stop(exception);
        }
    }

    private static async void Watch(Task work)
    {
        try
        {
            await work;
        }
        catch (Exception exception)
        {
            Stop(exception);
        }
    }

    private static void Stop(Exception exception)
    {
        Trace.WriteLine($"Orca is not helped to follow the app: {exception}");
        s_stopped = true;
        s_current = null;
    }
}