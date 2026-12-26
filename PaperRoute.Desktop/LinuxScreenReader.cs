using Avalonia.Automation;
using Avalonia.Controls;

namespace PaperRoute.Desktop;

// What Linux must be told differently for Orca to say what a person sees
// (#442). Avalonia 12.1.6 gives AT-SPI an element without a name the name of
// its class ("Grid", "ShelfView"; AtSpiNode.GetAccessibleName), and Orca
// reads the names of the groups the keyboard goes into. No class name means
// anything to a listener, so on Linux no control has one: an element without
// a name of its own then has none. AT-SPI is given the class name nowhere
// else; Windows and macOS keep it. AtSpiFollower does the rest: it makes Orca
// follow the window, the keyboard and the live lines.
public static class LinuxScreenReader
{
    private static bool s_registered;

    public static void Register()
    {
        if (s_registered || !OperatingSystem.IsLinux())
        {
            return;
        }

        s_registered = true;
        GiveNoClassName<Control>();
        AtSpiFollower.Register();
    }

    // Blank, not empty: AT-SPI's name for a blank class name is empty.
    public static void GiveNoClassName<T>()
        where T : Control =>
        AutomationProperties.ClassNameOverrideProperty.OverrideDefaultValue<T>(" ");
}
