using Avalonia.Threading;
using ManuscriptPipeline;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Platform;

// Everything this system supplies to the core, registered once at start-up
// before anything could read a stored key (start-up design 2.4, step 2), as
// Program.vb:44 registers WindowsPlatform today. On Windows that is today's
// WindowsPlatform, unchanged, so the new app and PaperRoute 1.0.x read each
// other's DPAPI keys. On macOS the key protector is registered (K3); the
// launcher and file identity keep the core's defaults there, and Linux keeps
// all three until its keyring pull request (K2 of build 6).
public static class DesktopPlatform
{
    public static void Register()
    {
        if (OperatingSystem.IsWindows())
        {
            WindowsPlatform.Register();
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
}
