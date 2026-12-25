using System.Collections.Specialized;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Threading;
using PaperRoute.ViewModels;

namespace PaperRoute.Desktop.Shell;

// The application menu on a Mac: "About PaperRoute Tracker" (Settings, tab
// General, with About open) and "Settings..." with Command-Comma, macOS's key
// for an app's settings (the Settings page), each the shell's own move
// (ShellViewModel.OpenAboutCommand, OpenSettingsCommand). About has no key, as
// on a Mac it has none. The window's key map (ShellKeys) has no comma, so the
// key is the menu's alone.
//
// How Avalonia 12.1.6 makes that menu (Avalonia.Native,
// AvaloniaNativeMenuExporter): when the application has no NativeMenu.Menu of
// its own, it shows a default one whose only item is "About Avalonia"
// (CreateDefaultAppMenu); given one, it shows that one instead. To either it
// adds macOS's own items once (PopulateStandardOSXMenuItems): Services, "Hide"
// with the application's Name (App.Initialize gives it the product's), Hide
// Others, Show All and Quit with Command-Q, which asks the lifetime to shut
// down (TryShutdown), so that every window goes through its close step
// (MainWindow.OnClosing). Only MacOSPlatformOptions.DisableDefaultApplicationMenuItems
// leaves those out, and Program.Configure never sets it: Quit stays exactly
// what Command-Q does today. The menu is given in App.Initialize, before the
// platform's AfterSetup makes the exporter, as an Application's
// NativeMenu.Menu set in App.axaml would be.
//
// One of those items has the wrong key in 12.1.6: Hide Others is
// Option-Command-Q there, where macOS's is Option-Command-H (Avalonia's main
// branch fixed it on 2026-12-18, its pull request 23232, a backport candidate
// for 12.2.x; no release has it yet). The toolkit adds its items to this very
// menu, one at a time, before it makes the native menu from it, so the menu
// looks at each item as it comes and gives that one item, with that one key,
// macOS's key (CorrectToolkitKeys). Nothing else is touched: Hide keeps
// Command-H, and Quit keeps Command-Q and the toolkit's TryShutdown. Once
// Avalonia ships the fix, no item matches and this does nothing; remove it
// then.
//
// The main window adds its own menus after this one: File, Edit, View, Go,
// Window and Help (MacMenuBar). Help's first item is "PaperRoute Tracker
// Help" (#587). macOS keeps Shift-Command-? for an app's Help menu ("Show
// Help menu" among its keyboard shortcuts), and without one the key never
// opened Help on a real Mac, although the window binds it: 7 tries of 7. The
// item carries the key, as in other Mac apps.
//
// An item that cannot run now is greyed: with no main window showing a shell
// (a start-up window, the failure window), while a window the main window
// owns is open over it (a question, Delete), while the window is held, and
// while the recovery panel covers its pages.
// The items ask again whenever a window opens or closes and whenever macOS
// is about to show the menu or to match a key against it.
//
// Windows and Linux get none: there no menu bar appears.
public static class AppMenu
{
    // Command-Comma (Avalonia's Meta is the Command key on a Mac).
    public static KeyGesture SettingsGesture { get; } = new(Key.OemComma, KeyModifiers.Meta);

    // macOS's Hide Others: Option-Command-H.
    public static KeyGesture HideOthersGesture { get; } = new(Key.H, KeyModifiers.Meta | KeyModifiers.Alt);

    // macOS's key for an app's help: Shift-Command-?, which is typed as
    // Shift-Command-/.
    public static KeyGesture HelpGesture { get; } = new(Key.OemQuestion, KeyModifiers.Meta | KeyModifiers.Shift);

    // The header Avalonia 12.1.6 gives its Hide Others item.
    public const string HideOthersHeader = "Hide Others";

    // The menu for this system, or none off a Mac. shell is read whenever an
    // item is asked or chosen: the main window's shell then, or none, and
    // the item is greyed.
    public static NativeMenu? For(bool onMac, Func<ShellViewModel?> shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        if (!onMac)
        {
            return null;
        }

        var menu = new NativeMenu();
        menu.Items.Add(new NativeMenuItem(ShellViewModel.AboutMenuText) { Command = new ShellCommand(shell, found => found.OpenAboutCommand) });
        menu.Items.Add(new NativeMenuItemSeparator());
        menu.Items.Add(new NativeMenuItem(ShellViewModel.SettingsMenuText) { Command = new ShellCommand(shell, found => found.OpenSettingsCommand), Gesture = SettingsGesture });
        ((INotifyCollectionChanged)menu.Items).CollectionChanged += CorrectToolkitKeys;
        menu.NeedsUpdate += (_, _) => Refresh(menu);
        menu.Opening += (_, _) => Refresh(menu);
        return menu;
    }

    // The menu's own items ask their shell again: greyed with none, plain
    // with one.
    public static void Refresh(NativeMenu? menu)
    {
        if (menu is null)
        {
            return;
        }

        foreach (ShellCommand command in menu.Items.OfType<NativeMenuItem>().Select(item => item.Command).OfType<ShellCommand>())
        {
            command.Raise();
        }
    }

    // The shell the application menu's items act on: the main window's, while
    // that window can take a command. None before the main window (a start-up
    // window), while a window it owns is open over it, while it is held
    // (library work, an update installing), and while the recovery panel
    // covers its pages (#421), as the window's keys then do nothing: a move
    // there would change the page behind the panel.
    public static ShellViewModel? ShellOf(Window? mainWindow) =>
        mainWindow is { DataContext: ShellViewModel { IsWindowHeld: false, ShowsRecoveryPanel: false } shell } && mainWindow.OwnedWindows.Count == 0 ? shell : null;

    // An item added to the menu after its own three, as the toolkit adds its
    // items: its Hide Others with Option-Command-Q is given Option-Command-H.
    // Only that header with that key; every other item stays as it came.
    private static void CorrectToolkitKeys(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.NewItems is null)
        {
            return;
        }

        foreach (NativeMenuItem item in e.NewItems.OfType<NativeMenuItem>())
        {
            if (item.Header == HideOthersHeader && item.Gesture is { Key: Key.Q, KeyModifiers: KeyModifiers.Meta | KeyModifiers.Alt })
            {
                item.Gesture = HideOthersGesture;
            }
        }
    }

    // What follows the windows for the menu given last. A class handler, and all
    // it reaches, stays until it is disposed: a process that makes one
    // application after another, as the tests do, would keep every one.
    private static IDisposable? s_following;

    // Gives the application its menu on a Mac; elsewhere nothing, and no
    // handler is added. The menu's items ask their shell again each time a
    // window opens or closes: the main window, and a window it owns.
    public static void Give(Application application, bool onMac, Func<ShellViewModel?> shell)
    {
        ArgumentNullException.ThrowIfNull(application);
        if (For(onMac, shell) is { } menu)
        {
            NativeMenu.SetMenu(application, menu);
            s_following?.Dispose();
            s_following = FollowWindows(menu);
        }
    }

    // The menu's items ask again once a window has opened or closed. Avalonia
    // says so before the window joins or leaves its owner's windows
    // (Window.ShowCore, HandleClosed), so the asking is posted behind that.
    // Dispose the result to stop.
    public static IDisposable FollowWindows(NativeMenu menu)
    {
        ArgumentNullException.ThrowIfNull(menu);
        void Ask() => Dispatcher.UIThread.Post(() => Refresh(menu));
        IDisposable opened = Window.WindowOpenedEvent.AddClassHandler<Window>((_, _) => Ask());
        IDisposable closed = Window.WindowClosedEvent.AddClassHandler<Window>((_, _) => Ask());
        return new Both(opened, closed);
    }

    private sealed class Both(IDisposable first, IDisposable second) : IDisposable
    {
        public void Dispose()
        {
            first.Dispose();
            second.Dispose();
        }
    }

    // An item's command: the shell's, found when the item is asked or
    // chosen. With no shell (a start-up window, no window yet, a window open
    // over the main window) it cannot run, and the item is greyed.
    private sealed class ShellCommand(Func<ShellViewModel?> shell, Func<ShellViewModel, ICommand> pick) : ICommand
    {
        public event EventHandler? CanExecuteChanged;

        public bool CanExecute(object? parameter) => shell() is { } found && pick(found).CanExecute(null);

        public void Execute(object? parameter)
        {
            if (shell() is { } found && pick(found) is { } command && command.CanExecute(null))
            {
                command.Execute(null);
            }
        }

        public void Raise() => CanExecuteChanged?.Invoke(this, EventArgs.Empty);
    }
}
