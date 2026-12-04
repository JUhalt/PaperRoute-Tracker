using PaperRoute.ViewModels.Platform;
using Velopack.Locators;

namespace PaperRoute.Desktop.Platform;

// The window's X11 class (release design 2.7, build 22 / PK1c). The desktop
// entry vpk writes into an AppImage says StartupWMClass=<package id>. GNOME
// does not read the entry inside an AppImage; it reads the entries installed
// in an applications folder (such as ~/.local/share/applications), and it ties
// a window to one of them by StartupWMClass when the window's WM_CLASS
// instance or class equals that value exactly, case included. So the class is
// the package id, and an installed copy of that entry (as the install guide
// will give) ties the window to it. Avalonia writes WM_CLASS as
// "<process name>", "<WmClass>", and X11PlatformOptions.WmClass defaults to
// the entry assembly's name (PaperRouteTracker in a pack), so inside a package
// the class is set to the package id. Avalonia encodes the class as ASCII, so an id with any other
// character would not match the entry byte for byte and is not used.
//
// "Inside a package" is RelaunchTarget's one rule for an AppImage (APPIMAGE a
// full path to a file that exists, the program inside APPDIR); the id is the
// one Velopack read from the package's own manifest (usr/bin/sq.version) when
// VelopackApp.Build().Run() set its locator. Outside an AppImage nothing is
// set, so an unpacked build keeps "PaperRoute.Desktop", "PaperRoute.Desktop",
// and a Mac bundle or a Windows install is not touched.
public static class X11WindowClass
{
    // The class for this process, or null: Velopack's id only when its locator
    // is set (Main runs Velopack first; the XAML previewer never does).
    public static string? ForThisProcess() => For(
        RelaunchTarget.ForThisProcess(),
        VelopackLocator.IsCurrentSet ? VelopackLocator.Current.AppId : null);

    // The package id when the program runs from an AppImage and the id can
    // stand as the class as it is (letters, digits, '.', '-' and '_' of
    // ASCII); null, and Avalonia's own class stays, in every other case.
    public static string? For(RelaunchTarget target, string? packageId)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (target.Source != RelaunchTarget.FromAppImage || string.IsNullOrEmpty(packageId))
        {
            return null;
        }

        return packageId.All(IsClassCharacter) ? packageId : null;
    }

    private static bool IsClassCharacter(char c) => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' or '_';
}
