using Avalonia.Controls;
using Avalonia.Layout;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Shell.Rail;

// The main window's rail as the tests show it alone (#420, build 5, RAILLOOK):
// the rail of a main window over the example, taken out of its window. The
// target catalog's "Window/Main" shows it expanded, with Online and with
// Working offline; the page host is shown by each page's own surface and the
// notice strip by the window parts', so the rail is what is left of the
// window's frame. The collapsed rail draws no text, which the sweeps of the
// catalog ask of every surface, so RailLookWindowTests sweeps it itself.
internal static class RailSurfaces
{
    // The sweep's window: wider than the rail, so it lies on the page's background.
    public const double Width = 400;

    // Expanded, with Online in green.
    public static Control Expanded(ILibrarySession? session) => Rail(session, collapsed: false, offline: false);

    // Expanded, with Working offline on its tint and a count on Deadlines.
    public static Control WorkingOffline(ILibrarySession? session) => Rail(session, collapsed: false, offline: true);

    // Collapsed to its icons, with Working offline and Deadlines' dot.
    public static Control Collapsed(ILibrarySession? session) => Rail(session, collapsed: true, offline: true);

    // Work offline is the process-wide gate's, so it is turned off again
    // when the rail leaves its window.
    private static Border Rail(ILibrarySession? session, bool collapsed, bool offline)
    {
        ArgumentNullException.ThrowIfNull(session);
        ShellViewModel shell = App.CreateShell(session);
        shell.Board.Render();
        var main = new MainWindow { DataContext = shell };
        Border rail = main.FindControl<Border>("Rail") ?? throw new InvalidOperationException("The main window has no rail.");
        ((Panel)rail.Parent!).Children.Remove(rail);
        rail.DataContext = shell;
        rail.HorizontalAlignment = HorizontalAlignment.Left;
        if (collapsed)
        {
            shell.ToggleRailCommand.Execute(null);
        }

        if (offline)
        {
            shell.SetWorkOfflineAsync(true).GetAwaiter().GetResult();
            shell.DeadlinesItem.Count = 3;
            rail.DetachedFromVisualTree += (_, _) => OnlineAccess.Configure(new OnlineServicesSettings());
        }

        return rail;
    }
}