using System.Collections.Specialized;
using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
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
// The main window adds a Help menu with one item, "PaperRoute Tracker Help"
// (#587). macOS keeps Shift-Command-? for an app's Help menu ("Show Help
// menu" among its keyboard shortcuts), and without one the key never opened
// Help on a real Mac, although the window binds it: 7 tries of 7. The item
// carries the key, as in other Mac apps.
//
// Windows and Linux get none: there no menu bar appears. File, Edit and
// Window menus are a later item's.
public static class AppMenu
{
    // Command-Comma (Avalonia's Meta is the Command key on a Mac).
    public static KeyGesture SettingsGesture { get; } = new(Key.OemComma, KeyModifiers.Meta);

    // macOS's Hide Others: Option-Command-H.
    public static KeyGesture HideOthersGesture { get; } = new(Key.H, KeyModifiers.Meta | KeyModifiers.Alt);

    // macOS's key for an app's help: Shift-Command-?, which is typed as
    // Shift-Command-/.
    public static KeyGesture HelpGesture { get; } = new(Key.OemQuestion, KeyModifiers.Meta | KeyModifiers.Shift);

    // The Help menu's name in the menu bar, by which macOS knows it.
    public const string HelpMenuHeader = "Help";

    // The header Avalonia 12.1.6 gives its Hide Others item.
    public const string HideOthersHeader = "Hide Others";

    // The menu for this system, or none off a Mac. shell is read when an item
    // is chosen: the main window's shell then, or nothing to do.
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
        return menu;
    }

    // The main window's own part of the menu bar on a Mac, after the
    // application menu: Help. None off a Mac.
    public static NativeMenu? ForWindow(bool onMac, Func<ShellViewModel?> shell)
    {
        ArgumentNullException.ThrowIfNull(shell);
        if (!onMac)
        {
            return null;
        }

        var help = new NativeMenu();
        help.Items.Add(new NativeMenuItem(ShellViewModel.HelpMenuText) { Command = new ShellCommand(shell, found => found.ShowHelpCommand), Gesture = HelpGesture });
        var bar = new NativeMenu();
        bar.Items.Add(new NativeMenuItem(HelpMenuHeader) { Menu = help });
        return bar;
    }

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

    // Gives the application its menu on a Mac; elsewhere nothing.
    public static void Give(Application application, bool onMac, Func<ShellViewModel?> shell)
    {
        ArgumentNullException.ThrowIfNull(application);
        if (For(onMac, shell) is { } menu)
        {
            NativeMenu.SetMenu(application, menu);
        }
    }

    // Gives the main window its menus on a Mac; elsewhere nothing.
    public static void GiveWindow(Window window, bool onMac, Func<ShellViewModel?> shell)
    {
        ArgumentNullException.ThrowIfNull(window);
        if (ForWindow(onMac, shell) is { } menu)
        {
            NativeMenu.SetMenu(window, menu);
        }
    }

    // An item's command: the shell's, found when the item is chosen. Always
    // enabled, as the shell's own command decides; with no shell (a start-up
    // window, no window yet) it does nothing.
    private sealed class ShellCommand(Func<ShellViewModel?> shell, Func<ShellViewModel, ICommand> pick) : ICommand
    {
        public event EventHandler? CanExecuteChanged
        {
            add { }
            remove { }
        }

        public bool CanExecute(object? parameter) => true;

        public void Execute(object? parameter)
        {
            if (shell() is { } found && pick(found) is { } command && command.CanExecute(null))
            {
                command.Execute(null);
            }
        }
    }
}
