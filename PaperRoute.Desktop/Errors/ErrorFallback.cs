using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Errors;

namespace PaperRoute.Desktop.Errors;

// When "PaperRoute ran into a problem" itself cannot be shown (build 6 E1),
// the error path falls back to the no-window message's forms
// (NoWindowMessages): on Windows the system's own box, which needs no window
// toolkit, captioned "PaperRoute" as today's boxes were
// (Form1.ManuscriptPage.vb:1349-1376; ApplicationEvents.vb:70-78); on Linux
// and macOS the words on standard error. The question's box is today's: Yes
// keeps working, No closes; should even the box fail, keep working. Off
// Windows no question can be asked without a window, so the words go to
// standard error and PaperRoute keeps working, the safe way.
public static class ErrorFallback
{
    // Today's caption of both boxes.
    public const string Caption = "PaperRoute";

    // The plain question, with the main window as the box's owner when one is given.
    public static ErrorChoice Ask(string question, IntPtr owner)
    {
        try
        {
            if (OperatingSystem.IsWindows())
            {
                int answer = MessageBoxW(owner, question, Caption, MbYesNo | MbIconError | MbDefButton1);
                return answer == IdNo ? ErrorChoice.ClosePaperRoute : ErrorChoice.KeepWorking;
            }

            NoWindowMessages.For(windows: false, _ => { }, Console.Error)(question);
        }
        catch (Exception)
        {
            // Keep working.
        }

        return ErrorChoice.KeepWorking;
    }

    // The message alone: the box on Windows, standard error elsewhere. Never throws.
    public static void Tell(string message)
    {
        try
        {
            NoWindowMessages.For(OperatingSystem.IsWindows(), ShowBox, Console.Error)(message);
        }
        catch (Exception)
        {
            // Nothing is left to tell it with.
        }
    }

    private static void ShowBox(string message)
    {
        if (OperatingSystem.IsWindows())
        {
            _ = MessageBoxW(IntPtr.Zero, message, Caption, MbOk | MbIconError);
        }
    }

    private const uint MbOk = 0x0;
    private const uint MbYesNo = 0x4;
    private const uint MbIconError = 0x10;
    private const uint MbDefButton1 = 0x0;
    private const int IdNo = 7;

    [SupportedOSPlatform("windows")]
    [DllImport("user32.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
    private static extern int MessageBoxW(IntPtr owner, string text, string caption, uint type);
}
