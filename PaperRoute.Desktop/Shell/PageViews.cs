using Avalonia.Controls;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Shell;

// The one map from a page's view model to its view (shell design 2.1 and
// 2.3): a new page is one catalog row and one line here. The Board has none:
// its view is declared inside the page host in MainWindow.axaml, so the
// Board's tests and the measurement find it by name.
public static class PageViews
{
    // A new view for the page, its data context the page; null for the
    // Board and for a page with no view here, which the host then shows as
    // nothing (ShellWindowTests.EveryRailPageOpensItsPage holds every page
    // of the catalog to a view).
    //
    // Each page puts its one arm under its own line "== <Page> (#issue) ==",
    // XViewModel page => new XView { DataContext = page }, so builds of two
    // pages never change the same lines. The stand-ins' arms stay first.
    public static Control? ViewFor(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page switch
        {
            PageBeingBuiltViewModel standIn => new PageBeingBuiltView { DataContext = standIn },

            // == Library (#430) ==
            PaperRoute.ViewModels.Library.LibraryViewModel library => new PaperRoute.Desktop.Library.LibraryView { DataContext = library },

            // == Journals (#431) ==
            PaperRoute.ViewModels.Journals.JournalsViewModel journals => new PaperRoute.Desktop.Journals.JournalsView { DataContext = journals },

            // == Deadlines (#432) ==
            PaperRoute.ViewModels.Deadlines.DeadlinesViewModel deadlines => new PaperRoute.Desktop.Deadlines.DeadlinesView { DataContext = deadlines },

            // == Insights (#433) ==
            PaperRoute.ViewModels.Insights.InsightsViewModel insights => new PaperRoute.Desktop.Insights.InsightsView { DataContext = insights },

            // == Import & Export (#434) ==
            ViewModels.ImportExport.ImportExportViewModel importExport => new ImportExport.ImportExportView { DataContext = importExport },

            // == Manuscript (#424) ==
            ViewModels.ManuscriptPage.ManuscriptEditorViewModel manuscript => new ManuscriptPage.ManuscriptPageView { DataContext = manuscript },

            // == Settings (#435) ==
            PaperRoute.ViewModels.Settings.SettingsPageViewModel settings => new PaperRoute.Desktop.Settings.SettingsPageView { DataContext = settings },

            _ => null,
        };
    }
}
