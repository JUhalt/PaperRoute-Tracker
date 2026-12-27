using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.RouteMap;

// The Route section's target surface (TargetSurfaceCatalog), made as the
// shell makes the page and shown at the Route of the example's Pipeline
// manuscript with the most submissions, so its map, its badges and its
// waypoints of every kind on that record show.
internal static class RouteSurfaces
{
    public static ManuscriptPageView Route(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, _) = Show(session);
        return new ManuscriptPageView { DataContext = page };
    }

    // The example's Pipeline manuscript with the most submissions (then by title).
    public static Manuscript Routed(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        return session.Manuscripts
            .Where(item => item.Location == ManuscriptLocation.Pipeline && item.Submissions.Count > 0)
            .OrderByDescending(item => item.Submissions.Count)
            .ThenBy(item => item.Title, StringComparer.Ordinal)
            .FirstOrDefault()
            ?? throw new InvalidOperationException("The example has no Pipeline manuscript with a submission.");
    }

    public static (ManuscriptEditorViewModel Page, RouteSection Section) Show(ILibrarySession? session)
    {
        ShellViewModel shell = App.CreateShell(session ?? throw new InvalidOperationException("The manuscript page needs a library."));
        Manuscript paper = Routed(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(
            (shell.Navigator as Navigator ?? throw new InvalidOperationException("The shell's navigator is not the app's.")).Services);
        page.Shown(new PageRequest(PageKey.Manuscript, paper.Id, ManuscriptSectionKeys.Route));
        return (page, page.Sections.OfType<RouteSection>().Single());
    }
}
