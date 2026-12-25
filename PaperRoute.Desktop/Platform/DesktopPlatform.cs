using Avalonia.Controls;
using Avalonia.Threading;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Reminders;

namespace PaperRoute.Desktop.Platform;

// Everything this system supplies to the core, registered once at start-up
// before anything could read a stored key (start-up design 2.4, step 2), as
// Program.vb:44 registers WindowsPlatform today. On Windows that is today's
// WindowsPlatform, unchanged, so the new app and PaperRoute 1.0.x read each
// other's DPAPI keys. On Linux it is the key protector for the session
// (SecretServiceKeyring.ProtectorForSession, pull request K2 of build 6),
// and on macOS the keychain's form of it (MacSecrets, pull request K3);
// off Windows the launcher and file identity keep the core's defaults.
public static class DesktopPlatform
{
    // Every session this program starts today is isolated: the example, or a
    // read-only snapshot (until W1a, nothing opens the person's own library).
    // So on Linux the keys of a run live only in that run, and the keyring is
    // never asked. W1a passes false for the person's own library.
    public static void Register() => Register(isolatedSession: true);

    // Where the core's sentences send a person for a setting: 1.0.x's
    // "Settings > Preferences" is the Settings page here, with the same tabs.
    public const string SettingsPath = "Settings";

    public static void Register(bool isolatedSession)
    {
        PlatformServices.SettingsPath = SettingsPath;
        if (OperatingSystem.IsWindows())
        {
            WindowsPlatform.Register();
        }
        else if (OperatingSystem.IsLinux())
        {
            PlatformServices.Secrets = SecretServiceKeyring.ProtectorForSession(isolatedSession, () => Dispatcher.UIThread.CheckAccess());
        }
        else if (OperatingSystem.IsMacOS())
        {
            PlatformServices.Secrets = MacSecrets(Dispatcher.UIThread.CheckAccess);
        }
    }

    // The macOS form of stored keys (pull request K3), as Register gives it to
    // the core; public so that every runner tests it, not only a Mac
    // (MacKeychainTests). Every start opens an isolated session (the example,
    // a snapshot, a check mode) until the own library opens (W1a), so the
    // session-only protector is used and the keychain is never asked. W1a
    // changes this, and its test, when the own library opens.
    public static ISecretProtector MacSecrets(Func<bool> isInterfaceThread) =>
        MacKeychain.SecretsFor(isolatedSession: true, isInterfaceThread);

    // == Start-up reminder (#432, build 17, STARTREMINDER): the system notification ==
    // The system notification over the main window (INotifier, the target
    // map's row 97): on Windows today's balloon without Windows Forms
    // (WindowsNotifier), over the window's handle; on Linux and macOS none,
    // and the reminder shows in the notice strip only.
    public static INotifier? NotifierFor(Window window, bool isWindows)
    {
        ArgumentNullException.ThrowIfNull(window);
        return isWindows ? new WindowsNotifier(() => window.TryGetPlatformHandle()?.Handle ?? IntPtr.Zero) : null;
    }
}
