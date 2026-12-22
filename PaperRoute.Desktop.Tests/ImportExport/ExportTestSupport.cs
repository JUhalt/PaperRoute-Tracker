using Avalonia.Controls;
using ClosedXML.Excel;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ImportExport;

// The system's save picker of the exports, answered as a test says (#434,
// build 19, EXPORT): the path chosen (null: Cancel), or a failure of the
// picker itself; each picker asked for is recorded.
internal sealed class ExportDialogs : IWindowDialogs
{
    public string? Chosen { get; set; }

    public Exception? Fails { get; set; }

    public List<ExportPicker> Asked { get; } = [];

    public Task<string?> ChooseExportFileAsync(ExportPicker picker)
    {
        Asked.Add(picker);
        return Fails is { } fails ? Task.FromException<string?>(fails) : Task.FromResult(Chosen);
    }
}

// The Import & Export page over a library in memory, as the shell makes it:
// from the standard catalog's row, through a navigator, after the Board, with
// its notices recorded and its pickers answered by the test.
internal sealed class ExportHarness
{
    public ExportHarness(MemorySession session, ExportDialogs? dialogs = null)
    {
        Session = session;
        Dialogs = dialogs ?? new ExportDialogs();
        Log = new DialogLog(Dialogs);
        Navigator = new Navigator(PageCatalog.Standard, session, Log, Dispatcher, new ManualDebouncer());
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.ImportExport)).GetAwaiter().GetResult(), "Import & Export did not show.");
        Page = Navigator.CurrentPage as ImportExportViewModel
            ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Import & Export page.");
    }

    public MemorySession Session { get; }

    public ExportDialogs Dialogs { get; }

    public DialogLog Log { get; }

    // The work the page posts, run when a test says (RunAll).
    public QueuedUiDispatcher Dispatcher { get; } = new();

    public Navigator Navigator { get; }

    public ImportExportViewModel Page { get; }

    public ExportPanelViewModel Panel => Page.ExportPanel ?? throw new AssertFailedException("The Export panel is not open.");

    public ExportPanelViewModel Open(ExportPanelKind kind)
    {
        (kind switch
        {
            ExportPanelKind.BibTeX => Page.OpenBibTeXCommand,
            ExportPanelKind.Ris => Page.OpenRisCommand,
            _ => Page.OpenPublicationCommand,
        }).Execute(null);
        return Panel;
    }
}

// A small library for the export tests: each shelf and the stages the scopes
// tell apart, with publication details on the published records, the
// authors as legacy text on one and from the author library on another.
internal static class ExportLibrary
{
    public static MemorySession Session(LibraryKind kind = LibraryKind.Own)
    {
        var person = new AuthorRecord { Id = Guid.NewGuid(), GivenName = "Ada", FamilyName = "Lovelace" };
        var authors = new AuthorLibraryData();
        authors.Authors.Add(person);

        Manuscript published = Papers.Paper("Alpha Results", PaperStage.Published, ManuscriptLocation.Published, "Journal of Alpha");
        published.Metadata.PublishedDate = new DateTime(2025, 3, 1);
        published.Metadata.Volume = "12";
        published.Metadata.Doi = "10.1234/alpha";
        published.WorkType = WorkType.JournalArticle;
        published.Authors.Add(new ManuscriptAuthor { AuthorId = person.Id });

        Manuscript accepted = Papers.Paper("beta Accepted", PaperStage.Accepted, ManuscriptLocation.Pipeline, "Beta Letters");
        Manuscript inPress = Papers.Paper("Epsilon & <In Press>", PaperStage.InPress, ManuscriptLocation.Pipeline, "Epsilon Review");
        inPress.Metadata.PublishedDate = new DateTime(2026, 1, 15);
        Manuscript draft = Papers.Paper("Gamma Draft");
        draft.CoAuthors = "Smith, J.; Jones, K.";
        Manuscript filed = Papers.Paper("Delta Filed", PaperStage.Draft, ManuscriptLocation.FileDrawer);
        Manuscript older = Papers.Paper("Zeta Earlier Work", PaperStage.Published, ManuscriptLocation.Published, "Zeta Annals");
        older.Metadata.PublishedDate = new DateTime(2019, 6, 1);

        return new MemorySession([published, accepted, inPress, draft, filed, older], Papers.Today, authorLibrary: authors) { Kind = kind };
    }

    // The records as an export reads them, so a test can say none changed.
    public static string Fingerprint(ILibrarySession session) =>
        string.Join("|", session.Manuscripts.Select(record =>
            record.Id + ";" + record.Title + ";" + record.CurrentStage + ";" + record.Location + ";" + record.Metadata.PublishedDate + ";" + record.Authors.Count));
}

// Reads a workbook back as text: each sheet's name, whether it shows, and
// each cell that holds something, with its address, so two workbooks with
// the same contents read the same whatever their files' time stamps.
internal static class Workbooks
{
    public static string Read(string path)
    {
        using var workbook = new XLWorkbook(path);
        var lines = new List<string>();
        foreach (IXLWorksheet sheet in workbook.Worksheets)
        {
            lines.Add("== " + sheet.Name + " " + sheet.Visibility);
            foreach (IXLCell cell in sheet.CellsUsed())
            {
                lines.Add(cell.Address.ToStringRelative() + "=" + cell.Value.ToString(System.Globalization.CultureInfo.InvariantCulture));
            }
        }

        return string.Join(Environment.NewLine, lines);
    }
}

// The page with its Export panel open, as the surface catalog makes it.
internal static class ExportSurfaces
{
    public static Control Publication(ILibrarySession? session) => Opened(session, page => page.OpenPublicationCommand);

    public static Control BibTeX(ILibrarySession? session) => Opened(session, page => page.OpenBibTeXCommand);

    private static Desktop.ImportExport.ImportExportView Opened(ILibrarySession? session, Func<ImportExportViewModel, System.Windows.Input.ICommand> command)
    {
        ImportExportViewModel page = ImportExportSurfaces.Model(session ?? throw new InvalidOperationException("The Export panel needs a library."));
        command(page).Execute(null);
        if (page.ExportPanel is null)
        {
            throw new InvalidOperationException("The catalog's Export panel did not open.");
        }

        return new Desktop.ImportExport.ImportExportView { DataContext = page };
    }
}
