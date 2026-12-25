using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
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

// Import Spreadsheet in the real window, headless (#434, build 19,
// IMPORTSHEET): on the example written to the test's own temporary folder,
// the command pressed from the keyboard, the picker answered by the test, a
// workbook mapped, reviewed and imported without a mouse and read back from
// the disk; the panel at the smallest window; Esc; and the welcome's chip.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class ImportSpreadsheetViewTests : StorageCheckedTests
{
    private readonly SpreadsheetFolder _folder = new();

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void WriteExample() => LargeLibraryFixture.WriteExample(_folder.Path);

    [TestCleanup]
    public void DeleteFolder() => _folder.Dispose();

    // The whole of it by keyboard: the command; the mapping, with the
    // keyboard on its worksheet; the worksheet and row chosen; a field set;
    // Enter in the row's box imports nothing; the import; the review; Enter.
    [TestMethod]
    public void AWorkbookIsMappedAndImportedFromTheKeyboardAndReadBackFromTheDisk()
    {
        int count = 0;
        string line = Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            count = session.Manuscripts.Count;
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            board.Shell.WindowDialogs = new SpreadsheetDialogs { Chosen = _folder.Own() };
            ImportExportView view = Visit(board);
            Command(view).Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            StageViewModel model = Page(board).Stage.Panel ?? throw new AssertFailedException("The panel did not open.");
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Input, StageMachineTests.Limit), model.StatusLine);
            Settle();

            StagePanel panel = view.FindControl<StagePanel>("StagePanel")!;
            SpreadsheetMappingView part = Mapping(panel);
            var mapping = (SpreadsheetMapping)part.DataContext!;
            Assert.IsTrue(part.IsEffectivelyVisible, "The mapping does not show.");
            Assert.AreEqual("Import Spreadsheet", panel.FindControl<TextBlock>("StageHeading")!.Text);
            Assert.AreEqual("Import Mapped Data", panel.FindControl<Button>("RunButton")!.Content);
            ComboBox worksheet = part.FindControl<ComboBox>("WorksheetBox")!;
            NumericUpDown row = part.FindControl<NumericUpDown>("HeaderRowBox")!;
            Assert.IsTrue(worksheet.IsFocused, $"The keyboard is on {board.Focused()}.");
            Assert.AreEqual(("Worksheet", "Header row"), (AutomationProperties.GetName(worksheet), AutomationProperties.GetName(row)));

            Assert.AreEqual((SpreadsheetMapping.FirstHeaderRow, SpreadsheetMapping.LastHeaderRow), ((int)row.Minimum, (int)row.Maximum));

            board.Press(Key.Down);
            Assert.IsTrue(BoardWindow.WaitFor(() => mapping is { Worksheet: "Papers", IsReading: false }, StageMachineTests.Limit), mapping.Worksheet);
            row.Focus(NavigationMethod.Tab);
            board.Press(Key.Up);
            board.Press(Key.Up);
            Assert.IsTrue(BoardWindow.WaitFor(() => mapping is { IsReading: false, Columns.Count: 8 }, StageMachineTests.Limit), mapping.SummaryLine);
            Settle();
            Assert.AreEqual(3m, row.Value);
            board.Press(Key.Enter);
            Assert.AreEqual(StageStep.Input, model.Step, "Enter in the mapping imported.");

            ComboBox[] fields = Fields(part);
            Assert.HasCount(8, fields);
            Assert.AreEqual("Map to PaperRoute: Sent", AutomationProperties.GetName(fields[4]));
            Assert.Contains("2026", AutomationProperties.GetHelpText(fields[4]) ?? string.Empty);
            Assert.AreEqual("Title", fields[0].SelectedItem);
            fields[4].SelectedItem = "Submitted date";
            Assert.AreEqual("Submitted date", mapping.Columns[4].Field);
            Assert.AreEqual("own.xlsx  •  6 columns mapped  •  Ready to import", part.FindControl<TextBlock>("MappingSummary")!.Text);
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "importsheet-mapping", TestContext);

            panel.FindControl<Button>("RunButton")!.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(model.Review!.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}.");
            Assert.StartsWith("Detected format: Mapped spreadsheet. Manuscripts to add: 3.", panel.FindControl<TextBlock>("SummaryLine")!.Text);
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "importsheet-review", TestContext);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(Command(view), board.Focused(), "The keyboard is not back on the command.");
            return board.Shell.Notice;
        });

        Assert.StartsWith("3 manuscripts were imported successfully. Format: Mapped spreadsheet.", line);
        Assert.EndsWith(" A copy of your library from before this import is in: " + Path.Combine(_folder.Path, "data", "backups"), line);
        using DiskLibrarySession again = OpenSession();
        Assert.HasCount(count + 3, again.Manuscripts);
        Assert.AreEqual(new DateTime(2026, 1, 20), again.Manuscripts.Single(record => record.Title == "A Mapped Paper").Submissions.Single().SubmittedDate);
    }

    // At the smallest window the app allows for, in Dark: Tab reaches every
    // part, nothing is cut at the right edge, and no text is taller or wider
    // than its place; Esc cancels and gives the keyboard back.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void EveryPartFitsTheSmallWindowAndIsReachedByTab(bool mapped) => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        int count = session.Manuscripts.Count;
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1000, 700);
        board.Shell.WindowDialogs = new SpreadsheetDialogs { Chosen = mapped ? _folder.Own() : _folder.Template(session.Manuscripts[0].Title) };
        ImportExportView view = Visit(board);
        Command(view).Focus(NavigationMethod.Tab);
        board.Press(Key.Enter);
        StageViewModel model = Page(board).Stage.Panel ?? throw new AssertFailedException("The panel did not open.");
        Assert.IsTrue(BoardWindow.WaitFor(() => model.Step is StageStep.Input or StageStep.Review, StageMachineTests.Limit), model.StatusLine);
        StagePanel panel = view.FindControl<StagePanel>("StagePanel")!;
        List<Control> parts;
        if (mapped)
        {
            var mapping = (SpreadsheetMapping)model.Adapter.InputPart!;
            mapping.Worksheet = "Papers";
            mapping.HeaderRow = 3;
            Assert.IsTrue(BoardWindow.WaitFor(() => mapping is { IsReading: false, Columns.Count: 8 }, StageMachineTests.Limit), mapping.SummaryLine);
            Settle();
            SpreadsheetMappingView part = Mapping(panel);
            parts = [part.FindControl<ComboBox>("WorksheetBox")!, part.FindControl<Button>("AutoMapButton")!, part.FindControl<Button>("ClearButton")!,
                .. Fields(part), panel.FindControl<Button>("RunButton")!, panel.FindControl<Button>("CloseInputButton")!];
        }
        else
        {
            Settle();
            Assert.AreEqual(StageStep.Review, model.Step, model.StatusLine);
            parts = [panel.FindControl<Button>("SelectAllButton")!, panel.FindControl<Button>("SelectNoneButton")!, panel.FindControl<Button>("ApplyButton")!,
                panel.FindControl<Button>("BackButton")!, panel.FindControl<Button>("CloseReviewButton")!];
        }

        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, mapped ? "importsheet-mapping-small-dark" : "importsheet-review-small-dark", TestContext);
        IReadOnlyList<Control> walked = FocusWalk.Tab(board.Window, 80);
        foreach (Control part in parts)
        {
            Assert.IsTrue(walked.Contains(part), $"Tab does not reach {AutomationProperties.GetAutomationId(part)} {AutomationProperties.GetName(part)}.");
        }

        if (mapped)
        {
            Assert.IsTrue(walked.OfType<TextBox>().Any(box => box.TemplatedParent is NumericUpDown), "Tab does not reach the header row.");
        }

        // Nothing past the panel's own edge, and each text drawn whole.
        Rect frame = new(panel.Bounds.Size);
        foreach (Control shown in panel.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible && control is TextBlock or Button or ComboBox or NumericUpDown))
        {
            if (shown.TranslatePoint(default, panel) is not { } corner || shown.FindAncestorOfType<ScrollBar>() is not null)
            {
                continue;
            }

            Assert.IsTrue(corner.X >= -0.5 && corner.X + shown.Bounds.Width <= frame.Width + 0.5, $"{shown.GetType().Name} \"{(shown as TextBlock)?.Text}\" passes the panel's edge.");
            if (shown is TextBlock { Text.Length: > 0 } text)
            {
                Assert.IsLessThanOrEqualTo(text.Bounds.Width + 1, text.TextLayout.Width, $"\"{text.Text}\" is cut.");
                Assert.IsLessThanOrEqualTo(text.Bounds.Height + 1, text.TextLayout.Height, $"\"{text.Text}\" is cut.");
            }
        }

        parts[^1].Focus(NavigationMethod.Tab);
        board.Press(Key.Escape);
        Settle();
        Assert.IsFalse(Page(board).Stage.IsOpen, "Esc did not cancel.");
        Assert.AreSame(Command(view), board.Focused(), "The keyboard is not back on the command.");
        Assert.HasCount(count, session.Manuscripts);
        return true;
    });

    // The welcome's "Spreadsheet" chip, from the keyboard; Back from a
    // template's review leaves the keyboard on Read the File Again.
    [TestMethod]
    public void TheWelcomeChipStartsTheImport() => Headless.Run(() =>
    {
        using var session = new MemorySession([], Papers.Today, authorLibrary: new AuthorLibraryData()) { SaveAnswer = SaveOutcome.Saved(null), Kind = LibraryKind.Own };
        session.Writable();
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
        board.Shell.WindowDialogs = new SpreadsheetDialogs { Chosen = _folder.Template() };
        Button chip = board.Find<WelcomeView>("Welcome").FindControl<Button>("WelcomeSpreadsheet")!;
        Assert.IsTrue(chip.IsEffectivelyVisible && chip.IsEffectivelyEnabled, "The welcome's chip is not offered.");
        chip.Focus(NavigationMethod.Tab);
        board.Press(Key.Enter);
        Assert.IsTrue(
            BoardWindow.WaitFor(() => board.Shell.Navigator.CurrentPage is ImportExportViewModel { Stage.Panel.Step: StageStep.Review }, StageMachineTests.Limit),
            "The chip did not lead to the review: " + board.Shell.Navigator.Current?.Page);
        Settle();
        StageViewModel model = Page(board).Stage.Panel!;
        ImportExportView view = board.Window.GetVisualDescendants().OfType<ImportExportView>().Single(page => page.IsEffectivelyVisible);
        StagePanel panel = view.FindControl<StagePanel>("StagePanel")!;
        Assert.AreSame(model.Review!.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}.");

        panel.FindControl<Button>("BackButton")!.Focus(NavigationMethod.Tab);
        board.Press(Key.Enter);
        Settle();
        Assert.IsFalse(Mapping(panel).IsEffectivelyVisible, "A template's columns are asked for.");
        Assert.AreSame(panel.FindControl<Button>("RunButton"), board.Focused(), $"The keyboard is on {board.Focused()}.");
        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
        Settle();
        board.Press(Key.Enter);
        Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
        Settle();
        Assert.AreSame(Command(view), board.Focused(), "The keyboard is not on the page's command.");
        Assert.StartsWith("3 manuscripts were imported successfully.", board.Shell.Notice);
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
        view.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "ImportExport.ImportSpreadsheet");

    private static SpreadsheetMappingView Mapping(StagePanel panel) => panel.GetVisualDescendants().OfType<SpreadsheetMappingView>().Single();

    private static ComboBox[] Fields(SpreadsheetMappingView part) =>
        [.. part.GetVisualDescendants().OfType<ComboBox>().Where(box => AutomationProperties.GetAutomationId(box) == "Spreadsheet.Field")];

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(Path.Combine(_folder.Path, "data"), Path.Combine(_folder.Path, "library"), _folder.Path, LibraryKind.Example, LargeLibraryFixture.Today);

        // Off the interface thread, where the tests open it: waiting there
        // for a load that comes back there would never end.
        Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
        return session;
    }
}
