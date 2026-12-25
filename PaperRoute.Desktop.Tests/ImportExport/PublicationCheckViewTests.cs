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
using PaperRoute.Desktop.ManuscriptPage;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Check for Publications in the real window, headless, on the example
// written to the test's own temporary folder (#422, build 7, PUBCHECK): the
// panel opened from its command by keyboard, the check run through the
// core's own clients and gate over a handler that answers for Crossref (no
// request leaves the process), a match accepted, saved and read back from
// the disk as published, a match left alone, a manuscript changed meanwhile,
// Stop midway, Ignore, Esc, Work offline during a check, and the manuscript
// page's own command.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class PublicationCheckViewTests : StorageCheckedTests
{
    private const string Retrieval = "Example: retrieval practice in an introductory statistics course";
    private const string Sleep = "Example: sleep and memory consolidation in older adults";
    private const string RetrievalDoi = "10.5555/example.retrieval.published";
    private const string SleepDoi = "10.5555/example.sleep.published";
    private const string Search = "https://api.crossref.org/works?rows=5&select=DOI,title,container-title,publisher,volume,issue,page,published-print,published-online,published,issued,type,URL&query.bibliographic=";

    private static readonly DateTime s_published = LargeLibraryFixture.Today.AddDays(-7);

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        OnlineAccess.ResetForTests();
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialPublicationCheck-" + Guid.NewGuid().ToString("N"));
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

    // The whole of it by keyboard: the command, the list, the check, one
    // match accepted, Mark Published. What went to Crossref is the two
    // checked titles, each in one address, and the program's name; nothing
    // went to ORCID. A second session reads the accepted manuscript from the
    // disk as published with its fields, and the other as it was, its match
    // waiting.
    [TestMethod]
    public void AnAcceptedMatchIsSavedAndReadBackAsPublished()
    {
        var crossref = new CrossrefHandler();
        OnlineAccess.InnerHandlerFactory = () => crossref;
        Guid accepted = Guid.Empty;
        Guid left = Guid.Empty;
        string leftBefore = string.Empty;
        string journal = string.Empty;
        string line = Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            Manuscript retrieval = session.Manuscripts.Single(item => item.Title == Retrieval);
            Manuscript sleep = session.Manuscripts.Single(item => item.Title == Sleep);
            (accepted, left, journal, leftBefore) = (retrieval.Id, sleep.Id, retrieval.TargetJournal, Unmatched(sleep));
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            ImportExportView view = Visit(board);
            Button command = Command(view);
            Assert.IsTrue(command.IsEffectivelyEnabled, Page(board).PublicationCheckRow.WhyOff);
            command.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Settle();

            StagePanel panel = view.FindControl<StagePanel>("StagePanel")!;
            Assert.IsTrue(panel.IsEffectivelyVisible && !view.FindControl<ItemsControl>("ImportExportSections")!.IsEffectivelyVisible, "The panel is not in place of the commands.");
            Assert.StartsWith(Retrieval, ((board.Focused() as StageUseItem)?.DataContext as UseRow)?.Text ?? string.Empty, $"The keyboard is on {board.Focused()}, not on the list of manuscripts.");
            StageViewModel model = Page(board).Stage.Panel!;
            var input = (PublicationCheckInput)model.Adapter.InputPart!;
            CollectionAssert.AreEqual(new[] { Retrieval, Sleep }, input.List.CheckedRows.Select(row => row.Text.Split("  ·  ")[0]).ToArray(), "Not the two the example has sent to a journal.");
            Assert.AreEqual("2 of 6 selected", input.SelectedLine);
            Assert.AreEqual((string.Empty, false), (input.Orcid, input.IncludeOrcid), "The example's author has no ORCID iD.");
            PublicationCheckInputView part = panel.GetVisualDescendants().OfType<PublicationCheckInputView>().Single();
            Assert.IsTrue(part.FindControl<TextBox>("OrcidBox")!.IsEffectivelyVisible && part.FindControl<CheckBox>("OrcidCheck")!.IsEffectivelyVisible);
            Assert.AreEqual("ORCID iD", AutomationProperties.GetName(part.FindControl<TextBox>("OrcidBox")!));
            Assert.IsTrue(crossref.Requests.IsEmpty, "Something was sent before the check was started.");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "pubcheck-before", TestContext);

            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review && !model.IsInputBlocked, StageMachineTests.Limit), model.StatusLine);
            Settle();
            CollectionAssert.AreEqual(new[] { Retrieval, Sleep }, model.Review!.Rows.Select(row => row.Text).ToArray());
            Assert.StartsWith("Checked 2 manuscripts. 2 possible publications to review.", model.StatusLine);
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "pubcheck-review", TestContext);

            // The keyboard is on the first match: Space accepts it, and Enter
            // marks what is accepted.
            Assert.AreSame(model.Review.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}.");
            Assert.IsFalse(model.Review.Rows.Any(row => row.IsChecked), "A match starts accepted.");
            board.Press(Key.Space);
            Assert.IsTrue(model.Review.Rows[0].IsChecked);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(Command(view), board.Focused(), "The keyboard is not back on the command.");
            return board.Shell.Notice;
        });

        Assert.AreEqual($"Marked \"{Retrieval}\" published.", line);
        CollectionAssert.AreEqual(
            new[] { new Uri(Search + Uri.EscapeDataString(Retrieval)).AbsoluteUri, new Uri(Search + Uri.EscapeDataString(Sleep)).AbsoluteUri },
            crossref.Requests.Select(request => request.Address).ToArray(),
            "Not one search for each checked title, and nothing else.");
        foreach ((string _, string method, string headers) in crossref.Requests)
        {
            Assert.AreEqual("GET", method);
            Assert.MatchesRegex(@"^User-Agent: PaperRoute-Tracker/\S+ \(\+https://github\.com/JUhalt/PaperRoute-Tracker\)$", headers, "More than the program's name went with a question.");
        }

        using DiskLibrarySession again = OpenSession();
        Manuscript saved = again.Manuscripts.Single(item => item.Id == accepted);
        Assert.AreEqual((PaperStage.Published, ManuscriptLocation.Published, journal, s_published), (saved.CurrentStage, saved.Location, saved.TargetJournal, saved.StageEnteredDate));
        Assert.AreEqual(
            (RetrievalDoi, journal, "Fictional Press", s_published, "7", "2", "11-29", "https://doi.org/" + RetrievalDoi),
            (saved.Metadata.Doi, saved.Metadata.PublicationJournal, saved.Metadata.Publisher, saved.Metadata.PublishedDate!.Value, saved.Metadata.Volume,
                saved.Metadata.Issue, saved.Metadata.Pages, saved.Metadata.PublicationUrl));
        Assert.AreEqual($"Published in {journal} (DOI {RetrievalDoi}). Marked from a publication check.", saved.History.OrderBy(entry => entry.EventDate).Last(entry => entry.Stage == PaperStage.Published).Note);
        Assert.AreEqual(PublicationMatchStatus.Confirmed, saved.PublicationMatches.Single().Status);
        Assert.IsNotEmpty(saved.Submissions, "The recorded submissions went.");

        Manuscript other = again.Manuscripts.Single(item => item.Id == left);
        Assert.AreEqual(leftBefore, Unmatched(other), "A match that was not accepted changed its manuscript.");
        Assert.AreEqual((PublicationMatchStatus.Pending, SleepDoi), (other.PublicationMatches.Single().Status, other.PublicationMatches.Single().Doi), "The match left alone is not kept for the Deadlines page.");
    }

    // A match the person answers with Ignore changes nothing but its own
    // answer, on the disk too; and a manuscript changed while the review
    // waited is looked up again when Mark Published is pressed: what was
    // typed meanwhile is kept, and one published another way is left.
    [TestMethod]
    public void IgnoreAndAManuscriptChangedMeanwhileAreSavedAsTheyShouldBe()
    {
        Guid ignoredId = Guid.Empty;
        Guid changedId = Guid.Empty;
        string before = string.Empty;
        string line = Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            Manuscript retrieval = session.Manuscripts.Single(item => item.Title == Retrieval);
            Manuscript sleep = session.Manuscripts.Single(item => item.Title == Sleep);
            (ignoredId, changedId, before) = (sleep.Id, retrieval.Id, Unmatched(sleep));
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1280, 840);
            ImportExportView view = Visit(board);
            StageViewModel panel = Reviewed(board, PublicationCheckSurfaces.Source(session));
            StagePanel shown = view.FindControl<StagePanel>("StagePanel")!;

            // The second match, by keyboard: Down, then its own buttons.
            board.Press(Key.Down);
            Settle();
            Assert.AreSame(panel.Review!.Rows[1], shown.FindControl<StageUseList>("ReviewList")!.SelectedItem);
            shown.UpdateLayout();
            Button[] actions = [.. shown.FindControl<ItemsControl>("RowActions")!.GetVisualDescendants().OfType<Button>().Where(button => button.IsEffectivelyVisible)];
            CollectionAssert.AreEqual(new[] { "Review Match", "Ignore" }, actions.Select(button => button.Content as string).ToArray());
            string file = Path.Combine(_root, "data", "manuscripts.json");
            string recorded = File.ReadAllText(file);
            board.Click(actions[1]);
            Assert.IsTrue(BoardWindow.WaitFor(() => panel.Step == StageStep.Review && !panel.IsInputBlocked && !panel.Review.Rows[1].CanUse, StageMachineTests.Limit), panel.StatusLine);
            Settle();
            Assert.AreEqual("Ignored. Later checks will not show this match again.", panel.StatusLine);
            Assert.AreSame(panel.Review.Rows[1], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}, not back on the row.");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "pubcheck-ignored", TestContext);
            Assert.AreNotEqual(recorded, File.ReadAllText(file), "Ignore did not save at once.");

            // Meanwhile the other manuscript got a volume of its own.
            retrieval.Metadata.Volume = "Mine";
            panel.Review.Rows[0].IsChecked = true;
            panel.ApplyCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => !Page(board).Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);
            return board.Shell.Notice;
        });

        Assert.AreEqual($"Marked \"{Retrieval}\" published.", line);
        using DiskLibrarySession again = OpenSession();
        Manuscript ignored = again.Manuscripts.Single(item => item.Id == ignoredId);
        Assert.AreEqual(before, Unmatched(ignored), "Ignore changed its manuscript.");
        Assert.AreEqual(PublicationMatchStatus.Ignored, ignored.PublicationMatches.Single().Status);
        Manuscript changed = again.Manuscripts.Single(item => item.Id == changedId);
        Assert.AreEqual((PaperStage.Published, "Mine", "3"), (changed.CurrentStage, changed.Metadata.Volume, changed.Metadata.Issue), "What was typed meanwhile was replaced, or the rest was not filled.");
    }

    // A manuscript published another way while the review waited is left as
    // it is, on the disk as in the window, and the review says so.
    [TestMethod]
    public void AManuscriptPublishedMeanwhileIsLeftAsItIs() => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
        Visit(board);
        StageViewModel panel = Reviewed(board, PublicationCheckSurfaces.Source(session));
        Manuscript retrieval = session.Manuscripts.Single(item => item.Title == Retrieval);
        retrieval.CurrentStage = PaperStage.Published;
        retrieval.Location = ManuscriptLocation.Published;
        string before = JsonSerializer.Serialize(session.Manuscripts);
        string onDisk = File.ReadAllText(Path.Combine(_root, "data", "manuscripts.json"));

        panel.Review!.Rows[0].IsChecked = true;
        panel.ApplyCommand.Execute(null);
        Assert.IsTrue(BoardWindow.WaitFor(() => panel.Step == StageStep.Review && !panel.IsInputBlocked && panel.StatusLine.Length > 0, StageMachineTests.Limit));
        Assert.AreEqual(CheckForPublicationsStage.NothingMarked, panel.StatusLine);
        Assert.AreEqual(CheckForPublicationsStage.NoLongerWaiting, panel.Review.Rows[0].Note);
        Assert.AreEqual(before, JsonSerializer.Serialize(session.Manuscripts), "A manuscript published another way was changed.");
        Assert.AreEqual(onDisk, File.ReadAllText(Path.Combine(_root, "data", "manuscripts.json")), "Something was saved.");
        return true;
    });

    // Esc during a check stops it, as today's Cancel does: what was found
    // before is offered, and kept on the disk for the Deadlines page.
    [TestMethod]
    public void StopMidwayKeepsWhatWasFound()
    {
        Guid found = Guid.Empty;
        Guid stopped = Guid.Empty;
        Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            (found, stopped) = (session.Manuscripts.Single(item => item.Title == Retrieval).Id, session.Manuscripts.Single(item => item.Title == Sleep).Id);
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            ImportExportView view = Visit(board);
            FakePublications source = PublicationCheckSurfaces.Source(session).TitleWaits(Sleep);
            StageViewModel panel = Started(board, source, "title " + Sleep);
            StagePanel shown = view.FindControl<StagePanel>("StagePanel")!;
            Assert.AreSame(shown.FindControl<Button>("StopButton"), board.Focused(), $"The keyboard is on {board.Focused()}.");
            Assert.IsTrue(BoardWindow.WaitFor(() => panel.StatusLine.StartsWith("Checking 2 of 2:  " + Sleep, StringComparison.Ordinal), StageMachineTests.Limit), panel.StatusLine);

            board.Press(Key.Escape);
            Assert.IsTrue(BoardWindow.WaitFor(() => panel.Step == StageStep.Review && !panel.IsInputBlocked, StageMachineTests.Limit), "Esc did not stop the check.");
            Settle();
            Assert.AreEqual("Stopped early: The check was cancelled. Checked 1 manuscript. 1 possible publication to review. Any you leave stay on the Deadlines page, under No date.", panel.StatusLine);
            CollectionAssert.AreEqual(new[] { Retrieval }, panel.Review!.Rows.Select(row => row.Text).ToArray());
            Assert.AreSame(panel.Review.Rows[0], (board.Focused() as StageUseItem)?.DataContext, $"The keyboard is on {board.Focused()}.");
            return true;
        });

        using DiskLibrarySession again = OpenSession();
        Assert.AreEqual(PublicationMatchStatus.Pending, again.Manuscripts.Single(item => item.Id == found).PublicationMatches.Single().Status, "What was found before Stop was dropped.");
        Assert.AreEqual(PaperStage.Revision, again.Manuscripts.Single(item => item.Id == found).CurrentStage);
        Assert.IsEmpty(again.Manuscripts.Single(item => item.Id == stopped).PublicationMatches ?? []);
    }

    // Esc in the panel at rest goes back to the command, and Work offline
    // turned on in Settings during a check stops it with the reason.
    [TestMethod]
    public void EscClosesThePanelAndWorkOfflineStopsACheck() => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1280, 840);
        ImportExportView view = Visit(board);
        board.Click(Command(view));
        Settle();
        Assert.IsTrue(Page(board).Stage.IsOpen);
        board.Press(Key.Escape);
        Settle();
        Assert.IsFalse(Page(board).Stage.IsOpen);
        Assert.AreSame(Command(view), board.Focused());

        StageViewModel panel = Started(board, PublicationCheckSurfaces.Source(session).TitleWaits(Sleep), "title " + Sleep);
        session.Settings.OnlineServices.WorkOffline = true;
        Task<bool> saved = board.Shell.Services.Online.SaveSettingsAsync();
        Assert.IsTrue(BoardWindow.WaitFor(() => saved.IsCompleted && panel.Step == StageStep.Review && !panel.IsInputBlocked, StageMachineTests.Limit), "Work offline did not stop the check.");
        Assert.StartsWith("Stopped early: Work offline is on, so PaperRoute didn't go online. To use Publication check, turn off Work offline", panel.StatusLine);
        Assert.HasCount(1, panel.Review!.Rows, "What was found before is not offered.");
        panel.CloseCommand.Execute(null);
        Settle();
        Assert.StartsWith("Work offline is on", Page(board).PublicationCheckRow.WhyOff);
        Assert.IsFalse(Command(view).IsEffectivelyEnabled);
        return true;
    });

    // The manuscript page's More menu: with unsaved work it says today's
    // sentence and stays; otherwise the panel opens on Import & Export for
    // that one manuscript, the keyboard in its list, and Esc brings the
    // manuscript's page back with the keyboard in it.
    [TestMethod]
    public void TheManuscriptPagesCommandChecksThatManuscriptAndComesBack() => Headless.Run(() =>
    {
        using DiskLibrarySession session = OpenSession();
        Manuscript draft = session.Manuscripts.Single(item => item.Title == "Example: pilot notes on reading fluency");
        using PageWindow window = PageWindow.Show(session, draft.Id, ThemeVariant.Light, 1280, 840);
        ManuscriptEditorViewModel page = window.Page;
        Button more = window.Part<Button>("More");
        more.Focus(NavigationMethod.Tab);
        window.Click(more);
        Settle();
        var menu = (MenuFlyout)more.Flyout!;
        MenuItem item = menu.Items.OfType<MenuItem>().Single(candidate => candidate.Name == "CheckForPublication");
        Assert.AreEqual(("Check for Publication...", true), (item.Header as string, item.IsEffectivelyEnabled));
        Assert.AreSame(page.CheckForPublicationCommand, item.Command, "The item is not the page's command.");
        Assert.AreSame(item, menu.Items.OfType<MenuItem>().ElementAt(1), "Check for Publication... is not the menu's second item.");
        menu.Hide();
        Settle();

        // The item is the page's command (checked above): a closed menu's
        // item has let go of it.
        more.Focus(NavigationMethod.Tab);
        page.CheckForPublicationCommand.Execute(null);
        Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.CurrentPage is ImportExportViewModel { Stage.IsOpen: true }, StageMachineTests.Limit), "The panel did not open: " + window.Board.Shell.Notice);
        Settle();
        var checks = (ImportExportViewModel)window.Board.Shell.Navigator.CurrentPage!;
        var input = (PublicationCheckInput)checks.Stage.Panel!.Adapter.InputPart!;
        Assert.StartsWith(draft.Title, input.List.Rows[0].Text);
        CollectionAssert.AreEqual(new[] { draft.Title }, input.List.CheckedRows.Select(row => row.Text.Split("  ·  ")[0]).ToArray(), "Not that manuscript alone.");
        Assert.AreSame(input.List.Rows[0], (window.Focused as StageUseItem)?.DataContext, $"The keyboard is on {window.FocusedId}, not in the panel's list.");
        Easing.WaitUntilSteady(window.Window);
        Pictures.Save(window.Window, "pubcheck-from-manuscript", TestContext);

        window.Press(Key.Escape);
        Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current == PageRequest.ManuscriptAt(draft.Id), StageMachineTests.Limit), "The manuscript's page did not come back.");
        Settle();
        Assert.IsFalse(checks.Stage.IsOpen);
        TestContext.WriteLine("Back on the manuscript's page the keyboard is on: " + window.FocusedId);
        Assert.IsTrue(window.Focused is Control place && window.View.IsVisualAncestorOf(place), $"The keyboard is on {window.FocusedId}, not in the manuscript's page.");

        // Unsaved work: today's sentence, and the page stays.
        window.TypeInTitle(" (edited)");
        Assert.IsTrue(window.Page.HasUnsavedWork);
        window.Page.CheckForPublicationCommand.Execute(null);
        Settle();
        Assert.AreEqual("Save or discard your changes to this manuscript first, then check for a publication.", window.Board.Shell.Notice);
        Assert.AreEqual(PageRequest.ManuscriptAt(draft.Id), window.Board.Shell.Navigator.Current);
        Assert.IsFalse(checks.Stage.IsOpen, "The panel opened over unsaved work.");
        return true;
    });

    // Marked published from its own page's check, the manuscript's page shows
    // the record as it is now, not the copy it had: an edit saved on it then
    // leaves the manuscript on the Published shelf, on the disk too.
    [TestMethod]
    public void MarkedFromItsPagesCheckTheManuscriptsPageShowsItPublished()
    {
        Guid marked = Guid.Empty;
        Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            Manuscript retrieval = session.Manuscripts.Single(item => item.Title == Retrieval);
            marked = retrieval.Id;
            using PageWindow window = PageWindow.Show(session, marked, ThemeVariant.Light, 1280, 840);
            INavigator navigator = window.Board.Shell.Navigator;
            Assert.AreEqual(PaperStage.Revision, window.Page.Copy.Working.CurrentStage);
            var checks = (ImportExportViewModel)navigator.KeptPage(PageKey.ImportExport)!;
            FakePublications source = PublicationCheckSurfaces.Source(session);
            checks.PublicationSource = () => source;
            checks.LookupPause = TimeSpan.Zero;
            window.Page.CheckForPublicationCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => checks.Stage.IsOpen, StageMachineTests.Limit), "The panel did not open: " + window.Board.Shell.Notice);
            StageViewModel panel = checks.Stage.Panel!;
            panel.RunCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true, IsInputBlocked: false }, StageMachineTests.Limit), panel.StatusLine);
            CollectionAssert.AreEqual(new[] { "title " + Retrieval }, source.Asked.ToArray(), "More than that manuscript was asked about.");
            panel.Review!.Rows.Single().IsChecked = true;
            panel.ApplyCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => navigator.Current == PageRequest.ManuscriptAt(marked), StageMachineTests.Limit), "The manuscript's page did not come back: " + panel.StatusLine);
            Settle();
            Assert.AreEqual($"Marked \"{Retrieval}\" published.", window.Board.Shell.Notice);
            Assert.AreEqual(
                (PaperStage.Published, ManuscriptLocation.Published, "Journal of Examples"),
                (window.Page.Copy.Working.CurrentStage, window.Page.Copy.Working.Location, window.Page.Copy.Working.TargetJournal),
                "The page shows the manuscript as it was before the check.");
            Assert.IsFalse(window.Page.HasUnsavedWork);

            window.TypeInTitle(" (edited)");
            Task<bool> saved = window.Page.SaveAsync();
            Assert.IsTrue(BoardWindow.WaitFor(() => saved.IsCompleted, StageMachineTests.Limit) && saved.Result, "The edit was not saved.");
            Settle();
            return true;
        });

        using DiskLibrarySession again = OpenSession();
        Manuscript record = again.Manuscripts.Single(item => item.Id == marked);
        Assert.AreEqual((Retrieval + " (edited)", PaperStage.Published, ManuscriptLocation.Published), (record.Title, record.CurrentStage, record.Location));
        Assert.AreEqual(PublicationMatchStatus.Confirmed, record.PublicationMatches.Single().Status, "The page's save dropped the match's answer.");
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    // The record without its possible publications, which an answer changes.
    private static string Unmatched(Manuscript record)
    {
        Manuscript copy = ManuscriptCloneService.CloneManuscript(record);
        copy.PublicationMatches = [];
        return JsonSerializer.Serialize(copy);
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
        view.GetVisualDescendants().OfType<Button>().Single(button => AutomationProperties.GetAutomationId(button) == "ImportExport.CheckForPublications");

    // The panel opened and its check started, up to the question named.
    private static StageViewModel Started(BoardWindow board, FakePublications source, string asked)
    {
        ImportExportViewModel page = Page(board);
        page.PublicationSource = () => source;
        page.LookupPause = TimeSpan.Zero;
        page.OpenPublicationCheckCommand.Execute(null);
        Settle();
        StageViewModel panel = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.PublicationCheckRow.WhyOff);
        panel.RunCommand.Execute(null);
        Assert.IsTrue(BoardWindow.WaitFor(() => source.Asked.Contains(asked), StageMachineTests.Limit), "The check did not ask: " + asked);
        Settle();
        return panel;
    }

    private static StageViewModel Reviewed(BoardWindow board, FakePublications source)
    {
        StageViewModel panel = Started(board, source, "title " + Sleep);
        Assert.IsTrue(BoardWindow.WaitFor(() => panel is { Step: StageStep.Review, HasRows: true, IsInputBlocked: false }, StageMachineTests.Limit), panel.StatusLine);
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

    // Crossref, under the core's gate: answers a search for either of the
    // two titles the example has sent to a journal with an article of that
    // title, keeps every request as it would have left, and fails any other
    // address.
    private sealed class CrossrefHandler : HttpMessageHandler
    {
        public ConcurrentQueue<(string Address, string Method, string Headers)> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string headers = string.Join("|", request.Headers.Select(header => header.Key + ": " + string.Join(" ", header.Value)));
            Requests.Enqueue((request.RequestUri!.AbsoluteUri, request.Method.Method, headers));
            string address = Uri.UnescapeDataString(request.RequestUri.AbsoluteUri);
            if (request.RequestUri.Host != "api.crossref.org" || request.Content is not null || !address.StartsWith(Search, StringComparison.Ordinal))
            {
                throw new InvalidOperationException("A request this test does not answer: " + request.RequestUri);
            }

            string title = address[Search.Length..];
            (string Doi, string Journal)? work = title switch
            {
                Retrieval => (RetrievalDoi, "Fictional Journal of Research Methods"),
                Sleep => (SleepDoi, "Fictional Assessment Quarterly"),
                _ => null,
            };
            object[] items = work is not { } found ? [] :
            [
                new Dictionary<string, object>
                {
                    ["DOI"] = found.Doi,
                    ["title"] = new[] { title },
                    ["container-title"] = new[] { found.Journal },
                    ["publisher"] = "Fictional Press",
                    ["volume"] = "7",
                    ["issue"] = "2",
                    ["page"] = "11-29",
                    ["issued"] = new Dictionary<string, object> { ["date-parts"] = new[] { new[] { s_published.Year, s_published.Month, s_published.Day } } },
                    ["type"] = "journal-article",
                    ["URL"] = "https://doi.org/" + found.Doi,
                },
            ];
            string json = JsonSerializer.Serialize(new Dictionary<string, object> { ["message"] = new Dictionary<string, object> { ["items"] = items } });
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(json, Encoding.UTF8, "application/json") });
        }
    }
}
