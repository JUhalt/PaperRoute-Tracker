using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.ImportExport;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Import BibTeX / RIS in the real window, headless (#434, build 19,
// IMPORTBIB): on the example written to the test's own temporary folder, the
// command pressed from the keyboard, the picker answered by the test (no
// real file dialog opens), the file read from that folder, the review's
// parts found, the import made from the keyboard, saved, and read back from
// the disk; Cancel; a file with no record; and the welcome's chip.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ImportBibliographyViewTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialImportBibView-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(_root, "in"));
        LargeLibraryFixture.WriteExample(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // The whole of it by keyboard: the command, the review with the keyboard
    // on its first record, that record cleared, Enter; the keyboard is back
    // on the command, the window's line says what was imported, and a second
    // session reads it from the disk.
    [TestMethod]
    public void TheImportRunsFromTheKeyboardAndIsReadBackFromTheDisk()
    {
        string held = string.Empty;
        int count = 0;
        string line = Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            held = session.Manuscripts[0].Title;
            count = session.Manuscripts.Count;
            string file = Write("refs.bib", ImportSamples.Bib.Replace("Another Name for It", held, StringComparison.Ordinal));
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            var dialogs = new BibliographyDialogs { Chosen = file };
            board.Shell.WindowDialogs = dialogs;
            ImportExportView view = Visit(board);
            Button command = Command(view);
            Assert.IsTrue(command.IsEffectivelyEnabled, Page(board).ImportBibliographyRow.WhyOff);
            command.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Assert.AreEqual(1, dialogs.Asked, "The picker was not asked for once.");
            StageViewModel model = Page(board).Stage.Panel ?? throw new AssertFailedException("The panel did not open.");
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
            Settle();

            // The review is in the page, in place of the commands, with 1.0.x's words.
            StagePanel panel = view.FindControl<StagePanel>("StagePanel")!;
            Assert.IsTrue(panel.IsEffectivelyVisible && !view.FindControl<ItemsControl>("ImportExportSections")!.IsEffectivelyVisible, "The panel is not in place of the commands.");
            Assert.AreEqual("Import BibTeX", panel.FindControl<TextBlock>("StageHeading")!.Text);
            Assert.StartsWith("Review the parsed bibliography records before importing.", panel.FindControl<TextBlock>("StageLead")!.Text);
            Assert.AreEqual("Records to import", panel.FindControl<TextBlock>("ListLabel")!.Text);
            StageUseList list = panel.FindControl<StageUseList>("ReviewList")!;
            Assert.AreEqual("Records to import", AutomationProperties.GetName(list));
            CheckBox option = Option(panel);
            Assert.IsTrue(option.IsEffectivelyVisible && option.IsChecked == true);
            Assert.AreEqual("Import records with publication metadata as Published", option.Content);
            Assert.AreEqual(
                ("Select All New", "Select None", "Import Selected", "Back", "Cancel"),
                (panel.FindControl<Button>("SelectAllButton")!.Content, panel.FindControl<Button>("SelectNoneButton")!.Content,
                 panel.FindControl<Button>("ApplyButton")!.Content, panel.FindControl<Button>("BackButton")!.Content, panel.FindControl<Button>("CloseReviewButton")!.Content));
            CollectionAssert.AreEqual(new[] { true, false, true }, model.Review!.Rows.Select(row => row.IsChecked).ToArray());
            string shown = BoardWindow.ShownText(panel);
            Assert.Contains("[Duplicate] 2020 — " + held, shown);
            Assert.Contains("DUPLICATE: Title already exists in PaperRoute.", shown);
            Assert.Contains("Authors: 2  ·  Journal / outlet: Journal of Tests  ·  Published: 2021-01-01  ·  Source type: article", shown);

            // The keyboard is on the first record: cleared, it is not imported.
            Assert.AreSame(model.Review.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}.");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "importbib-review", TestContext);
            board.Press(Key.Space);
            Assert.IsFalse(model.Review.Rows[0].IsChecked, "Space did not clear the record.");
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(Command(view), board.Focused(), "The keyboard is not back on the command.");
            Assert.IsTrue(view.FindControl<ItemsControl>("ImportExportSections")!.IsEffectivelyVisible, "The commands did not come back.");
            return board.Shell.Notice;
        });

        Assert.StartsWith("Bibliography import complete. Imported: 1. Duplicates skipped: 0.", line);
        Assert.EndsWith(" A copy of your library from before this import is in: " + Path.Combine(_root, "data", "backups"), line);
        Assert.HasCount(1, Directory.GetFiles(Path.Combine(_root, "data", "backups"), "manuscripts_pre-import_*.json"));

        using DiskLibrarySession again = OpenSession();
        Assert.HasCount(count + 1, again.Manuscripts);
        Assert.AreEqual(1, again.Manuscripts.Count(record => record.Title == held), "The likely duplicate was imported unchecked.");
        Assert.IsFalse(again.Manuscripts.Any(record => record.Title == "A New Finding"), "The record the person cleared was imported.");
        Manuscript working = again.Manuscripts.Single(record => record.Title == "A Working Paper");
        Assert.AreEqual("Jane Smith", again.AuthorLibrary!.Authors.Single(person => person.Id == working.Authors.Single().AuthorId).DisplayName);
    }

    // Every part of the review is reached by Tab; Esc is Cancel, imports
    // nothing, and gives the keyboard back to the command. A file with no
    // record says so in the panel, and Enter closes it.
    [TestMethod]
    public void EscCancelsTheReviewAndTheKeyboardGoesBackToTheCommand() => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        int count = session.Manuscripts.Count;
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1280, 840);
        var dialogs = new BibliographyDialogs { Chosen = Write("refs.ris", ImportSamples.Ris) };
        board.Shell.WindowDialogs = dialogs;
        ImportExportView view = Visit(board);
        Command(view).Focus(NavigationMethod.Tab);
        board.Press(Key.Enter);
        StageViewModel model = Page(board).Stage.Panel ?? throw new AssertFailedException("The panel did not open.");
        Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
        Settle();
        StagePanel panel = view.FindControl<StagePanel>("StagePanel")!;
        Assert.AreEqual("Import RIS", panel.FindControl<TextBlock>("StageHeading")!.Text);
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "importbib-review-dark", TestContext);

        IReadOnlyList<Control> walked = FocusWalk.Tab(board.Window, 60);
        foreach (Control part in new Control[]
                 {
                     Option(panel), panel.FindControl<Button>("SelectAllButton")!, panel.FindControl<Button>("SelectNoneButton")!,
                     panel.FindControl<Button>("ApplyButton")!, panel.FindControl<Button>("BackButton")!, panel.FindControl<Button>("CloseReviewButton")!,
                 })
        {
            Assert.IsTrue(walked.Contains(part), $"Tab does not reach {AutomationProperties.GetAutomationId(part)}.");
        }

        Assert.IsTrue(walked.OfType<StageUseItem>().Any(), "Tab does not reach the records.");
        Option(panel).Focus(NavigationMethod.Tab);
        board.Press(Key.Space);
        Assert.IsFalse(((PaperRoute.ViewModels.Stage.Adapters.ImportReviewPart)model.Review!.ExtraPart!).IsOptionChecked, "Space did not clear the check box.");

        board.Press(Key.Escape);
        Settle();
        Assert.IsFalse(Page(board).Stage.IsOpen, "Esc did not cancel the review.");
        Assert.AreSame(Command(view), board.Focused(), "The keyboard is not back on the command.");
        Assert.HasCount(count, session.Manuscripts);
        Assert.IsFalse(Directory.Exists(Path.Combine(_root, "data", "backups")) && Directory.GetFiles(Path.Combine(_root, "data", "backups"), "*pre-import*").Length > 0, "Cancel kept a copy.");

        // A file with nothing in it.
        dialogs.Chosen = Write("empty.bib", string.Empty);
        board.Press(Key.Enter);
        model = Page(board).Stage.Panel ?? throw new AssertFailedException("The panel did not open again.");
        Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
        Settle();
        Assert.Contains("The BibTeX file was empty.", panel.FindControl<TextBlock>("StageStatus")!.Text ?? string.Empty);
        Assert.IsFalse(panel.FindControl<Button>("ApplyButton")!.IsEffectivelyVisible, "A file with no record offers an import.");
        Assert.AreSame(panel.FindControl<Button>("CloseReviewButton"), board.Focused(), $"The keyboard is on {board.Focused()}.");
        board.Press(Key.Enter);
        Settle();
        Assert.IsFalse(Page(board).Stage.IsOpen);
        Assert.AreSame(Command(view), board.Focused());
        Assert.HasCount(count, session.Manuscripts);
        return true;
    });

    // The welcome's "BibTeX or RIS" chip, from the keyboard: Import & Export
    // opens with the review of the chosen file, Enter imports, and the
    // keyboard is on the page's own command, the chip's page being left.
    [TestMethod]
    public void TheWelcomeChipStartsTheImport() => Headless.Run(() =>
    {
        using var session = new MemorySession([], Papers.Today, authorLibrary: new AuthorLibraryData()) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own };
        session.Writable();
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
        board.Shell.WindowDialogs = new BibliographyDialogs { Chosen = Write("refs.bib", ImportSamples.Bib) };
        Button chip = board.Find<WelcomeView>("Welcome").FindControl<Button>("WelcomeBibliography")!;
        Assert.IsTrue(chip.IsEffectivelyVisible && chip.IsEffectivelyEnabled, "The welcome's chip is not offered.");
        chip.Focus(NavigationMethod.Tab);
        board.Press(Key.Enter);
        Assert.IsTrue(
            BoardWindow.WaitFor(() => board.Shell.Navigator.CurrentPage is ImportExportViewModel { Stage.Panel.Step: StageStep.Review }, StageMachineTests.Limit),
            "The chip did not lead to the review: " + board.Shell.Navigator.Current?.Page);
        Settle();
        StageViewModel model = Page(board).Stage.Panel!;
        ImportExportView view = board.Window.GetVisualDescendants().OfType<ImportExportView>().Single(page => page.IsEffectivelyVisible);
        Assert.AreSame(model.Review!.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}.");
        CollectionAssert.AreEqual(new[] { true, true, true }, model.Review.Rows.Select(row => row.IsChecked).ToArray());

        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
        Settle();
        Assert.AreSame(Command(view), board.Focused(), "The keyboard is not on the page's command.");
        Assert.StartsWith("Bibliography import complete. Imported: 3.", board.Shell.Notice);
        Assert.HasCount(3, session.Library);
        return true;
    });

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static ImportExportViewModel Page(BoardWindow board) =>
        board.Shell.Navigator.CurrentPage as ImportExportViewModel ?? throw new AssertFailedException("The window is not on Import & Export.");

    private static ImportExportView Visit(BoardWindow board)
    {
        Task<bool> going = board.Shell.Navigator.GoAsync(new PageRequest(PageKey.ImportExport));
        Assert.IsTrue(BoardWindow.WaitFor(() => going.IsCompleted, StageMachineTests.Limit) && going.Result, "Import & Export did not open.");
        Settle();
        return board.Window.GetVisualDescendants().OfType<ImportExportView>().Single(view => view.IsEffectivelyVisible);
    }

    private static Button Command(Control view) =>
        view.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "ImportExport.ImportBibliography");

    private static CheckBox Option(Control panel) =>
        panel.GetVisualDescendants().OfType<CheckBox>().Single(box => AutomationProperties.GetAutomationId(box) == "Stage.ImportOption");

    private string Write(string name, string content)
    {
        string path = Path.Combine(_root, "in", name);
        File.WriteAllText(path, content);
        return path;
    }

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);

        // Off the interface thread, where the tests open it: waiting there
        // for a load that comes back there would never end.
        Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
        return session;
    }
}
