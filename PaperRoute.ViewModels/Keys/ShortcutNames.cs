using System.Globalization;

namespace PaperRoute.ViewModels.Keys;

// The one table of the shortcut names people see and hear (macOS design MC4a):
// the rail's "Library (Ctrl+2)", the Board's "Search the board (Ctrl+F)" and
// every name a page puts in a tooltip, a description or a sentence. No view
// or view model writes a key name itself
// (KeyNameTests.NoViewOrViewModelWritesAKeyName): it asks the names of its
// style here. The PC names are today's strings, letter for letter; the Mac
// names are Apple's spelling (Command-S, Command-[).
//
// Which style the window shows is the shell's (ShellViewModel.ShortcutNames,
// given to every page in ShellServices.ShortcutNames), and the window binds
// the keys of that same style (ShellKeys.BindingsFor, MC4b), so a name never
// names a key the window does not bind. The running app takes the running
// system's style (ForThisSystem): the Command keys on macOS. A shell made
// without names, as the tests make it, is in the PC style.
public sealed class ShortcutNames
{
    private ShortcutNames(KeyStyle style) => Style = style;

    // Ctrl+S on Windows and Linux.
    public static ShortcutNames Pc { get; } = new(KeyStyle.Pc);

    // Command-S on macOS.
    public static ShortcutNames Mac { get; } = new(KeyStyle.Mac);

    public KeyStyle Style { get; }

    private bool IsMac => Style == KeyStyle.Mac;

    // Ctrl+F: the Board's search box.
    public string Search => IsMac ? "Command-F" : "Ctrl+F";

    // Ctrl+S: the page shown saves.
    public string Save => IsMac ? "Command-S" : "Ctrl+S";

    // Alt+Left and Alt+Right: Back and Forward.
    public string Back => IsMac ? "Command-[" : "Alt+Left";

    public string Forward => IsMac ? "Command-]" : "Alt+Right";

    // F1: the User Guide, on both.
    public string Help => "F1";

    // The names of a style.
    public static ShortcutNames For(KeyStyle style) => style == KeyStyle.Mac ? Mac : Pc;

    // The names of the running system's style (KeyStyles.ForThisSystem).
    public static ShortcutNames ForThisSystem() => For(KeyStyles.ForThisSystem());

    // Ctrl+1 to Ctrl+6: a page of the rail by its digit (PageCatalogRow.Digit).
    public string Page(int digit) =>
        (IsMac ? "Command-" : "Ctrl+") + digit.ToString(CultureInfo.InvariantCulture);
}
