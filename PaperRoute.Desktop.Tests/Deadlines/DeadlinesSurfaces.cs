using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Deadlines;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Deadlines;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Deadlines;

// The Deadlines page's states in the harness's target catalog
// (TargetSurfaceCatalog, "Page/Deadlines" and "Page/Deadlines/Postpone"): the
// page as a visit shows it, made by the app's own shell and navigator; and
// the same page with the date choices of Postpone open in its first
// reminder's row. Call on the interface thread.
internal static class DeadlinesSurfaces
{
    public static DeadlinesView Page(ILibrarySession session) => View(Visit(session));

    public static DeadlinesView Postponing(ILibrarySession session)
    {
        DeadlinesViewModel page = Visit(session);
        DeadlineRowViewModel row = page.Rows.FirstOrDefault(candidate => candidate.Kind == DeadlineKind.Reminder)
            ?? throw new InvalidOperationException("The library has no reminder to postpone.");
        page.OpenPostpone(row);
        return View(page);
    }

    // The Deadlines page of the app's shell over the session, shown through
    // its navigator as the rail shows it.
    public static DeadlinesViewModel Visit(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        ShellViewModel shell = App.CreateShell(session);
        Task<bool> go = shell.Navigator.GoAsync(new PageRequest(PageKey.Deadlines));
        Dispatcher.UIThread.RunJobs();
        if (!go.IsCompletedSuccessfully || !go.Result || shell.CurrentPage is not DeadlinesViewModel page)
        {
            throw new InvalidOperationException("The navigator did not show the Deadlines page.");
        }

        return page;
    }

    private static DeadlinesView View(DeadlinesViewModel page) => new() { DataContext = page };
}
