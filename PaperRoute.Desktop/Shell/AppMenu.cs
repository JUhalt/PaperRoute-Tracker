using System.Windows.Input;
using Avalonia;
using Avalonia.Controls;
using PaperRoute.ViewModels;

namespace PaperRoute.Desktop.Shell;

// The application menu on a Mac: "About PaperRoute Tracker" (Settings, tab
// General, with About open) and "Settings..." (the Settings page), each the
// shell's own move (ShellViewModel.OpenAboutCommand, OpenSettingsCommand).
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
// Windows and Linux get none: there no menu bar appears. File, Edit, Window
// and Help menus are a later item's.
public static class AppMenu
{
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
        menu.Items.Add(new NativeMenuItem(ShellViewModel.SettingsMenuText) { Command = new ShellCommand(shell, found => found.OpenSettingsCommand) });
        return menu;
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
