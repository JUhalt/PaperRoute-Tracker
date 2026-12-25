using System.Windows.Input;
using Avalonia.Controls;
using Avalonia.Input;
using PaperRoute.Desktop.Shell;

namespace PaperRoute.Desktop;

// The main window's menu bar on a Mac (#439, build 24, MACMENU; Shell.MacMenuBar):
// File, Edit, View, Go, Window and Help after the application menu. Off a Mac
// the window has none: no NativeMenu is set, nothing is added and no key
// changes.
public partial class MainWindow
{
    // The bar, on a Mac; null elsewhere.
    public MacMenuBar? MenuBar { get; private set; }

    // Gives the window its bar once, on a Mac; elsewhere nothing. The bar is
    // the window's one NativeMenu for as long as the window lives (Avalonia
    // cannot take another for a window that has shown one); its items follow
    // the shell the window shows. A test off a Mac asks for the Mac's bar
    // with onMac true.
    public void GiveMenuBar(bool onMac)
    {
        if (MenuBar is not null || MacMenuBar.For(onMac, this) is not { } bar)
        {
            return;
        }

        MenuBar = bar;
        NativeMenu.SetMenu(this, bar.Menu);
    }

    // The command of the window's key binding for a key: the shell's command
    // inside the window's hold. The bar's item for that key's row runs this
    // very command.
    public ICommand? KeyCommand(KeyGesture gesture)
    {
        ArgumentNullException.ThrowIfNull(gesture);
        return KeyBindings.FirstOrDefault(binding => gesture.Equals(binding.Gesture))?.Command;
    }

    // Whether the window is held now (library work, an update installing):
    // its keys and clicks are dropped, and the bar's Edit items stay off the
    // text box.
    public bool IsHeld => LibraryIsBusy;

    // A command inside the window's hold, as each window key's is: it cannot
    // run while a menu of the window is open, while the window is held (library
    // work, an update installing) or while the recovery panel shows.
    public ICommand Held(ICommand command)
    {
        ArgumentNullException.ThrowIfNull(command);
        return new HeldWhileAMenuIsOpen(command, _openMenus, () => LibraryIsBusy || RecoveryShows);
    }
}
