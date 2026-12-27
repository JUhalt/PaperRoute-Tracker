namespace PaperRoute.ViewModels.Keys;

// How shortcuts are named (macOS design MC4a, MC4b): the PC's "Ctrl+S" on
// Windows and Linux, the Mac's "Command-S" on macOS.
public enum KeyStyle
{
    Pc,
    Mac,
}

public static class KeyStyles
{
    // The style of the running system: Mac exactly on macOS.
    public static KeyStyle ForThisSystem() => OperatingSystem.IsMacOS() ? KeyStyle.Mac : KeyStyle.Pc;
}
