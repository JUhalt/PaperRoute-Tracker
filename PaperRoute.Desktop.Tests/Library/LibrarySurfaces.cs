using Avalonia.Threading;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Library;

// The Library page's states in the harness's target catalog
// (TargetSurfaceCatalog, "Page/Library/Manuscripts"): the page as a visit
// shows it, made by the app's own shell and navigator, on the example and on
// a library with no manuscripts. Call on the interface thread.
internal static class LibrarySurfaces
{
    public static LibraryView Table(ILibrarySession session) => View(Visit(session));

    public static LibraryView Empty() => View(Visit(new MemorySession([], LargeLibraryFixture.Today)));

    // The Library page of the app's shell over the session, shown through
    // its navigator as the rail shows it.
    public static LibraryViewModel Visit(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        ShellViewModel shell = App.CreateShell(session);
        Task<bool> go = shell.Navigator.GoAsync(new PageRequest(PageKey.Library));
        Dispatcher.UIThread.RunJobs();
        if (!go.IsCompletedSuccessfully || !go.Result || shell.CurrentPage is not LibraryViewModel page)
        {
            throw new InvalidOperationException("The navigator did not show the Library page.");
        }

        return page;
    }

    private static LibraryView View(LibraryViewModel page) => new() { DataContext = page };
}
