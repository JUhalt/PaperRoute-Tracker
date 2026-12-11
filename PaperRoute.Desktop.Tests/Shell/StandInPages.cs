using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// Pages being built of the tests' own, for the tests of the shell (the rail,
// the window's keys, where the keyboard lands, the page host): the standard
// catalog with every page but the Board made a page being built, each naming
// the issue that builds its page, so those tests keep their meaning while the
// real pages are built. Settings is still made afresh on each visit. A test
// may give some pages of its own (FakePage). The real pages are held to the
// shell's rules by the data-driven tests (PageCatalogTests,
// ShellWindowTests.EveryRailPageOpensItsPage, WindowKeyTests).
internal static class StandInPages
{
    // The issue that builds each page but the Board: its "built by" in
    // Parity/target-surfaces.tsv.
    public static IReadOnlyDictionary<PageKey, string> Issues { get; } = new Dictionary<PageKey, string>
    {
        [PageKey.Library] = "#430",
        [PageKey.Journals] = "#431",
        [PageKey.Deadlines] = "#432",
        [PageKey.Insights] = "#433",
        [PageKey.ImportExport] = "#434",
        [PageKey.Manuscript] = "#424",
        [PageKey.Settings] = "#435",
    };

    // The standard catalog's rows, keys, labels, digits, places and Kept
    // flags, every page but the Board a page being built.
    public static PageCatalog Catalog() => With(new Dictionary<PageKey, IPage>());

    // The same, with the test's own pages for the keys it gives.
    public static PageCatalog With(IReadOnlyDictionary<PageKey, IPage> pages)
    {
        ArgumentNullException.ThrowIfNull(pages);
        return new PageCatalog(PageCatalog.Standard.Rows.Select(row =>
            row.Key == PageKey.Board ? row
            : pages.TryGetValue(row.Key, out IPage? page) ? row with { Make = _ => page }
            : row with { Make = _ => new PageBeingBuiltViewModel(row.Label, Issues[row.Key]) }));
    }

    // The issue a stand-in names, or null for a page that is built: a page
    // being built, or the manuscript page's own stand-in until #424 removes it.
    public static string? IssueOf(IPage page) => page switch
    {
        PageBeingBuiltViewModel standIn => standIn.Issue,
        ManuscriptStandInViewModel manuscript => manuscript.Issue,
        _ => null,
    };
}
