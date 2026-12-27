using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Errors;

// No home folder, or no usable OpenSSL, on Linux: a window says it where one
// can be shown; where none can, the sentence on standard error stays (the
// maintainer's answer of December 4, 2026, which overrules "a line on
// standard error elsewhere" for Linux; build 6 E1). The sentence always goes
// to standard error first, so a window that cannot open loses nothing. A
// window can be shown on Linux when the session names a display (X11's
// DISPLAY or Wayland's WAYLAND_DISPLAY) and the start is a person's: a check
// mode, which runs with no person (CI, scripts), never waits on a window, and
// neither does a command line that does not parse. Windows keeps the system
// box (NoWindowMessages); nothing was decided for macOS, which keeps standard
// error.
public static class WindowedMessages
{
    // The form for this process: the plain form given, with the window too
    // when one can be shown here.
    public static Action<string> ForThisProcess(Action<string> plain) =>
        For(plain, CanShowAWindow(OperatingSystem.IsLinux(), Environment.GetEnvironmentVariable, [.. Environment.GetCommandLineArgs().Skip(1)]), StartupMessageWindow.ShowInItsOwnApp);

    // The plain form alone, or the plain form and then the window. A window
    // that cannot be shown costs nothing: the sentence was already written.
    public static Action<string> For(Action<string> plain, bool canShowAWindow, Action<string> window)
    {
        ArgumentNullException.ThrowIfNull(plain);
        ArgumentNullException.ThrowIfNull(window);
        if (!canShowAWindow)
        {
            return plain;
        }

        return text =>
        {
            plain(text);
            try
            {
                window(text);
            }
            catch (Exception ex)
            {
                Console.Error.WriteLine("PaperRoute could not show this in a window: " + ex.GetType().Name);
            }
        };
    }

    // Linux, a display named, and a person's start.
    public static bool CanShowAWindow(bool linux, Func<string, string?> environment, IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(environment);
        ArgumentNullException.ThrowIfNull(args);
        return linux &&
            (!string.IsNullOrWhiteSpace(environment("DISPLAY")) || !string.IsNullOrWhiteSpace(environment("WAYLAND_DISPLAY"))) &&
            IsAPersonsStart(args);
    }

    // A command line that parses and names no check mode (DesktopStartupSteps.ModeOf).
    public static bool IsAPersonsStart(IReadOnlyList<string> args)
    {
        ArgumentNullException.ThrowIfNull(args);
        try
        {
            return TrialOptions.TryParse(args, out TrialOptions? options, out _) && DesktopStartupSteps.ModeOf(options) == StartupMode.Person;
        }
        catch (Exception)
        {
            return false;
        }
    }
}
