using Avalonia.Threading;
using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Insights;

// The Insights page's states in the harness's target catalog
// (TargetSurfaceCatalog, "Page/Insights"): the page as a visit shows it, on
// Your Journals, on Your Routes and on the Route Map, and over a library
// with no manuscripts, each made by the app's own shell and navigator. Call
// on the interface thread.
internal static class InsightsSurfaces
{
    public static InsightsView Journals(ILibrarySession session) => View(Visit(session));

    public static InsightsView Routes(ILibrarySession session)
    {
        InsightsViewModel page = Visit(session);
        page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        return View(page);
    }

    public static InsightsView Map(ILibrarySession session)
    {
        InsightsViewModel page = Visit(session);
        page.SelectedViewIndex = InsightsViewModel.MapIndex;
        return View(page);
    }

    public static InsightsView Empty() => View(Visit(new MemorySession([], LargeLibraryFixture.Today)));

    // The Insights page of the app's shell over the session, shown through
    // its navigator as the rail shows it.
    public static InsightsViewModel Visit(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        ShellViewModel shell = App.CreateShell(session);
        Task<bool> go = shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Insights));
        Dispatcher.UIThread.RunJobs();
        if (!go.IsCompletedSuccessfully || !go.Result || shell.CurrentPage is not InsightsViewModel page)
        {
            throw new InvalidOperationException("The navigator did not show the Insights page.");
        }

        return page;
    }

    private static InsightsView View(InsightsViewModel page) => new() { DataContext = page };
}
