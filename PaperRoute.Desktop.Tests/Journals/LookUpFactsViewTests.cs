using System.Collections.Concurrent;
using System.Net;
using System.Text;
using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Journals;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.Journals;

// Look Up Facts in the real window, headless, on the example written to the
// test's own temporary folder with one journal of the test's added (the
// example's own are fictional and are not looked up) (#431, build 16,
// JOURNALFACTS): opened from its button by keyboard, looked up through the
// core's own client and gate over a handler that answers for DOAJ and
// OpenAlex (no request leaves the process), reviewed, saved and read back
// from the disk; the name search of a journal without an ISSN; Esc and the
// way back to the button; and a stored key, which is the test's own made-up
// one in the test's own key store (KeyStoreDoubleTests).
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class LookUpFactsViewTests : KeyStoreDoubleTests
{
    private const string Name = "Open Letters";
    private const string Issn = "1932-6203";
    private const string LookupFields = "?select=id,issn_l,issn,display_name,host_organization_name,homepage_url,type,is_oa,is_in_doaj,is_in_doaj_since_year,apc_prices,summary_stats,topics,works_count,updated_date";
    private const string OpenAlexByIssn = "https://api.openalex.org/sources/issn:1932-6203" + LookupFields;
    private const string DoajByIssn = "https://doaj.org/api/v4/search/journals/issn:1932-6203";

    public TestContext TestContext { get; set; } = null!;

    // The whole of it by keyboard: the button, Look Up, one box cleared,
    // Save. What went out is one address to each index with the program's
    // name; and a second session reads the facts from the disk.
    [TestMethod]
    public void TheLookUpByKeyboardIsSavedAndReadBackFromTheDisk()
    {
        var web = new IndexHandler();
        OnlineAccess.InnerHandlerFactory = () => web;
        DateTime started = DateTime.UtcNow;
        Guid id;
        string line;
        using (DiskLibrarySession session = OpenWith(out id, Issn))
        {
            line = Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
                (JournalsView view, JournalsViewModel page) = Show(board);
                Button button = Find<Button>(view, "LookUpFacts");
                Assert.AreEqual("Look Up Facts...", button.Content);
                Assert.IsTrue(button.IsEffectivelyEnabled && Find<TextBlock>(view, "NothingLookedUp").IsVisible, page.WhyNoLookUpFacts);
                button.Focus(NavigationMethod.Tab);
                board.Press(Key.Enter);
                Settle();

                StagePanel panel = Find<StagePanel>(view, "StagePanel");
                Assert.IsTrue(panel.IsEffectivelyVisible && !Find<Grid>(view, "DetailOpen").IsEffectivelyVisible, "The panel is not in place of the journal's fields.");
                Assert.IsFalse(Find<ListBox>(view, "JournalList").IsEffectivelyEnabled, "The list takes input beside the panel.");
                Assert.AreSame(panel.FindControl<Button>("RunButton"), board.Focused(), $"The keyboard is on {board.Focused()}, not on Look Up.");
                Assert.IsTrue(web.Requests.IsEmpty, "An index was asked before the lookup was started.");
                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "lookupfacts-before", TestContext);

                board.Press(Key.Enter);
                StageViewModel model = page.Stage.Panel!;
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
                Settle();
                Assert.AreEqual(0, session.AuthorLibrary!.Journals.Single(journal => journal.Id == id).Facts.Count, "The lookup changed the journal before Save.");
                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "lookupfacts-review", TestContext);

                // The keyboard is on the first row: cleared, it is not kept.
                UseRow? first = (board.Focused() as StageUseItem)?.DataContext as UseRow;
                Assert.AreEqual("Publisher", first?.Text, $"The keyboard is on {board.Focused()}.");
                Assert.AreEqual("Found: Open Press  ·  Now: empty  ·  Source: DOAJ  ·  What happens: Fill", first!.FactsLine);
                board.Press(Key.Space);
                Assert.IsFalse(first.IsChecked, "Space did not clear the row's box.");
                board.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => !page.Stage.IsOpen && !session.IsWorking, StageMachineTests.Limit), model.StatusLine);
                Settle();

                Assert.AreSame(button, board.Focused(), $"The keyboard is on {board.Focused()}, not back on the button.");
                Assert.AreEqual("Refresh Facts...", button.Content);
                Assert.IsTrue(Find<Grid>(view, "DetailOpen").IsEffectivelyVisible && Find<ListBox>(view, "JournalList").IsEffectivelyEnabled);
                Assert.IsFalse(Find<TextBlock>(view, "NothingLookedUp").IsVisible, "The page still says that nothing was looked up.");
                Assert.AreEqual("https://journal.example.org/", page.Editor.HomepageUrl, "The fields do not show what was saved.");
                return board.Shell.Notice;
            });
        }

        Assert.StartsWith("Saved locally - ", line);
        (string Address, string Method, string Headers)[] sent = [.. web.Requests];
        CollectionAssert.AreEqual(new[] { OpenAlexByIssn, DoajByIssn }, sent.Select(request => request.Address).ToArray(), "Not one request to each index, by the ISSN alone.");
        foreach ((_, string method, string headers) in sent)
        {
            Assert.AreEqual("GET", method);
            Assert.AreEqual(UserAgent, headers, "More than the program's name went with the lookup.");
        }

        using DiskLibrarySession again = OpenExample();
        JournalRecord saved = again.AuthorLibrary!.Journals.Single(journal => journal.Id == id);
        Assert.AreEqual((string.Empty, "https://journal.example.org/"), (saved.Publisher, saved.HomepageUrl), "The cleared row was kept, or the checked one was not.");
        FieldSource homepage = saved.FieldSources[JournalFactsService.HomepageField];
        Assert.AreEqual(("DOAJ", "https://journal.example.org/"), (homepage.Source, homepage.Value));
        JournalFact license = saved.Facts.Single(fact => fact.Key == JournalFactCatalog.License);
        Assert.AreEqual(("CC BY", "DOAJ", false), (license.Value, license.Source, license.EnteredByYou));
        Assert.IsTrue(license.CheckedUtc >= started.AddMinutes(-1) && license.CheckedUtc <= DateTime.UtcNow.AddMinutes(1), $"Checked {license.CheckedUtc:o}, not now.");
        JournalFact hIndex = saved.Facts.Single(fact => fact.Key == JournalFactCatalog.OpenAlexHIndex);
        Assert.AreEqual(("40", "OpenAlex", license.CheckedUtc), (hIndex.Value, hIndex.Source, hIndex.CheckedUtc));
        Assert.AreEqual((new string('a', 32), "S123456789"), (saved.DoajId, saved.OpenAlexId));
    }

    // A journal without an ISSN: Enter in the name box finds, the list names
    // its journals, and a double-click on one looks it up, as today's list
    // did (JournalFactsForm.vb:154). Only the name went to OpenAlex before
    // the pick.
    [TestMethod]
    public void AJournalWithoutAnIssnIsFoundByNameAndPicked()
    {
        var web = new IndexHandler();
        OnlineAccess.InnerHandlerFactory = () => web;
        Guid id;
        using (DiskLibrarySession session = OpenWith(out id))
        {
            Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
                (JournalsView view, JournalsViewModel page) = Show(board);
                Click(board, Find<Button>(view, "LookUpFacts"));
                StageViewModel model = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.WhyNoLookUpFacts);
                StagePanel panel = Find<StagePanel>(view, "StagePanel");
                TextBox box = Shown<TextBox>(panel, "FactsNameBox");
                Assert.AreSame(box, board.Focused(), $"The keyboard is on {board.Focused()}, not in the name box.");
                Assert.AreEqual(Name, box.Text);
                Assert.IsFalse(panel.FindControl<Button>("RunButton")!.IsEffectivelyEnabled, "Look Up is on before a journal is picked.");

                board.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.StatusLine.StartsWith("Pick the journal", StringComparison.Ordinal), StageMachineTests.Limit), model.StatusLine);
                Settle();
                Assert.AreEqual("https://api.openalex.org/sources?search=Open%20Letters&per_page=8&select=id,display_name,issn_l,issn,host_organization_name,works_count,type", web.Requests.Single().Address);
                Assert.AreSame(box, board.Focused(), "The search took the keyboard from the name box.");
                ListBox matches = Shown<ListBox>(panel, "FactsMatches");
                List<ListBoxItem> items = [.. matches.GetVisualDescendants().OfType<ListBoxItem>()];
                Assert.HasCount(2, items);
                Assert.AreEqual("Open Letters, Open Press Group, ISSN 1932-6203, " + 1200.ToString("N0", System.Globalization.CultureInfo.CurrentCulture) + " works", Avalonia.Automation.AutomationProperties.GetName(items[0]));
                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "lookupfacts-search", TestContext);

                // One click picks, and looks nothing up.
                board.Click(items[1]);
                Settle();
                Assert.AreEqual("S987", page.Stage.Panel!.Adapter is LookUpFactsStage { Search.Picked: { } picked } ? picked.Id : null);
                Assert.HasCount(1, web.Requests);
                Assert.IsTrue(panel.FindControl<Button>("RunButton")!.IsEffectivelyEnabled, "Look Up stayed off after the pick.");

                board.Click(items[0]);
                board.Click(items[0]);
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
                Settle();
                Assert.IsTrue(model.Review!.Rows.Any(row => row.Text == "ISSNs"), "The ISSN found is not among the changes.");

                board.Press(Key.Enter);
                Assert.IsTrue(BoardWindow.WaitFor(() => !page.Stage.IsOpen && !session.IsWorking, StageMachineTests.Limit), model.StatusLine);
                Settle();
                Assert.AreEqual(Issn, page.Editor.Issns, "The ISSN found is not in the journal's fields.");
                return true;
            });
        }

        CollectionAssert.AreEqual(
            new[] { "https://api.openalex.org/sources?search=Open%20Letters&per_page=8&select=id,display_name,issn_l,issn,host_organization_name,works_count,type", OpenAlexByIssn, DoajByIssn },
            web.Requests.Select(request => request.Address).ToArray());
        using DiskLibrarySession again = OpenExample();
        JournalRecord saved = again.AuthorLibrary!.Journals.Single(journal => journal.Id == id);
        CollectionAssert.AreEqual(new[] { Issn }, saved.Issns.ToArray());
        Assert.AreEqual(("Open Press", "S123456789"), (saved.Publisher, saved.OpenAlexId));
    }

    // The name search's Stop is there only while the search runs: the keyboard
    // on it goes to Find when it is pressed, and when the search ends by itself.
    // Find keeps the keyboard while the search it began runs.
    [TestMethod]
    public void TheKeyboardGoesFromTheSearchsStopToFind()
    {
        var web = new IndexHandler { Hold = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously) };
        OnlineAccess.InnerHandlerFactory = () => web;
        using DiskLibrarySession session = OpenWith(out _);
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            (JournalsView view, JournalsViewModel page) = Show(board);
            Click(board, Find<Button>(view, "LookUpFacts"));
            StageViewModel model = page.Stage.Panel ?? throw new AssertFailedException("The panel did not open: " + page.WhyNoLookUpFacts);
            StagePanel panel = Find<StagePanel>(view, "StagePanel");
            Button find = Shown<Button>(panel, "FactsFind");

            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !web.Requests.IsEmpty, StageMachineTests.Limit), "The search did not start.");
            Settle();
            Shown<Button>(panel, "FactsStopSearch").Focus(NavigationMethod.Tab);
            board.Press(Key.Enter);
            Settle();
            Assert.AreEqual("The search was stopped.", model.StatusLine);
            Assert.AreSame(find, board.Focused(), $"The keyboard is on {board.Focused()}, not on Find.");
            LookUpFactsSearch search = ((LookUpFactsStage)model.Adapter).Search!;
            Assert.IsTrue(BoardWindow.WaitFor(() => !search.IsSearching, StageMachineTests.Limit), "The stopped search did not end.");
            Settle();

            int asked = web.Requests.Count;
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => web.Requests.Count > asked, StageMachineTests.Limit), "The second search did not start.");
            Settle();
            Assert.AreSame(find, board.Focused(), $"Find lost the keyboard to {board.Focused()} as the search began.");
            board.Press(Key.Enter);
            Settle();
            Assert.HasCount(asked + 1, web.Requests, "Find pressed again during a search asked again.");
            Shown<Button>(panel, "FactsStopSearch").Focus(NavigationMethod.Tab);
            web.Hold.TrySetResult(true);
            Assert.IsTrue(BoardWindow.WaitFor(() => search.HasMatches && !search.IsSearching, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(find, board.Focused(), $"The keyboard is on {board.Focused()}, not on Find.");
            return true;
        });
    }

    // Esc at rest closes the panel and the keyboard is back on the button;
    // Esc during the lookup stops it; and Work offline turned on in Settings
    // during a lookup stops it and turns the button off with the reason.
    [TestMethod]
    public void EscClosesThePanelAndWorkOfflineStopsTheLookup()
    {
        var web = new IndexHandler { Hold = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously) };
        OnlineAccess.InnerHandlerFactory = () => web;
        using DiskLibrarySession session = OpenWith(out Guid id, Issn);
        Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Dark, 1280, 840);
            (JournalsView view, JournalsViewModel page) = Show(board);
            Button button = Find<Button>(view, "LookUpFacts");
            Click(board, button);
            Assert.IsTrue(page.Stage.IsOpen, "A click on the button did not open the panel: " + page.WhyNoLookUpFacts);
            board.Press(Key.Escape);
            Settle();
            Assert.IsFalse(page.Stage.IsOpen, "Esc did not close the panel.");
            Assert.AreSame(button, board.Focused(), $"The keyboard is on {board.Focused()}, not back on the button.");
            Assert.EndsWith(Name, page.SelectedRow?.Text ?? string.Empty, "Esc left the journal as well.");
            Assert.IsTrue(web.Requests.IsEmpty);

            // Esc while the lookup waits for its answer stops it.
            board.Press(Key.Enter);
            Settle();
            StageViewModel model = page.Stage.Panel!;
            board.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !web.Requests.IsEmpty, StageMachineTests.Limit), "The lookup did not start.");
            Settle();
            StagePanel panel = Find<StagePanel>(view, "StagePanel");
            Assert.AreSame(panel.FindControl<Button>("StopButton"), board.Focused(), $"The keyboard is on {board.Focused()}, not on Stop.");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "lookupfacts-running-dark", TestContext);
            board.Press(Key.Escape);
            Settle();
            Assert.AreEqual((StageStep.Input, "The lookup was stopped. Nothing was changed."), (model.Step, model.StatusLine));

            // Work offline, turned on while a second lookup waits.
            int asked = web.Requests.Count;
            model.RunCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => web.Requests.Count > asked, StageMachineTests.Limit), "The second lookup did not start.");
            session.Settings.OnlineServices.WorkOffline = true;
            Task<bool> saved = board.Shell.Services.Online.SaveSettingsAsync();
            Assert.IsTrue(BoardWindow.WaitFor(() => saved.IsCompleted && model.Step == StageStep.Input, StageMachineTests.Limit), "Work offline did not stop the lookup.");
            Settle();
            Assert.AreEqual("The lookup was stopped. Nothing was changed.", model.StatusLine);
            Assert.StartsWith("Work offline is on, so PaperRoute didn't go online.", model.BlockReason);
            Assert.IsFalse(panel.FindControl<Button>("RunButton")!.IsEffectivelyEnabled);
            model.CloseCommand.Execute(null);
            Settle();
            Assert.IsFalse(button.IsEffectivelyEnabled, "The button is on while Work offline is on.");
            TextBlock why = Find<TextBlock>(view, "LookUpFactsLine");
            Assert.IsTrue(why.IsVisible);
            Assert.StartsWith("Work offline is on, so PaperRoute didn't go online. To use Journal facts (DOAJ and OpenAlex), turn off Work offline", why.Text);
            Assert.AreEqual(0, session.AuthorLibrary!.Journals.Single(journal => journal.Id == id).Facts.Count);
            return true;
        });
        web.Hold.TrySetResult(true);
    }

    // A stored OpenAlex key goes to OpenAlex alone, as the app's client sends
    // it, and is shown nowhere in the panel.
    [TestMethod]
    public void AStoredKeyGoesToOpenAlexAloneAndIsNeverShown()
    {
        Store().Save(ProtectedKeyStore.OpenAlex, MadeUpKeys.OpenAlex);
        var web = new IndexHandler();
        OnlineAccess.InnerHandlerFactory = () => web;
        using DiskLibrarySession session = OpenWith(out _, Issn);
        string shown = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            (JournalsView view, JournalsViewModel page) = Show(board);
            var text = new StringBuilder();
            page.LookUpFactsCommand.Execute(null);
            Settle();
            StageViewModel model = page.Stage.Panel!;
            text.AppendLine(BoardWindow.ShownText(view)).AppendLine(model.WhatIsSent);
            model.RunCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
            Settle();
            text.AppendLine(BoardWindow.ShownText(view)).AppendLine(model.StatusLine).AppendLine(board.Shell.Notice);
            return text.ToString();
        });

        Assert.Contains("Publisher", shown);
        Assert.IsFalse(shown.Contains(MadeUpKeys.OpenAlex, StringComparison.Ordinal), "The key is shown in the panel.");
        (string Address, string Method, string Headers)[] sent = [.. web.Requests];
        Assert.HasCount(2, sent);
        Assert.Contains("Authorization: Bearer " + MadeUpKeys.OpenAlex, sent.Single(request => request.Address.StartsWith("https://api.openalex.org/", StringComparison.Ordinal)).Headers);
        string doaj = sent.Single(request => request.Address.StartsWith("https://doaj.org/", StringComparison.Ordinal)).Headers;
        Assert.AreEqual(UserAgent, doaj, "The key, or more than the program's name, went to DOAJ.");
        Assert.IsFalse(sent.Any(request => request.Address.Contains(MadeUpKeys.OpenAlex, StringComparison.Ordinal)), "The key is in an address.");
        IReadOnlyList<string> files = FilesHolding(MadeUpKeys.OpenAlex);
        Assert.IsEmpty(files, "A file holds the key as text: " + string.Join(", ", files));
    }

    // The one header a request carries: the program's name, version and web
    // address, as the core's gate writes it.
    private static string UserAgent => "User-Agent: " + OnlineAccess.UserAgent();

    // A click on a button under the fold of the journal's panel: scrolled
    // into view first, as a person does.
    private static void Click(BoardWindow board, Button button)
    {
        button.BringIntoView();
        Settle();
        board.Window.UpdateLayout();
        Point? centre = button.TranslatePoint(new Point(button.Bounds.Width / 2, button.Bounds.Height / 2), board.Window);
        Assert.IsTrue(centre is { } point && point.Y > 0 && point.Y < board.Window.ClientSize.Height, $"The button is not in view (at {centre}).");
        board.Click(button);
        Settle();
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    // The example, with one journal of the test's own added and saved.
    private DiskLibrarySession OpenWith(out Guid id, params string[] issns)
    {
        DiskLibrarySession session = OpenExample();
        var journal = new JournalRecord { Name = Name, Issns = [.. issns] };
        id = journal.Id;
        session.AuthorLibrary!.Journals.Add(journal);
        Assert.AreEqual(SaveOutcomeKind.Saved, session.SaveAuthorLibraryAsync(CancellationToken.None).GetAwaiter().GetResult().Kind, "The test's journal was not saved.");
        return session;
    }

    private static (JournalsView View, JournalsViewModel Page) Show(BoardWindow board)
    {
        Task<bool> going = board.Shell.Navigator.GoAsync(PageRequest.ForPage(PageKey.Journals));
        Assert.IsTrue(BoardWindow.WaitFor(() => going.IsCompleted, StageMachineTests.Limit) && going.Result, "The page did not open.");
        Settle();
        JournalsView view = board.Window.GetVisualDescendants().OfType<JournalsView>().Single(shown => shown.IsEffectivelyVisible);
        var page = (JournalsViewModel)view.DataContext!;
        page.SelectedRow = page.Rows.Single(row => row.Text.EndsWith(Name, StringComparison.Ordinal));
        Settle();
        return (view, page);
    }

    private static T Find<T>(JournalsView view, string name)
        where T : Control =>
        view.FindControl<T>(name) ?? throw new AssertFailedException($"The Journals page has no {typeof(T).Name} named {name}.");

    private static T Shown<T>(Control within, string name)
        where T : Control =>
        within.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"The panel shows no {typeof(T).Name} named {name}.");

    // DOAJ and OpenAlex, under the core's gate: answers for the test's ISSN
    // and name alone with made-up records, keeps every request as it would
    // have left, and fails any other address.
    private sealed class IndexHandler : HttpMessageHandler
    {
        private const string Doaj = """
            {"total":1,"results":[{"last_updated":"2026-05-01T10:00:00Z","bibjson":{"eissn":"1932-6203","title":"Open Letters",
            "license":[{"type":"CC BY"}],"ref":{"journal":"https://journal.example.org/"},"apc":{"has_apc":false},
            "publisher":{"name":"Open Press"}},"admin":{},"id":"aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa"}]}
            """;

        private const string OpenAlex = """
            {"id":"https://openalex.org/S123456789","issn_l":"1932-6203","issn":["1932-6203"],"display_name":"Open Letters",
            "host_organization_name":"Open Press Group","is_oa":true,"is_in_doaj":true,"apc_prices":[],
            "summary_stats":{"2yr_mean_citedness":2.456,"h_index":40,"i10_index":300},"topics":[],"works_count":1200,"updated_date":"2026-10-01"}
            """;

        private const string Search = """
            {"results":[{"id":"https://openalex.org/S123456789","display_name":"Open Letters","issn_l":"1932-6203","issn":["1932-6203"],
            "host_organization_name":"Open Press Group","works_count":1200},
            {"id":"https://openalex.org/S987","display_name":"Open Letters","issn_l":null,"issn":null,"host_organization_name":"Another House","works_count":null}]}
            """;

        public ConcurrentQueue<(string Address, string Method, string Headers)> Requests { get; } = new();

        // Set, an answer waits for it (or for the request's own stop).
        public TaskCompletionSource<bool>? Hold { get; init; }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            string headers = string.Join("|", request.Headers.Select(header => header.Key + ": " + string.Join(" ", header.Value)));
            Uri address = request.RequestUri!;
            Requests.Enqueue((address.AbsoluteUri, request.Method.Method, headers));
            string? answer = (address.Host, address.AbsolutePath) switch
            {
                ("doaj.org", "/api/v4/search/journals/issn:1932-6203") => Doaj,
                ("api.openalex.org", "/sources/issn:1932-6203") => OpenAlex,
                ("api.openalex.org", "/sources") when address.Query.StartsWith("?search=Open%20Letters&", StringComparison.Ordinal) => Search,
                _ => null,
            };
            if (answer is null || request.Content is not null || request.Method != HttpMethod.Get)
            {
                throw new InvalidOperationException("A request this test does not answer: " + address);
            }

            if (Hold is not null)
            {
                await Hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
            }

            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(answer, Encoding.UTF8, "application/json") };
        }
    }
}
