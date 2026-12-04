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
    public static Control? ViewFor(IPage page)
    {
        ArgumentNullException.ThrowIfNull(page);
        return page switch
        {
            PageBeingBuiltViewModel standIn => new PageBeingBuiltView { DataContext = standIn },
            ManuscriptStandInViewModel manuscript => new ManuscriptStandInView { DataContext = manuscript },
            _ => null,
        };
    }
}
