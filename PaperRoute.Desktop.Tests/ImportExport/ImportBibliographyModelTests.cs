using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Import BibTeX / RIS... on the Import & Export page (#434, build 19,
// IMPORTBIB; target map row 40), beside 1.0.x's command
// (Form1.Bibliography.vb:10-34): its row and words, the picker before the
// panel, the review in the page, the import, and where it is off and why.
// The library is in memory; the picker and the file's text are the test's.
[TestClass]
public sealed class ImportBibliographyModelTests
{
    [TestMethod]
    public void TheRowIsBuiltWithTodaysWords()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        ImportExportViewModel page = new ImportBibliographyHarness(session).Page;
        ImportExportRow row = page.ImportBibliographyRow;
        Assert.AreEqual("Import BibTeX / RIS...", row.Text);
        Assert.AreEqual("Records from a reference manager. You review each record first; likely duplicates start unchecked.", row.Description);
        Assert.AreEqual("ImportExport.ImportBibliography", row.AutomationId);
        Assert.IsTrue(row.IsBuilt && row.WhyOff.Length == 0 && row.Command.CanExecute(null), row.WhyOff);
        Assert.AreSame(row, page.Sections.SelectMany(section => section.Rows).Single(item => item.AutomationId == "ImportExport.ImportBibliography"), "The row is not in the page's list.");
        Assert.AreEqual("Import BibTeX or RIS", BibliographyImportSource.PickerTitle);
        CollectionAssert.AreEqual(
            new[] { "Bibliography files: *.bib *.ris", "BibTeX: *.bib", "RIS: *.ris", "All files: *.* *" },
            BibliographyImportSource.PickerTypes.Select(type => type.Name + ": " + string.Join(" ", type.Patterns)).ToArray());
    }

    // The picker first; with a file, the panel takes the place of the
    // commands and the file is read at once; the import adds the checked
    // records, says so in the window's line, and the commands come back.
    [TestMethod]
    public void AChosenFileIsReviewedInThePageAndImported()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportBibliographyHarness(session);
        string? openedBy = null;
        harness.Page.Stage.Closed += (_, e) => openedBy = e.OpenedBy;
        StageViewModel panel = harness.OpenToReview();

        Assert.AreEqual(1, harness.Dialogs.Asked);
        Assert.IsFalse(harness.Page.AreCommandsShown, "The commands stayed beside the panel.");
        Assert.AreEqual("Import BibTeX", panel.Texts.Title);
        CollectionAssert.AreEqual(new[] { true, false, true }, panel.Review!.Rows.Select(row => row.IsChecked).ToArray());
        Assert.HasCount(2, session.Library, "Reading the file changed the library.");

        harness.Press(panel.ApplyCommand);
        harness.WaitFor(() => !harness.Page.Stage.IsOpen, panel.StatusLine);
        Assert.StartsWith("Bibliography import complete. Imported: 2. Duplicates skipped: 0. Reusable authors created: 1.", harness.Log.Last);
        Assert.EndsWith(" A copy of your library from before this import is in: data/backups", harness.Log.Last);
        Assert.IsTrue(harness.Page.AreCommandsShown);
        Assert.AreEqual("ImportExport.ImportBibliography", openedBy, "The panel does not name the command the keyboard returns to.");
        CollectionAssert.AreEquivalent(
            new[] { "Something Else", ImportSamples.HeldTitle, "A New Finding", "A Working Paper" },
            session.Library.Select(record => record.Title).ToArray());
        Assert.HasCount(1, session.ImportsAsked);
    }

    [TestMethod]
    public void CancelInThePickerOpensNothing()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportBibliographyHarness(session, chosen: null);
        harness.Press(harness.Page.ImportBibliographyCommand);
        Assert.AreEqual(1, harness.Dialogs.Asked);
        Assert.IsFalse(harness.Page.Stage.IsOpen);
        Assert.IsEmpty(harness.Log.Notices);
        Assert.HasCount(2, session.Library);
    }

    [TestMethod]
    public void CancelInTheReviewImportsNothing()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportBibliographyHarness(session, "refs.ris", ImportSamples.Ris);
        StageViewModel panel = harness.OpenToReview();
        Assert.AreEqual("Import RIS", panel.Texts.Title);
        Assert.AreEqual("Cancel", panel.CloseLabel);
        harness.Press(panel.CloseCommand);
        Assert.IsFalse(harness.Page.Stage.IsOpen);
        Assert.IsEmpty(harness.Log.Notices);
        Assert.IsEmpty(session.ImportsAsked);
        Assert.HasCount(2, session.Library);
    }

    // A read-only library and one at work offer no import and say why, in
    // the rule's own words; the picker is not asked for.
    [TestMethod]
    public void AReadOnlyLibraryAndABusyOneOfferNoImportAndSayWhy()
    {
        using MemorySession readOnly = ImportBibliographyHarness.Library(writable: false);
        var harness = new ImportBibliographyHarness(readOnly);
        ImportExportRow row = harness.Page.ImportBibliographyRow;
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, row.WhyOff);
        Assert.IsFalse(row.Command.CanExecute(null));
        harness.Press(harness.Page.ImportBibliographyCommand);
        Assert.AreEqual(0, harness.Dialogs.Asked, "A library that cannot be saved asked for a file.");
        Assert.IsFalse(harness.Page.Stage.IsOpen);

        using MemorySession session = ImportBibliographyHarness.Library();
        harness = new ImportBibliographyHarness(session);
        row = harness.Page.ImportBibliographyRow;
        session.SetWorking(true);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(LibrarySaveReport.SavingText, row.WhyOff);
        Assert.IsFalse(row.Command.CanExecute(null));
        harness.Press(harness.Page.ImportBibliographyCommand);
        Assert.AreEqual(0, harness.Dialogs.Asked, "A library at work asked for a file.");
        session.SetWorking(false);
        harness.Dispatcher.RunAll();
        Assert.AreEqual(string.Empty, row.WhyOff);
        Assert.IsTrue(row.Command.CanExecute(null), "The command stayed off after the work.");
    }

    // Library work that began while the picker was open: no panel, and the
    // window's line says why.
    [TestMethod]
    public void WorkThatBeganWhileThePickerWasOpenHoldsTheImport()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportBibliographyHarness(session);
        harness.Dialogs.WhileOpen = () => session.IsWorking = true;
        harness.Press(harness.Page.ImportBibliographyCommand);
        Assert.IsFalse(harness.Page.Stage.IsOpen);
        Assert.AreEqual(LibrarySaveReport.SavingText, harness.Log.Last);
    }

    // The chip pressed again while a review waits on the page: no file is
    // asked for that would be dropped unsaid; the review shows as it was
    // left, and the window's line says why.
    [TestMethod]
    public void TheChipLeadsBackToAReviewThatWaits()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportBibliographyHarness(session);
        StageViewModel panel = harness.OpenToReview();
        panel.Review!.Rows[0].IsChecked = false;
        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        harness.Dialogs.Chosen = "another.ris";
        harness.Press(((BoardViewModel)harness.Navigator.CurrentPage!).ImportBibliographyCommand);

        Assert.AreSame(harness.Page, harness.Navigator.CurrentPage);
        Assert.AreEqual(1, harness.Dialogs.Asked, "A file was asked for that the page could not take.");
        Assert.AreEqual("Import BibTeX is still open on this page. Finish it or close it before you choose another file.", harness.Log.Last);
        Assert.AreSame(panel, harness.Panel, "The review that waited is gone.");
        Assert.AreEqual(StageStep.Review, panel.Step);
        Assert.IsFalse(panel.Review.Rows[0].IsChecked, "The choice was lost.");

        // Closed, the page takes the other file.
        harness.Press(panel.CloseCommand);
        Assert.AreEqual("Import RIS", harness.OpenToReview().Texts.Title);
    }

    // Not every system's picker holds the window: a panel that began to run
    // meanwhile stays, and the file is not dropped unsaid.
    [TestMethod]
    public void APanelThatBeganWhileThePickerWasOpenStays()
    {
        using MemorySession session = ImportBibliographyHarness.Library();
        var harness = new ImportBibliographyHarness(session);
        harness.Dialogs.WhileOpen = () =>
        {
            var other = new ViewModels.Stage.Adapters.ImportReviewStage(
                session,
                new BibliographyImportSource("first.ris", _ => ImportSamples.Ris),
                new ViewModels.Stage.Doors.LibraryImportDoor(session));
            Assert.IsTrue(harness.Page.Stage.Open(other, "other"));
            harness.Panel.RunCommand.Execute(null);
        };
        harness.Press(harness.Page.ImportBibliographyCommand);
        Assert.AreEqual("Import RIS", harness.Panel.Texts.Title);
        Assert.AreEqual(ImportExportViewModel.StillOpen("Import RIS"), harness.Log.Last);
    }

    // The welcome's chip (Form1.Welcome.vb:126): the page, then the same
    // command; on a library that cannot be saved, the page alone, whose row
    // says why.
    [TestMethod]
    public void TheWelcomeChipOpensThePageAndStartsTheImport()
    {
        using var session = new MemorySession([], Papers.Today, authorLibrary: new AuthorLibraryData()) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own };
        session.Writable();
        var dialogs = new BibliographyDialogs { Chosen = "refs.ris" };
        var log = new DialogLog(dialogs);
        var navigator = new Navigator(PageCatalog.Standard, session, log, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        var board = (BoardViewModel)navigator.CurrentPage!;
        var ui = new Stage.InterfaceThread();

        // The page is made by the chip, so the file's text is the real
        // file's: a path that is not there, which the panel says.
        ui.Do(() => board.ImportBibliographyCommand.Execute(null));
        var page = navigator.CurrentPage as ImportExportViewModel;
        Assert.IsNotNull(page, "The chip did not open Import & Export.");
        Assert.AreEqual(1, dialogs.Asked);
        StageViewModel panel = page.Stage.Panel ?? throw new AssertFailedException("The chip did not start the import.");
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, Stage.StageMachineTests.Limit), panel.StatusLine);
        Assert.StartsWith("PaperRoute could not import the bibliography file.", panel.StatusLine.Replace(StageViewModel.StoppedEarlyStart, string.Empty, StringComparison.Ordinal));
        Assert.IsEmpty(session.Library);

        session.Writable(false);
        Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        ui.Do(() => ((BoardViewModel)navigator.CurrentPage!).ImportBibliographyCommand.Execute(null));
        Assert.IsInstanceOfType<ImportExportViewModel>(navigator.CurrentPage);
        Assert.AreEqual(1, dialogs.Asked, "A library that cannot be saved asked for a file.");
    }
}
