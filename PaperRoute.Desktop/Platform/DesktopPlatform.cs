using Avalonia.Threading;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Platform;

// Everything this system supplies to the core, registered once at start-up
// before anything could read a stored key (start-up design 2.4, step 2), as
// Program.vb:44 registers WindowsPlatform today. On Windows that is today's
// WindowsPlatform, unchanged, so the new app and PaperRoute 1.0.x read each
// other's DPAPI keys. On Linux it is the key protector for the session
// (SecretServiceKeyring.ProtectorForSession, pull request K2 of build 6).
// macOS keeps the core's defaults until its keychain pull request (K3).
internal static class DesktopPlatform
{
    // Every session this program starts today is isolated: the example, or a
    // read-only snapshot (until W1a, nothing opens the person's own library).
    // So on Linux the keys of a run live only in that run, and the keyring is
    // never asked. W1a passes false for the person's own library.
    public static void Register() => Register(isolatedSession: true);

    public static void Register(bool isolatedSession)
    {
        if (OperatingSystem.IsWindows())
        {
            WindowsPlatform.Register();
        }
        else if (OperatingSystem.IsLinux())
        {
            PlatformServices.Secrets = SecretServiceKeyring.ProtectorForSession(isolatedSession, () => Dispatcher.UIThread.CheckAccess());
        }
    }
}
