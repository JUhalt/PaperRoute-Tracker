using System.Windows.Input;
using Avalonia;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Data;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Platform;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.Desktop.Shared;
using PaperRoute.Desktop.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop;

// The shell's window (d1 4.1; shell design B5). Its window-wide keys are the
// key map's (ShellKeys, shell design B7): today's 13 shortcuts of
// Form1.ProcessCmdKey (Form1.vb:2539-2600), bound here with the shell's own
// commands whenever the window's data context changes, and nothing else.
// Esc is not bound: on the Board it does nothing. While a menu opened from
// the window is open (a card's More or right-click menu), the keys do not
// act, as today's open menu takes the keys before the form's ProcessCmdKey
// (ToolStripManager's menu filter): Avalonia leaves the keyboard on the
// control that opened the menu, so the bindings would otherwise run under
// it and change the page behind the menu.
//
// The frame (MainWindow.axaml) is capped to its screen here, and a close goes
// through the shell's close step (ShellViewModel.CloseAsync). The arrow keys
// move along the rail's pages here, and the page host is told which rail
// item takes the keyboard from a page with no stop and which popups are
// open, to close a page's with it (shell design B8). While library work
// runs, input waits and an ordinary close is refused (library save window
// design SV3a and SV3b, #422 and #423).
public partial class MainWindow : Window
{
    // Today's dialogs keep this many pixels of the working area free around
    // a window they open (ResponsiveDialogSizingService.CalculateInitialSize).
    private const double EdgeMargin = 72;

    // The shell's close step said yes: the close it starts goes through.
    private bool _closeAllowed;

    // An ordinary close is waiting for the shell's close step (the page's
    // answer, or a load's end); another ordinary close meanwhile is refused.
    private bool _closePending;

    private bool _closed;

    // The frame's start size and minimum as MainWindow.axaml requests them,
    // before any cap.
    private readonly Size _requestedStart;
    private readonly Size _requestedMinimum;

    // The menus opened from this window that are open now, and the watch
    // that keeps the set.
    private readonly HashSet<Popup> _openMenus = [];
    private readonly IDisposable _menuWatch;

    // Every popup open now whose placement target is a control of this
    // window, menus among them, which the page host closes with their page
    // (B8). A popup with no placement target (none exists yet) is not kept.
    private readonly HashSet<Popup> _openPopups = [];

    // While library work runs (library save window design W-2), keys, clicks
    // and the wheel wait, as today's window disabled with EnableWindow did
    // (Form1.LibraryWork.vb RunLibraryWork): each is marked handled on its
    // way down, at the window, before any other handler of the window or of
    // a control under it acts on it. Nothing greys, no control is added and
    // the keyboard stays where it was; an input during the wait is dropped,
    // not replayed. Class handlers, with the tunnel named, so that they run
    // when the route reaches the window, before the window's own handlers
    // (ShelfView's Tab handler among them). The window's keys are held by
    // their commands (HeldWhileAMenuIsOpen), as key bindings act before any
    // KeyDown handler.
    static MainWindow()
    {
        KeyDownEvent.AddClassHandler<MainWindow>((window, e) => window.HoldWhileTheLibraryIsBusy(e), RoutingStrategies.Tunnel);
        KeyUpEvent.AddClassHandler<MainWindow>((window, e) => window.HoldWhileTheLibraryIsBusy(e), RoutingStrategies.Tunnel);
        TextInputEvent.AddClassHandler<MainWindow>((window, e) => window.HoldWhileTheLibraryIsBusy(e), RoutingStrategies.Tunnel);
        PointerPressedEvent.AddClassHandler<MainWindow>((window, e) => window.HoldWhileTheLibraryIsBusy(e), RoutingStrategies.Tunnel);
        PointerReleasedEvent.AddClassHandler<MainWindow>((window, e) => window.HoldWhileTheLibraryIsBusy(e), RoutingStrategies.Tunnel);
        PointerWheelChangedEvent.AddClassHandler<MainWindow>((window, e) => window.HoldWhileTheLibraryIsBusy(e), RoutingStrategies.Tunnel);

        // What an input holds, whichever kind it is. A class handler runs
        // before the input's binding hands the new value on.
        AvaloniaProperty[] held =
        [
            TextBox.TextProperty, ToggleButton.IsCheckedProperty, NumericUpDown.ValueProperty, CalendarDatePicker.SelectedDateProperty,
            SelectingItemsControl.SelectedItemProperty, SelectingItemsControl.SelectedIndexProperty,
        ];
        foreach (AvaloniaProperty property in held)
        {
            property.Changed.AddClassHandler<Control>(HoldInputWhileTheLibraryIsBusy);
        }
    }

    public MainWindow()
    {
        InitializeComponent();

        // == The Mac's menu bar (#439, build 24, MACMENU): Shell/MainWindow.MenuBar.cs ==
        GiveMenuBar(OperatingSystem.IsMacOS());

        // A window this one owns (a question, Delete) that refuses its close
        // never holds this one open: a shutdown must not be held up (design
        // W-6). Owned windows still close with this one.
        ClosingBehavior = WindowClosingBehavior.OwnerWindowOnly;
        _requestedStart = new Size(Width, Height);
        _requestedMinimum = new Size(MinWidth, MinHeight);
        FitToScreen();
        _menuWatch = Popup.IsOpenProperty.Changed.AddClassHandler<Popup>((popup, _) => OnPopupOpenChanged(popup));
        RailPages.AddHandler(KeyDownEvent, OnRailPagesKeyDown);

        PageHost.RailStop = () => RailPageButtons().FirstOrDefault(item => item.IsTabStop);
        PageHost.OpenPopups = _openPopups;
        // When a notice button takes away the last notice button, the keyboard
        // goes to the page's first stop, else to the rail's (shell design 3.2
        // and 6; the strip handles the other cases).
        NoticeStrip.NoStopLeft = () =>
            (PageHost.Children.FirstOrDefault(page => page.IsVisible) is { } shown ? global::Avalonia.Input.FocusManager.FindFirstFocusableElement(shown) : null)
            ?? RailPageButtons().FirstOrDefault(item => item.IsTabStop);
        DataContextChanged += (_, _) =>
        {
            var shell = DataContext as ShellViewModel;
            PageHost.Keeps = shell is null ? null : shell.Keeps;
            BindKeys(shell);
            GiveDialogs(shell);
            FollowHelp(shell);
            MenuBar?.Fill(shell);
        };

        // == The Help panel (#435, build 20, HELP): Help/MainWindow.Help.cs ==
        WatchForHelp();

        // == The recovery panel (#421, build 6, LOADFAIL): Startup/MidSession/MainWindow.Recovery.cs ==
        WatchForRecovery();
    }

    protected override AutomationPeer OnCreateAutomationPeer() => new AppWindowAutomationPeer(this);

    // The start size and the minimum for a working area of a screen, in its
    // pixels at its scaling, as today's Form1.StartSizes (Form1.vb:249-280):
    // the minimum lowered to the area when even it would not fit; the start
    // size capped to the area less the dialogs' margin, never below the
    // minimum. Both in the window's own units.
    //
    // Today's rule caps the whole window, title bar and borders included
    // (a form's Size), so that it is never taller than the working area
    // (#93). Avalonia's sizes are the client area's, so the decoration
    // around it (in the window's units) is taken from the area first.
    public static (Size Start, Size Minimum) StartSizes(PixelSize workingArea, double scaling, Size decoration, Size start, Size minimum)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(scaling);
        double areaWidth = Math.Max(1, workingArea.Width - (decoration.Width * scaling));
        double areaHeight = Math.Max(1, workingArea.Height - (decoration.Height * scaling));
        double minimumWidth = Math.Max(1, Math.Min(minimum.Width * scaling, areaWidth));
        double minimumHeight = Math.Max(1, Math.Min(minimum.Height * scaling, areaHeight));

        double availableWidth = Math.Max(1, areaWidth - EdgeMargin);
        double availableHeight = Math.Max(1, areaHeight - EdgeMargin);
        double width = Math.Min(start.Width * scaling, availableWidth);
        double height = Math.Min(start.Height * scaling, availableHeight);
        if (availableWidth >= minimumWidth)
        {
            width = Math.Max(minimumWidth, width);
        }

        if (availableHeight >= minimumHeight)
        {
            height = Math.Max(minimumHeight, height);
        }

        return (
            new Size(Math.Max(width, minimumWidth) / scaling, Math.Max(height, minimumHeight) / scaling),
            new Size(minimumWidth / scaling, minimumHeight / scaling));
    }

    // Which close the shell is asked about: the operating system's shutdown
    // or log-off, or any other (shell design 3.1 row 5; library save window
    // design W-5). OSShutdown is a shutdown everywhere. On Windows a close
    // the platform asks for as ApplicationShutdown (not the program's own)
    // is a session end too: a log-off, a Restart Manager close or a forced
    // end arrive so (Win32Platform's WM_QUERYENDSESSION with a non-zero
    // lParam), and today's window took each as CloseReason.WindowsShutDown,
    // so a log-off waits for a save and asks nothing. A close the program's
    // lifetime asks for (its Shutdown or TryShutdown, programmatic) stays
    // ordinary, for start-up (#421) to mark; so does every close on macOS
    // and Linux but OSShutdown.
    public static CloseKind KindOf(WindowCloseReason reason, bool isProgrammatic, bool onWindows) =>
        reason == WindowCloseReason.OSShutdown
        || (onWindows && reason == WindowCloseReason.ApplicationShutdown && !isProgrammatic)
            ? CloseKind.Shutdown
            : CloseKind.Ordinary;

    // The line a shutdown close writes to standard error (design W-9): the
    // only sign that a real session end reached this path, as the app keeps
    // no log file. The reason, then what a save the close ended and the
    // close's retry of a failed save ended in (Saved, Failed, Refused or
    // none); no message and no path.
    public static string ShutdownLine(WindowCloseReason reason, SaveOutcomeKind? endedSave = null, SaveOutcomeKind? retry = null) =>
        "PaperRoute closed for the system's session end (" + reason + "). The save it ended: " + (endedSave?.ToString() ?? "none") +
        ". Its retry of a failed save: " + (retry?.ToString() ?? "none") + ".";

    // An operating-system shutdown goes through at once, once running library
    // work has ended and a failed save has been tried once more, and says so
    // on standard error. Any other close is held while the shell's step runs
    // (refused at once while a save runs; the page asked, a running load
    // cancelled and awaited, a save started meanwhile waited for, and after a
    // failed save "Save again before closing?" asked in the owned question
    // window, WindowDialogs) and made again when it says yes; a step that
    // answers at once decides this close. A shutdown while the question
    // shows closes the question with this window, which answers Cancel.
    protected override void OnClosing(WindowClosingEventArgs e)
    {
        ArgumentNullException.ThrowIfNull(e);

        // == The recovery panel (#421, build 6, LOADFAIL): a close while it shows is its Close ==
        if (!_closeAllowed && RecoveryTakesTheClose(e))
        {
            base.OnClosing(e);
            return;
        }

        if (!_closeAllowed && DataContext is ShellViewModel shell)
        {
            CloseKind kind = KindOf(e.CloseReason, e.IsProgrammatic, OperatingSystem.IsWindows());
            if (_closePending && kind == CloseKind.Ordinary)
            {
                e.Cancel = true;
            }
            else
            {
                ValueTask<bool> ready = shell.CloseAsync(kind);
                if (!ready.IsCompleted)
                {
                    e.Cancel = true;
                    _closePending = true;
                    CloseWhenReady(ready);
                }
                else if (!ready.Result)
                {
                    e.Cancel = true;
                }

                if (kind == CloseKind.Shutdown)
                {
                    Console.Error.WriteLine(ShutdownLine(e.CloseReason, shell.ShutdownEndedSave, shell.ShutdownRetry));
                }
            }
        }

        base.OnClosing(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _closed = true;
        MenuBar?.Dispose();
        _menuWatch.Dispose();
        _openMenus.Clear();
        _openPopups.Clear();
        base.OnClosed(e);
    }

    // Async void as an event handler is: a fault in the page's answer reaches
    // the interface thread, as any handler's would.
    private async void CloseWhenReady(ValueTask<bool> ready)
    {
        bool close;
        try
        {
            close = await ready;
        }
        finally
        {
            _closePending = false;
        }

        // A save started after the step's last check (design W-4) drops the
        // close, as a refusal: the busy line says what runs.
        if (close && !_closed && DataContext is not ShellViewModel { Busy.IsLibraryBusy: true })
        {
            _closeAllowed = true;
            try
            {
                Close();
            }
            finally
            {
                _closeAllowed = false;
            }
        }
    }

    // The title bar and borders around the client area, in the window's
    // units, from the frame the platform reports (Avalonia's WindowBase takes
    // it from the platform when it is made). Before the window is shown,
    // Windows and macOS report it; X11 reports none until a window manager
    // has mapped the window, so there the cap counts no decoration and the
    // window manager keeps the frame on the screen.
    public static Size DecorationOf(Size? frame, Size client) =>
        frame is { } outer
            ? new Size(Math.Max(0, outer.Width - client.Width), Math.Max(0, outer.Height - client.Height))
            : default;

    // Capped, before the window is shown, to the working area of the screen
    // it opens on: the one Avalonia centres it on (with no owner, the screen
    // at its position, else the primary), which then centres the whole
    // frame. Today's window takes the screen under the pointer, which
    // Avalonia cannot find before the window exists.
    private void FitToScreen()
    {
        Screens? screens = Screens;
        Screen? screen = screens?.ScreenFromPoint(Position) ?? screens?.Primary;
        if (screen is null)
        {
            return;
        }

        FitTo(screen.WorkingArea.Size, screen.Scaling, DecorationOf(FrameSize, ClientSize));
    }

    // Today's rule applied to this window for a working area, in its screen's
    // pixels at its scaling, with the decoration around the client area: the
    // minimum first, so that the start size is never held under the old one.
    // The requested sizes are MainWindow.axaml's, so a second fit replaces
    // the first.
    public void FitTo(PixelSize workingArea, double scaling, Size decoration)
    {
        (Size start, Size minimum) = StartSizes(workingArea, scaling, decoration, _requestedStart, _requestedMinimum);
        MinWidth = minimum.Width;
        MinHeight = minimum.Height;
        Width = start.Width;
        Height = start.Height;
    }

    // Whether the window is held now, read live at each event: while library
    // work runs, and while an update installs (ShellViewModel.IsWindowHeld).
    private bool LibraryIsBusy => DataContext is ShellViewModel { IsWindowHeld: true };

    private void HoldWhileTheLibraryIsBusy(RoutedEventArgs e)
    {
        if (LibraryIsBusy)
        {
            e.Handled = true;
        }
    }

    // What a dictation or accessibility tool sets in a text box, a check box,
    // a choice, a number box, a date box or a drop-down list comes by no key
    // and no click (the providers of the input's peer), so the events above
    // never see it (#636). While the window is held the input takes its value
    // from its page again at once: a tool's value is refused as a typed letter
    // is, and a value that the page itself set stays, being the same.
    private static void HoldInputWhileTheLibraryIsBusy(Control input, AvaloniaPropertyChangedEventArgs change)
    {
        if (s_puttingBack
            || input is not (TextBox or AutoCompleteBox or ToggleButton or NumericUpDown or CalendarDatePicker or ComboBox)
            || TopLevel.GetTopLevel(input) is not MainWindow { LibraryIsBusy: true }
            || LostItsRow(input, change))
        {
            return;
        }

        s_puttingBack = true;
        try
        {
            switch (input)
            {
                // The text field inside a number or a date box has no page of
                // its own: the box writes it, and knows what it says.
                case TextBox { TemplatedParent: NumericUpDown number }:
                    input.SetCurrentValue(TextBox.TextProperty, number.Text);
                    break;
                case TextBox { TemplatedParent: TypedDateBox date }:
                    input.SetCurrentValue(TextBox.TextProperty, date.KeptText);
                    break;
                case ComboBox list:
                    int refused = list.SelectedIndex;
                    BindingOperations.GetBindingExpressionBase(list, change.Property)?.UpdateTarget();
                    if (list.SelectedIndex != refused)
                    {
                        Dispatcher.UIThread.Post(() => ForgetRow(list, refused), DispatcherPriority.Send);
                    }

                    break;
                default:
                    BindingOperations.GetBindingExpressionBase(input, change.Property)?.UpdateTarget();
                    break;
            }
        }
        finally
        {
            s_puttingBack = false;
        }
    }

    // A list that takes its old row again while it still tells of the new one
    // goes on believing that it has the new one: it shows that row's words,
    // and the same row chosen later is told to nobody. Once it has finished,
    // it is given the refused row, which it tells nobody of either, and then
    // its own, which puts its words and its marks right.
    private static void ForgetRow(ComboBox list, int refused)
    {
        s_puttingBack = true;
        try
        {
            int kept = list.SelectedIndex;
            list.SelectedIndex = refused;
            list.SelectedIndex = kept;
        }
        finally
        {
            s_puttingBack = false;
        }
    }

    // Whether a drop-down list chooses nothing because its page took the
    // chosen row away, as it does for a moment while it fills the list anew:
    // no tool did that, and the page is told of it as ever.
    private static bool LostItsRow(Control input, AvaloniaPropertyChangedEventArgs change) =>
        input is ComboBox { SelectedIndex: < 0 } list
        && !(change.OldValue is int row ? row < list.ItemCount : list.Items.Contains(change.OldValue));

    // True while an input takes its page's value again, a change too.
    private static bool s_puttingBack;
    // The shell's dialogs open windows this window owns (WindowDialogs); a
    // shell this window no longer shows gets its dialogs back to none.
    private void GiveDialogs(ShellViewModel? shell)
    {
        if (_dialogsGiven is { } previous && !ReferenceEquals(previous, shell) && previous.WindowDialogs is WindowDialogs { } mine && ReferenceEquals(mine.Owner, this))
        {
            previous.WindowDialogs = null;
        }

        _dialogsGiven = shell;
        if (shell is not null)
        {
            shell.WindowDialogs = new WindowDialogs(this);
        }
    }

    // The shell this window gave its dialogs to.
    private ShellViewModel? _dialogsGiven;

    private void BindKeys(ShellViewModel? shell)
    {
        KeyBindings.Clear();
        if (shell is null)
        {
            return;
        }

        foreach (KeyBinding binding in ShellKeys.BindingsFor(shell))
        {
            // == The recovery panel (#421, build 6, LOADFAIL): the window's keys do nothing while it shows (RecoveryShows) ==
            binding.Command = Held(binding.Command ?? throw new InvalidOperationException("The key map made a binding with no command."));
            KeyBindings.Add(binding);
        }
    }

    // Up or Left, Down or Right on a page of the rail, with no modifier, opens
    // the page before or after it, wrapping at the ends, and the keyboard
    // moves to its item first, so it stays on the rail (shell design 3.1 row
    // 9). Today the six pages are radio buttons in one panel, which the arrows
    // move along, checking each (ContainerControl.ProcessArrowKey).
    private async void OnRailPagesKeyDown(object? sender, KeyEventArgs e)
    {
        int move = RailStep(e.Key, e.KeyModifiers);
        if (move == 0 || e.Source is not Visual source)
        {
            return;
        }

        List<RadioButton> items = RailPageButtons();
        int at = items.FindIndex(item => ReferenceEquals(item, source) || item.IsVisualAncestorOf(source));
        if (at < 0)
        {
            return;
        }

        RadioButton next = items[(at + move + items.Count) % items.Count];
        next.Focus(NavigationMethod.Directional);
        e.Handled = true;
        if (next.Command is not { } open || !open.CanExecute(next.CommandParameter))
        {
            return;
        }

        // For this step alone: one that opens no page, because the page shows
        // already or the page left refuses, must not leave the next page
        // that opens unsaid (#629).
        PageHost.NamesThePage = next;
        try
        {
            if (open is IAsyncRelayCommand step)
            {
                await step.ExecuteAsync(next.CommandParameter);
            }
            else
            {
                open.Execute(next.CommandParameter);
            }
        }
        finally
        {
            if (ReferenceEquals(PageHost.NamesThePage, next))
            {
                PageHost.NamesThePage = null;
            }
        }
    }

    // The move along the rail an arrow key makes: -1 back, 1 on, 0 none.
    private static int RailStep(Key key, KeyModifiers modifiers) => modifiers != KeyModifiers.None ? 0 : key switch
    {
        Key.Up or Key.Left => -1,
        Key.Down or Key.Right => 1,
        _ => 0,
    };

    // The rail's logo or name, double-clicked, opens About (Form1.Shell.vb:164,
    // 177; target map row 34): the shell's own move to Settings, tab General,
    // with the About section open, as the Mac's application menu asks it.
    // The second press of a left double-click, not the toolkit's double-tap
    // gesture, which comes even when the library's wait has held the presses
    // (design W-2), as the Library's and the Route's double-clicks do.
    private void OnBrandPressed(object? sender, PointerPressedEventArgs e)
    {
        if (e.ClickCount % 2 == 0
            && sender is Visual part
            && e.GetCurrentPoint(part).Properties.IsLeftButtonPressed
            && DataContext is ShellViewModel shell
            && shell.OpenAboutCommand.CanExecute(null))
        {
            shell.OpenAboutCommand.Execute(null);
            e.Handled = true;
        }
    }

    // The rail's six page items, in order.
    private List<RadioButton> RailPageButtons() => [.. RailPages.GetVisualDescendants().OfType<RadioButton>()];

    // A popup, a menu among them, whose placement target is a control of
    // this window opened or closed.
    private void OnPopupOpenChanged(Popup popup)
    {
        if (popup.IsOpen && popup.PlacementTarget is { } target && ReferenceEquals(TopLevel.GetTopLevel(target), this))
        {
            _openPopups.Add(popup);
            if (popup.Child is MenuBase)
            {
                _openMenus.Add(popup);
            }
        }
        else
        {
            _openPopups.Remove(popup);
            _openMenus.Remove(popup);
        }

        // A Mac's menu bar greys what the window's keys would not do now.
        MenuBar?.Refresh();
    }

    // A window key's command, which cannot run while a menu of the window is
    // open: the key binding then leaves the key to the control that has the
    // keyboard. Nor while library work runs (design W-2), read live: the key
    // then reaches the window's tunnel handler, which drops it.
    private sealed class HeldWhileAMenuIsOpen(ICommand command, IReadOnlyCollection<Popup> openMenus, Func<bool> libraryIsBusy) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add => command.CanExecuteChanged += value;
            remove => command.CanExecuteChanged -= value;
        }

        public bool CanExecute(object? parameter) => openMenus.Count == 0 && !libraryIsBusy() && command.CanExecute(parameter);

        public void Execute(object? parameter) => command.Execute(parameter);
    }
}
