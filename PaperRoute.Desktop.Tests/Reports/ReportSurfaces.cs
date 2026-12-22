using PaperRoute.Desktop.Insights;
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Tests.Insights;
using PaperRoute.Desktop.Tests.RouteMap;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Route;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Reports;

// The report panel's two states in the harness's target catalog
// (TargetSurfaceCatalog, "Part/Report"; #433, build 18, REPORT): the
// Pipeline Report open on the Insights page, and the Route Report open in
// the Route section of the example's Pipeline manuscript with the most
// submissions, each made as the app makes it. Call on the interface thread.
internal static class ReportSurfaces
{
    public static InsightsView Pipeline(ILibrarySession? session)
    {
        InsightsViewModel page = InsightsSurfaces.Visit(session ?? throw new InvalidOperationException("Part/Report needs a library."));
        page.OpenPipelineReportCommand.Execute(null);
        if (!page.HasReport)
        {
            throw new InvalidOperationException("Pipeline Report... opened no panel.");
        }

        return new InsightsView { DataContext = page };
    }

    public static ManuscriptPageView Route(ILibrarySession? session)
    {
        (ManuscriptEditorViewModel page, RouteSection section) = RouteSurfaces.Show(session);
        if (!section.OpenReport())
        {
            throw new InvalidOperationException("The Route section opened no report.");
        }

        return new ManuscriptPageView { DataContext = page };
    }
}
