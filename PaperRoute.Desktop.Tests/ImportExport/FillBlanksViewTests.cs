using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.ImportExport;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Fill Blanks from Crossref in the real window, headless, on the example
// written to the test's own temporary folder (#422, build 7, STAGEFILL): the
// panel opened from its command, looked up through the core's own client and
// gate over a handler that answers for Crossref (no request leaves the
// process), reviewed, filled, saved and read back from the disk; a save that
// fails; and a run that ends while another page shows.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class FillBlanksViewTests : StorageCheckedTests
{
    private const string Doi = "10.5555/example.anchoring";

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        OnlineAccess.ResetForTests();
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialFillBlanks-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        OnlineAccess.ResetForTests();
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

    // The whole of it by keyboard: the command, the list, the lookup, one box
    // cleared, Fill; what went to Crossref is one address and the program's
    // name; and a second session reads the values from the disk.
    [TestMethod]
    public void FillBlanksOpensInTheImportAndExportPage()
    {
        var crossref = new CrossrefHandler();
        OnlineAccess.InnerHandlerFactory = () => crossref;
        Guid id = Guid.Empty;
        string journal = string.Empty;
        string line = Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            Manuscript record = session.Manuscripts.Single(item => item.Metadata.Doi == Doi);
            id = record.Id;
            journal = record.Metadata.PublicationJournal;
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            ImportExportView view = Visit(board);
            Button command = Command(view);
            command.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Settle();

            StagePanel panel = view.FindControl<StagePanel>("StagePanel")!;
            Assert.IsTrue(panel.IsEffectivelyVisible && !view.FindControl<ItemsControl>("ImportExportSections")!.IsEffectivelyVisible, "The panel is not in place of the commands.");
            Assert.StartsWith(record.Title, ((board.Focused() as StageUseItem)?.DataContext as UseRow)?.Text ?? string.Empty, "The keyboard is not on the list of manuscripts.");
            Assert.IsTrue(crossref.Requests.IsEmpty, "Crossref was asked before the lookup was started.");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "fillblanks-before", TestContext);

            board.Press(Key.Enter);
            StageViewModel model = Page(board).Stage.Panel!;
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.IsTrue(model.Review!.Rows.Any(row => row.Facts[0].Value == "Volume"));
            Assert.IsFalse(model.Review.Rows.Any(row => row.Facts[0].Value is "Journal" or "Abstract"), "A field with a value is listed.");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "fillblanks-review", TestContext);

            // The keyboard is on the first row: cleared, it is not filled.
            Assert.AreEqual("Publisher", ((board.Focused() as StageUseItem)?.DataContext as UseRow)?.Facts[0].Value);
            board.Press(Key.Space);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(Command(view), board.Focused(), "The keyboard is not back on the command.");
            return board.Shell.Notice;
        });

        Assert.StartsWith("Filled ", line);
        Assert.Contains(" from Crossref.", line);
        (string address, string method, string headers) = crossref.Requests.Single();
        Assert.AreEqual(("GET", "https://api.crossref.org/works/10.5555%2Fexample.anchoring"), (method, address));
        Assert.MatchesRegex(@"^User-Agent: PaperRoute-Tracker/\S+ \(\+https://github\.com/JUhalt/PaperRoute-Tracker\)$", headers, "More than the program's name went with the lookup.");

        using DiskLibrarySession again = OpenSession();
        ManuscriptMetadata saved = again.Manuscripts.Single(item => item.Id == id).Metadata;
        Assert.AreEqual(("7", "2", "11-29", journal, string.Empty), (saved.Volume, saved.Issue, saved.Pages, saved.PublicationJournal, saved.Publisher));
        Assert.AreEqual("A fictional abstract for the example library.", saved.AbstractText, "A value was replaced.");
        Assert.AreEqual(Doi, saved.ExternalIdentifiers["crossref:source-doi"]);
    }

    // A save that cannot write leaves the disk, the records and the Board as
    // they were, says so, and the review waits for another try.
    [TestMethod]
    public void AFailedFillLeavesTheBoardAsTheDiskHasIt() => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
        string cards = BoardWindow.ShownText(board.View);
        string before = JsonSerializer.Serialize(session.Manuscripts);
        Visit(board);
        StageViewModel panel = Reviewed(board, new FakeCrossref());

        string blocker = Path.Combine(_root, "data", "manuscripts.tmp");
        Directory.CreateDirectory(blocker);
        panel.ApplyCommand.Execute(null);
        Assert.IsTrue(BoardWindow.WaitFor(() => panel.Step == StageStep.Review && !panel.IsInputBlocked && panel.StatusLine.Length > 0, StageMachineTests.Limit));
        Assert.Contains("Nothing was changed.", panel.StatusLine);
        Assert.AreEqual(before, JsonSerializer.Serialize(session.Manuscripts), "A record kept what was not saved.");

        Directory.Delete(blocker);
        using (DiskLibrarySession onDisk = OpenSession())
        {
            Assert.AreEqual(string.Empty, onDisk.Manuscripts.Single(item => item.Metadata.Doi == Doi).Metadata.Volume, "The disk holds a fill that failed.");
        }

        Go(board, PageKey.Board);
        Assert.AreEqual(cards, BoardWindow.ShownText(board.View), "The Board shows something else than before.");
        Go(board, PageKey.ImportExport);
        panel.ApplyCommand.Execute(null);
        Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
        Assert.StartsWith("Filled ", board.Shell.Notice);
        return true;
    });

    // The run goes on while the Board shows; the window says when it is done;
    // back on the page the keyboard is on the review's first row; and closing
    // the window with that review asks nothing.
    [TestMethod]
    public void ReturningToAFinishedRunLandsOnItsReview() => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 960, 680);
        ImportExportView view = Visit(board);
        var answer = new TaskCompletionSource<CrossrefMetadataSuggestion?>(TaskCreationOptions.RunContinuationsAsynchronously);
        var crossref = new FakeCrossref();
        crossref.Answers[Doi] = _ => answer.Task;
        StageViewModel panel = Started(board, crossref);
        StagePanel shown = view.FindControl<StagePanel>("StagePanel")!;
        Assert.AreSame(shown.FindControl<Button>("StopButton"), board.Focused());

        Go(board, PageKey.Board);
        Assert.AreEqual(StageStep.Running, panel.Step, "Leaving the page stopped the run.");
        answer.SetResult(FakeCrossref.Work(Doi));
        Assert.IsTrue(BoardWindow.WaitFor(() => panel.Step == StageStep.Review, StageMachineTests.Limit));
        Settle();
        Assert.AreEqual("Fill Blanks from Crossref has finished. Its results are on Import & Export.", board.Shell.Notice);
        Assert.AreEqual(PageKey.Board, board.Shell.Navigator.Current?.Page, "The end of the run took the person to its page.");

        Go(board, PageKey.ImportExport);
        Settle();
        Assert.AreSame(panel.Review!.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}.");
        Easing.WaitUntilSteady(board.Window);
        Pictures.Save(board.Window, "fillblanks-review-960", TestContext);

        board.Window.Close();
        Assert.IsTrue(BoardWindow.WaitFor(() => !board.Window.IsVisible, StageMachineTests.Limit), "Closing with a review not applied was held.");
        return true;
    });

    // Esc in the panel at rest goes back to the command, and Work offline
    // turned on in Settings during a run stops it with the reason.
    [TestMethod]
    public void EscClosesThePanelAndTheKeyboardGoesBackToTheOpener() => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1280, 840);
        ImportExportView view = Visit(board);
        board.Click(Command(view));
        Settle();
        board.Press(Key.Escape);
        Settle();
        Assert.IsFalse(Page(board).Stage.IsOpen);
        Assert.AreSame(Command(view), board.Focused());

        StageViewModel panel = Started(board, new FakeCrossref().Waits(Doi));
        session.Settings.OnlineServices.WorkOffline = true;
        Task<bool> saved = board.Shell.Services.Online.SaveSettingsAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => saved.IsCompleted && panel.Step == StageStep.Review, StageMachineTests.Limit), "Work offline did not stop the run.");
        Assert.StartsWith("Stopped early: Work offline is on", panel.StatusLine);
        panel.CloseCommand.Execute(null);
        Settle();
        Assert.StartsWith("Work offline is on", Page(board).FillBlanksRow.WhyOff);
        return true;
    });

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static ImportExportViewModel Page(BoardWindow board) =>
        board.Shell.Navigator.CurrentPage as ImportExportViewModel ?? throw new AssertFailedException("The window is not on Import & Export.");

    private static void Go(BoardWindow board, PageKey page)
    {
        Task<bool> going = board.Shell.Navigator.GoAsync(new PageRequest(page));
        Assert.IsTrue(BoardWindow.WaitFor(() => going.IsCompleted, StageMachineTests.Limit) && going.Result, $"{page} did not open.");
        Settle();
    }

    private static ImportExportView Visit(BoardWindow board)
    {
        Go(board, PageKey.ImportExport);
        return board.Window.GetVisualDescendants().OfType<ImportExportView>().Single(view => view.IsEffectivelyVisible);
    }

    private static Button Command(Control view) =>
        view.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "ImportExport.FillBlanks");

    private static StageViewModel Started(BoardWindow board, FakeCrossref crossref)
    {
        ImportExportViewModel page = Page(board);
        page.PublicationSource = () => crossref;
        page.LookupPause = TimeSpan.Zero;
        page.OpenFillBlanksCommand.Execute(null);
        Settle();
        StageViewModel panel = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.FillBlanksRow.WhyOff);
        panel.RunCommand.Execute(null);
        Assert.IsTrue(BoardWindow.WaitFor(() => !crossref.Asked.IsEmpty, StageMachineTests.Limit), "The lookup did not start.");
        Settle();
        return panel;
    }

    private static StageViewModel Reviewed(BoardWindow board, FakeCrossref crossref)
    {
        StageViewModel panel = Started(board, crossref);
        Assert.IsTrue(BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true }, StageMachineTests.Limit), panel.StatusLine);
        Settle();
        return panel;
    }

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);

        // Off the interface thread, where the tests open it: waiting there
        // for a load that comes back there would never end.
        Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
        return session;
    }

    // Crossref, under the core's gate: answers for the example's DOI alone,
    // keeps every request as it would have left, and fails any other address.
    private sealed class CrossrefHandler : HttpMessageHandler
    {
        public ConcurrentQueue<(string Address, string Method, string Headers)> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string headers = string.Join("|", request.Headers.Select(header => header.Key + ": " + string.Join(" ", header.Value)));
            Requests.Enqueue((request.RequestUri!.AbsoluteUri, request.Method.Method, headers));
            if (request.RequestUri.Host != "api.crossref.org" || request.Content is not null)
            {
                throw new InvalidOperationException("A request this test does not answer: " + request.RequestUri);
            }

            const string work = """
                {"message":{"DOI":"10.5555/example.anchoring","title":["Another title"],"container-title":["Another journal"],
                "publisher":"Fictional Press","volume":"7","issue":"2","page":"11-29","URL":"https://doi.org/10.5555/example.anchoring","abstract":"Another abstract."}}
                """;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(work, Encoding.UTF8, "application/json") });
        }
    }
}
