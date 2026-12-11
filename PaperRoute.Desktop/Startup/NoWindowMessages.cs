using System.Runtime.InteropServices;
using System.Runtime.Versioning;

namespace PaperRoute.Desktop.Startup;

// The no-window message (start-up design 2.4 step 4, section 7; target
// map:377): what start-up shows when it must stop before any window can
// exist. On Windows the system's own message box (user32 MessageBoxW, which
// needs no window toolkit); on Linux and macOS the same words on standard
// error, as .NET has no system box to call there without one. The sequence
// then exits with code 1, or 4 when Linux has no usable OpenSSL
// (StartupSequence).
public static class NoWindowMessages
{
    // The box's title: the app cannot start, as the failure window says.
    public const string Title = "PaperRoute could not start";

    // The form this system gets; on Linux, where a window can be shown, the
    // window too (WindowedMessages; #421, build 6, ERRORS).
    public static Action<string> ForThisSystem() =>
        Errors.WindowedMessages.ForThisProcess(For(OperatingSystem.IsWindows(), ShowBox, Console.Error));

    // The form for a system, Windows or not: the box, or the line on error.
    public static Action<string> For(bool windows, Action<string> box, TextWriter error)
    {
        ArgumentNullException.ThrowIfNull(box);
        ArgumentNullException.ThrowIfNull(error);
        return windows
            ? box
            : text =>
            {
                error.WriteLine(text);
                error.Flush();
            };
    }

    // The Windows form: a plain box with an OK button and the error icon,
    // owned by no window, which blocks until the person closes it.
    public static void ShowBox(string text)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = MessageBoxW(IntPtr.Zero, text, Title, MbOk | MbIconError);
        }
    }

    private const uint MbOk = 0x0;
    private const uint MbIconError = 0x10;

    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
