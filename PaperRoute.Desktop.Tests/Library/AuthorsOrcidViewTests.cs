using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Library;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Library;

// The ORCID public-profile import in the real window, headless, on the
// example written to the test's own temporary folder (#430, build 15,
// LIBORCID): the panel opened from ORCID... by keyboard, looked up through
// the core's own client and gate over a handler that answers for ORCID (no
// request leaves the process), reviewed, applied, saved and read back from
// the disk by a second session; an iD that is not one and an iD ORCID does
// not have, in today's words; Esc; and the keyboard into the panel and back
// to ORCID...
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class AuthorsOrcidViewTests : StorageCheckedTests
{
    // Valid iDs (ISO 7064): the first has a public record here, the second none.
    private const string Known = "0000-0002-1825-0097";
    private const string Unknown = "0000-0002-1694-233X";

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        OnlineAccess.ResetForTests();
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialOrcid-" + Guid.NewGuid().ToString("N"));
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

    // The whole of it: ORCID... by keyboard, the iD typed, Look Up, the
    // choices, Apply Selected. What went to ORCID is one address and the
    // program's name; the chosen values are on the disk, the values not
    // chosen are as they were, and the keyboard is back on ORCID...
    [TestMethod]
    public void TheChosenValuesAreSavedAndReadBackFromTheDisk()
    {
        var orcid = new OrcidHandler();
        OnlineAccess.InnerHandlerFactory = () => orcid;
        Guid id = Guid.Empty;
        (string Given, string Family, string Middle, string Notes, bool IsMe) before = default;
        int places = 0;
        int papers = 0;
        string line = Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            places = session.AuthorLibrary!.Affiliations.Count;
            papers = session.Manuscripts.Count;
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            AuthorsAffiliationsView view = ShowAuthors(board);
            var model = (AuthorsAffiliationsViewModel)view.DataContext!;
            Button button = Find<Button>(view, "OrcidAuthor");
            Assert.IsFalse(button.IsEffectivelyEnabled, "ORCID... is on with no author selected.");

            model.SelectedAuthor = model.Authors[1];
            Settle();
            AuthorRecord person = session.AuthorLibrary.Authors.Single(author => author.Id == model.SelectedAuthor!.Id);
            id = person.Id;
            before = (person.GivenName, person.FamilyName, person.MiddleName, person.Notes, person.IsMe);
            Assert.IsFalse(string.IsNullOrWhiteSpace(person.GivenName), "The example's second person has no name to keep.");
            button.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Settle();

            StagePanel panel = Find<StagePanel>(view, "OrcidPanel");
            Assert.IsTrue(panel.IsEffectivelyVisible && !Find<Border>(view, "AuthorPanel").IsEffectivelyVisible, "The panel is not in the Authors panel's place.");
            TextBox box = board.Focused() as TextBox ?? throw new AssertFailedException("The keyboard is not in the ORCID iD box: " + board.Focused());
            Assert.AreEqual(("Orcid.Id", "ORCID iD"), (AutomationProperties.GetAutomationId(box), AutomationProperties.GetName(box)));
            Assert.IsFalse(Find<ListBox>(view, "AuthorList").IsEffectivelyEnabled, "The list takes input beside the panel.");
            Assert.IsTrue(orcid.Requests.IsEmpty, "ORCID was asked before the lookup was started.");

            box.SelectAll();
            Keyboard.Type(board.Window, "https://orcid.org/" + Known);
            StageViewModel stage = model.Stage.Panel!;
            Assert.Contains("this ORCID iD, " + Known + ".", stage.WhatIsSent);
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "orcid-before", TestContext);

            // Today's window has no default button: Enter in the box sends nothing.
            board.Press(Key.Enter);
            Settle();
            Assert.AreEqual(StageStep.Input, stage.Step);
            Assert.IsTrue(orcid.Requests.IsEmpty, "Enter in the box started the lookup.");

            Button run = panel.FindControl<Button>("RunButton")!;
            Assert.AreEqual("Look Up", run.Content);
            run.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => stage.Step == StageStep.Review, StageMachineTests.Limit), stage.StatusLine);
            Settle();
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "orcid-review", TestContext);

            // The keyboard is on the first choice; Space checks and clears it.
            UseRow name = (board.Focused() as StageUseItem)?.DataContext as UseRow ?? throw new AssertFailedException("The keyboard is not on the review's first row: " + board.Focused());
            Assert.AreEqual("Apply public name: Avery Example", name.Text);
            bool was = name.IsChecked;
            board.Press(Key.Space);
            Assert.AreEqual(!was, name.IsChecked, "Space did not change the choice.");
            board.Press(Key.Space);
            name.IsChecked = false;
            Row(stage, "Apply credit/display name").IsChecked = true;
            Row(stage, "Add public employment affiliations").IsChecked = true;
            Row(stage, "A Newer Article").IsChecked = true;

            Button apply = panel.FindControl<Button>("ApplyButton")!;
            Assert.AreEqual("Apply Selected", apply.Content);
            apply.Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !model.Stage.IsOpen && !session.IsWorking, StageMachineTests.Limit), stage.StatusLine);
            Settle();
            Assert.AreSame(button, board.Focused(), "The keyboard is not back on ORCID...");
            Assert.IsTrue(Find<Border>(view, "AuthorPanel").IsEffectivelyVisible, "The Authors panel did not come back.");
            Assert.AreEqual(id, model.SelectedAuthor?.Id, "The author is no longer selected.");
            Assert.Contains("ORCID iD " + Known, model.SelectedAuthor!.Details);
            return board.Shell.Notice;
        });

        Assert.StartsWith("ORCID changes applied. Affiliations added: 2. Works imported as Idea manuscripts: 1. A copy of your library from before this import is in: ", line);
        (string address, string method, string headers) = orcid.Requests.Single();
        Assert.AreEqual(("GET", "https://orcid.org/" + Known), (method, address));
        string[] sent = headers.Split('|');
        Assert.HasCount(2, sent, "More than the kind of answer wanted and the program's name went with the lookup: " + headers);
        CollectionAssert.Contains(sent, "Accept: application/vnd.orcid+json");
        Assert.IsTrue(
            sent.Any(header => System.Text.RegularExpressions.Regex.IsMatch(header, @"^User-Agent: PaperRoute-Tracker/\S+ \(\+https://github\.com/[^/ ]+/PaperRoute-Tracker\)$")),
            "The program's name is not what went with the lookup: " + headers);

        using DiskLibrarySession again = OpenSession();
        AuthorRecord saved = again.AuthorLibrary!.Authors.Single(author => author.Id == id);
        Assert.AreEqual((Known, "A. Q. Example"), (saved.Orcid, saved.DisplayNameOverride), "The chosen values are not on the disk.");
        Assert.IsNotNull(saved.OrcidLastCheckedUtc, "When the record was checked is not on the disk.");
        Assert.AreEqual(before, (saved.GivenName, saved.FamilyName, saved.MiddleName, saved.Notes, saved.IsMe), "A value that was not chosen changed.");
        CollectionAssert.AreEqual(
            new[] { "Westbrook Institute", "Northfield College" },
            again.AuthorLibrary.Affiliations.Skip(places).Select(place => place.Institution).ToArray());
        Assert.AreEqual(papers + 1, again.Manuscripts.Count, "Not exactly the one work checked was imported.");
        Manuscript work = again.Manuscripts.Single(paper => paper.Title == "A Newer Article");
        Assert.AreEqual((PaperStage.Published, "10.1234/newer", id), (work.CurrentStage, work.Metadata.Doi, work.Authors.Single().AuthorId));
        string copies = Path.Combine(_root, "data", "backups");
        Assert.IsTrue(
            Directory.Exists(copies) && Directory.EnumerateFiles(copies, "manuscripts_pre-import_*.json").Any() && Directory.EnumerateFiles(copies, "authors_pre-import_*.json").Any(),
            "The copy of the library from before the import was not made.");
    }

    // An iD that is not one is said under its box in today's words and sends
    // nothing; an iD ORCID does not have says so in today's words and the
    // panel waits; with the panel left and the page shown again the keyboard
    // is in the panel; Esc closes it, the keyboard goes back to ORCID..., and
    // the disk is as it was.
    [TestMethod]
    public void AnIdThatIsWrongOrUnknownSaysSoAndEscGoesBackToOrcid()
    {
        var orcid = new OrcidHandler();
        OnlineAccess.InnerHandlerFactory = () => orcid;
        string authors = Path.Combine(_root, "data", "authors.json");
        string before = File.ReadAllText(authors);
        Headless.Run(() =>
        {
            using DiskLibrarySession session = OpenSession();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1280, 840);
            AuthorsAffiliationsView view = ShowAuthors(board);
            var model = (AuthorsAffiliationsViewModel)view.DataContext!;
            model.SelectedAuthor = model.Authors[1];
            Settle();
            Button button = Find<Button>(view, "OrcidAuthor");
            board.Click(button);
            Settle();
            StagePanel panel = Find<StagePanel>(view, "OrcidPanel");
            StageViewModel stage = model.Stage.Panel ?? throw new AssertFailedException("ORCID... opened nothing.");
            TextBox box = board.Focused() as TextBox ?? throw new AssertFailedException("The keyboard is not in the ORCID iD box: " + board.Focused());

            box.SelectAll();
            Keyboard.Type(board.Window, "0000-0002-1825-0098");
            Settle();
            Button run = panel.FindControl<Button>("RunButton")!;
            Assert.IsFalse(run.IsEffectivelyEnabled, "Look Up is on for an iD that is not one.");
            Assert.Contains("Enter a valid ORCID iD, such as 0000-0002-1825-0097.", BoardWindow.ShownText(panel));
            Assert.AreEqual("Enter a valid ORCID iD, such as 0000-0002-1825-0097.", AutomationProperties.GetHelpText(box));
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "orcid-not-an-id-dark", TestContext);

            box.SelectAll();
            Keyboard.Type(board.Window, Unknown);
            Settle();
            Assert.IsTrue(run.IsEffectivelyEnabled, "Look Up is off for a valid iD.");
            stage.RunCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => stage.Step == StageStep.Input && stage.StatusLine.Length > 0, StageMachineTests.Limit), "The lookup did not come back.");
            Settle();
            Assert.AreEqual("ORCID did not find a public record for that iD.", stage.StatusLine);
            Assert.Contains("ORCID did not find a public record for that iD.", BoardWindow.ShownText(panel));
            Assert.AreEqual(Unknown, box.Text, "The iD typed was lost.");

            // Another page and back: the panel waited, and has the keyboard.
            Go(board, PageKey.Board);
            Go(board, PageKey.Library);
            Assert.AreSame(stage, model.Stage.Panel, "Leaving the page closed the panel.");
            Assert.IsTrue(panel.IsEffectivelyVisible, "The Library did not come back on the panel.");
            Assert.IsTrue(board.Focused() is Visual focused && panel.IsVisualAncestorOf(focused), "The keyboard is not in the panel: " + board.Focused());

            board.Press(Key.Escape);
            Settle();
            Assert.IsFalse(model.Stage.IsOpen, "Esc did not close the panel.");
            Assert.AreSame(button, board.Focused(), "The keyboard is not back on ORCID...");
            Assert.IsTrue(Find<ListBox>(view, "AuthorList").IsEffectivelyEnabled);
            return true;
        });

        Assert.AreEqual(("GET", "https://orcid.org/" + Unknown), (orcid.Requests.Single().Method, orcid.Requests.Single().Address), "The iD that is not one was sent, or more than one lookup.");
        Assert.AreEqual(before, File.ReadAllText(authors), "A lookup that applied nothing changed the disk.");
    }

    private static UseRow Row(StageViewModel stage, string text) =>
        stage.Review!.Rows.Single(row => row.Text.Contains(text, StringComparison.Ordinal));

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    private static void Go(BoardWindow board, PageKey page)
    {
        Task<bool> going = board.Shell.Navigator.GoAsync(new PageRequest(page));
        Assert.IsTrue(BoardWindow.WaitFor(() => going.IsCompleted, StageMachineTests.Limit) && going.Result, $"{page} did not open.");
        Settle();
    }

    // The Library page, opened as the rail opens it, on its Authors &
    // Affiliations tab, clicked as a person would.
    private static AuthorsAffiliationsView ShowAuthors(BoardWindow board)
    {
        Go(board, PageKey.Library);
        LibraryView library = board.Window.GetVisualDescendants().OfType<LibraryView>().Single(view => view.IsEffectivelyVisible);
        TabStripItem tab = library.GetVisualDescendants().OfType<TabStripItem>().Single(item => AutomationProperties.GetAutomationId(item) == "View.Authors");
        board.Click(tab);
        Settle();
        return library.GetVisualDescendants().OfType<AuthorsAffiliationsView>().Single(view => view.IsEffectivelyVisible);
    }

    private static T Find<T>(AuthorsAffiliationsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Authors & Affiliations view has no {typeof(T).Name} named {name}.");

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);

        // Off the interface thread, where the tests open it: waiting there
        // for a load that comes back there would never end.
        Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult();
        return session;
    }

    // ORCID, under the core's gate: answers for the one known iD, has no
    // record for the other, keeps every request as it would have left, and
    // fails any other address.
    private sealed class OrcidHandler : HttpMessageHandler
    {
        private const string Record = """
            {"orcid-identifier":{"path":"0000-0002-1825-0097"},
            "person":{"name":{"given-names":{"value":"Avery"},"family-name":{"value":"Example"},"credit-name":{"value":"A. Q. Example"}},
            "keywords":{"keyword":[{"content":"memory"}]}},
            "activities-summary":{
            "employments":{"affiliation-group":[
            {"summaries":[{"employment-summary":{"department-name":"Psychology","role-title":"Professor",
            "organization":{"name":"Westbrook Institute","address":{"city":"Westbrook","region":"","country":"US"}}}}]},
            {"summaries":[{"employment-summary":{"role-title":"Lecturer","organization":{"name":"Northfield College"}}}]}]},
            "works":{"group":[
            {"work-summary":[{"put-code":11,"title":{"title":{"value":"An Older Article"}},"type":"JOURNAL_ARTICLE",
            "publication-date":{"year":{"value":"2019"},"month":{"value":"04"}}}]},
            {"work-summary":[{"put-code":13,"title":{"title":{"value":"A Newer Article"}},"type":"JOURNAL_ARTICLE",
            "publication-date":{"year":{"value":"2024"},"month":{"value":"08"}},
            "external-ids":{"external-id":[{"external-id-type":"doi","external-id-value":"10.1234/newer"}]}}]}]}}}
            """;

        public ConcurrentQueue<(string Address, string Method, string Headers)> Requests { get; } = new();

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string headers = string.Join("|", request.Headers.Select(header => header.Key + ": " + string.Join(" ", header.Value)));
            Requests.Enqueue((request.RequestUri!.AbsoluteUri, request.Method.Method, headers));
            if (request.RequestUri.Host != "orcid.org" || request.Content is not null)
            {
                throw new InvalidOperationException("A request this test does not answer: " + request.RequestUri);
            }

            return Task.FromResult(request.RequestUri.AbsolutePath == "/" + Known
                ? new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(Record, Encoding.UTF8, "application/json") }
                : new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
