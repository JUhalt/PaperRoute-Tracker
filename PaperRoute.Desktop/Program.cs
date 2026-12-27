using Avalonia;
using PaperRoute.Desktop.Platform;
using PaperRoute.Desktop.Startup;
using PaperRoute.ViewModels.Startup;
using Velopack;

namespace PaperRoute.Desktop;

internal static class Program
{
    // Velopack first, as in today's Program.vb:39 (start-up design 2.4, step
    // 0; MainCallsVelopackFirst): it may answer an install, update or
    // uninstall hook named by its own first argument (only Velopack's
    // installer passes one), or, inside an installed copy, apply a downloaded
    // update, and end the process. Otherwise it writes a few lines to its own
    // log and returns. It comes before the command line is read, so
    // Velopack's own arguments never reach the options step.
    //
    // Then start-up, in today's order, as one class (StartupSequence, build 6
    // Q1 and I3) over the real steps (DesktopStartupSteps): the command line,
    // the platform's parts, the session, the data root, error reports, the
    // hold on the library, then the app or, for a second copy, the request to
    // come forward. Nothing stands between the two statements.
    [STAThread]
    public static int Main(string[] args)
    {
        VelopackApp.Build().Run();
        return StartupSequence.Run(args, new DesktopStartupSteps());
    }

    // == Unexpected errors and SIGTERM (#421, build 6, ERRORS): nothing may stand between the two statements above ==

    // Used by the XAML previewer, which skips Main: the App it builds has no
    // session and touches no storage (d1 3.1). No developer tools (d1 2.2).
    // Velopack has not run there, so its window keeps Avalonia's own class.
    public static AppBuilder BuildAvaloniaApp() => Configure(AppBuilder.Configure<App>());

    // Every start's builder. Inside an AppImage the window's X11 class is the
    // package id, the StartupWMClass of the desktop entry vpk writes (release
    // design 2.7, build 22 / PK1c; X11WindowClass); elsewhere nothing is
    // passed and Avalonia's own class, the entry assembly's name, stays.
    internal static AppBuilder Configure(AppBuilder builder) => Configure(builder, X11WindowClass.ForThisProcess());

    internal static AppBuilder Configure(AppBuilder builder, string? windowClass)
    {
        builder = builder
            .UsePlatformDetect()
            .UsePaperRouteFonts()
            .LogToTrace();
        return windowClass is null ? builder : builder.With(new X11PlatformOptions { WmClass = windowClass });
    }
}
