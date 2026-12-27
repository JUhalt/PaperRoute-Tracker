using PaperRoute.ViewModels.Board;

namespace PaperRoute.ViewModels.Shell;

// Where a page's button sits: among the rail's pages, at its foot, or nowhere
// (the manuscript page is reached from a card or history).
public enum RailPlace
{
    None,
    Pages,
    Foot,
}

// One page (shell design 2.1, 2.3): its key; its label; the name of its rail
// icon (RailGlyphs), or none off the rail; its Ctrl+digit, or none; where its
// button sits; whether it is kept (made once, then hidden and shown again,
// today's word, Form1.Shell.vb:12-18) or made afresh on each visit; and how
// it is made.
public sealed record PageCatalogRow(
    PageKey Key,
    string Label,
    string? Glyph,
    int? Digit,
    RailPlace Place,
    bool Kept,
    Func<ShellServices, IPage> Make);

// Pages as data (shell design 2.1): one row per page, in the rail's order.
// The rail, the Ctrl+digit keys and the tooltips read it, so a new page is
// one row and one view (2.3).
public sealed class PageCatalog
{
    private readonly Dictionary<PageKey, PageCatalogRow> _byKey;

    public PageCatalog(IEnumerable<PageCatalogRow> rows)
    {
        ArgumentNullException.ThrowIfNull(rows);
        Rows = [.. rows];
        _byKey = Rows.ToDictionary(row => row.Key);
    }

    // Build 5's pages (3.1 rows 6, 7, 13 and 16): today's six rail pages in
    // today's order with their Ctrl+digits (Form1.Shell.vb:230-249), the
    // manuscript page off the rail, and Settings at the rail's foot with no
    // shortcut, made afresh on each visit (#375). The Board is real; every
    // other page is a page being built, naming the issue that builds it (its
    // "built by" in the harness's target catalog), the manuscript page's a
    // stand-in of its own that shows the manuscript asked for (B10).
    //
    // One row per page, each under its own line "== <Page> (#issue) ==": the
    // build of a page replaces only the row under its line, keeping its key,
    // label, glyph, digit, place and Kept flag, so builds of two pages never
    // change the same lines.
    public static PageCatalog Standard { get; } = new(
    [
        // == Board (#423) ==
        new(PageKey.Board, "Board", "Board", 1, RailPlace.Pages, Kept: true,
            services => new BoardViewModel(services.Session, services.Debouncer, services.Dispatcher) { Interactions = services.Interactions, Navigator = services.Navigator }),

        // == Library (#430) ==
        new(PageKey.Library, "Library", PageKey.Library.Name, 2, RailPlace.Pages, Kept: true, services => new Library.LibraryViewModel(services)),

        // == Journals (#431) ==
        new(PageKey.Journals, "Journals", PageKey.Journals.Name, 3, RailPlace.Pages, Kept: true, services => new Journals.JournalsViewModel(services)),

        // == Deadlines (#432) ==
        new(PageKey.Deadlines, "Deadlines", PageKey.Deadlines.Name, 4, RailPlace.Pages, Kept: true, services => new Deadlines.DeadlinesViewModel(services)),

        // == Insights (#433) ==
        new(PageKey.Insights, Insights.InsightsWords.PageTitle, PageKey.Insights.Name, 5, RailPlace.Pages, Kept: true, services => new Insights.InsightsViewModel(services)),

        // == Import & Export (#434) ==
        new(PageKey.ImportExport, ImportExport.ImportExportViewModel.PageTitle, PageKey.ImportExport.Name, 6, RailPlace.Pages, Kept: true, services => new ImportExport.ImportExportViewModel(services)),

        // == Manuscript (#424) ==
        // The manuscript page, off the rail, reached from a card or history:
        // the page's frame with its sections (#424, V1a). Kept, as today's.
        new(PageKey.Manuscript, "Manuscript", null, null, RailPlace.None, Kept: true,
            services => ManuscriptPage.ManuscriptEditorViewModel.ForShell(services)),

        // == Settings (#435) ==
        new(PageKey.Settings, "Settings", "Settings", null, RailPlace.Foot, Kept: false,
            services => new Settings.SettingsPageViewModel(services)),
    ]);

    public IReadOnlyList<PageCatalogRow> Rows { get; }

    // The row of a page; a key the catalog does not hold is a mistake in code.
    public PageCatalogRow Find(PageKey key) =>
        _byKey.TryGetValue(key, out PageCatalogRow? row)
            ? row
            : throw new ArgumentException($"The page catalog has no page {key}.", nameof(key));

    // A page on the rail draws the icon of its key's name.
    private static PageCatalogRow BeingBuilt(PageKey key, string label, int? digit, RailPlace place, string issue, bool kept = true) =>
        new(key, label, place == RailPlace.None ? null : key.Name, digit, place, kept, _ => new PageBeingBuiltViewModel(label, issue));
}
