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
using PaperRoute.Desktop.ManuscriptPage.Overview.Lookups;
using PaperRoute.Desktop.Stage;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Lookups;

// The Overview's two lookups in the real window, headless, on the example
// written to the test's own temporary folder (#422, build 7, FINDDOI): each
// opened from its button by keyboard, run, reviewed, applied into the page,
// kept by the page's Save and read back from the disk; Esc and the keyboard's
// way back; and a page left with a review open. DOI & Crossref Metadata asks
// through the core's own client and gate over a handler that answers for
// Crossref and fails any other request; Find Journals asks the test's own
// OpenAlex. No request leaves the process, and the key store is the test's.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class LookupsViewTests : KeyStoreDoubleTests
{
    private const string Doi = "10.5555/example.anchoring";

    public TestContext TestContext { get; set; } = null!;

    // Done when: a DOI's chosen fields land in the page, the Save bar keeps
    // them, they are read back from the disk, and fields not chosen stay.
    [TestMethod]
    public void CrossrefMetadataByKeyboardIsAppliedSavedAndReadBack()
    {
        var crossref = new CrossrefHandler();
        OnlineAccess.InnerHandlerFactory = () => crossref;
        using DiskLibrarySession session = OpenExample();
        Manuscript record = session.Manuscripts.Single(item => item.Metadata.Doi == Doi);
        (string title, string summary) = (record.Title, record.Metadata.AbstractText);

        string notice = Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Light);
            Button opener = window.Part<Button>("CrossrefButton");
            Assert.AreEqual("DOI & Crossref Metadata...", opener.Content);
            Assert.AreEqual("Metadata", window.Part<TextBlock>("MetadataLabel").Text);
            opener.BringIntoView();
            Settle();
            opener.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Settle();

            LookupPanel place = window.Part<LookupPanel>("CrossrefPanel");
            Assert.IsTrue(place.IsEffectivelyVisible, "The panel did not open in the Manuscript card.");
            Assert.IsFalse(window.Part<LookupPanel>("FindJournalsPanel").IsEffectivelyVisible, "The panel shows in both places.");
            Assert.AreEqual("Lookup.Crossref.Doi", window.FocusedId, "The keyboard is not in the DOI box.");
            Assert.AreEqual(Doi, (window.Focused as TextBox)?.Text);
            Assert.IsTrue(crossref.Requests.IsEmpty, "Crossref was asked before Look Up.");
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "lookup-crossref-before", TestContext);

            // Enter in the box looks up.
            window.Press(Key.Enter);
            StageViewModel model = Lookups(window).Slot!.Panel!;
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
            Settle();
            CollectionAssert.AreEqual(new[] { true, false, false, false, false }, model.Review!.Rows.Select(row => row.IsChecked).ToArray(), "The example's record has its own title, journal and abstract.");
            Assert.AreSame(model.Review.Rows[0], (window.Focused as StageUseItem)?.DataContext, $"The keyboard is on {window.FocusedId}.");
            Assert.Contains("Journal: Another journal", place.GetVisualDescendants().OfType<TextBox>().Single(box => box.Name == "PreviewBox").Text ?? string.Empty);
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "lookup-crossref-review", TestContext);

            // Two rows down, Journal and publication details: checked, then applied.
            window.Press(Key.Down);
            window.Press(Key.Down);
            window.Press(Key.Space);
            Assert.IsTrue(model.Review.Rows[2].IsChecked, $"Space did not check the row; the keyboard is on {window.FocusedId}.");
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !Lookups(window).Slot!.IsOpen, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(opener, window.Focused, $"The keyboard is on {window.FocusedId}, not back on the button.");
            Assert.IsFalse(place.IsEffectivelyVisible);
            Assert.IsTrue(window.Page.HasUnsavedWork, "What was applied does not wait for Save.");
            string line = window.Board.Shell.Notice;

            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Settle();
            Assert.IsFalse(window.Page.HasUnsavedWork);
            return line;
        });

        Assert.AreEqual("Applied the Crossref metadata you selected. Save the manuscript page to keep it.", notice);
        (string address, string method, string headers) = crossref.Requests.Single();
        Assert.AreEqual(("GET", "https://api.crossref.org/works/10.5555%2Fexample.anchoring"), (method, address));
        Assert.MatchesRegex(@"^User-Agent: PaperRoute-Tracker/\S+ \(\+https://github\.com/[^/\s]+/PaperRoute-Tracker\)$", headers, "More than the program's name went with the lookup.");

        Manuscript saved = ReadBack(record.Id);
        Assert.AreEqual(
            ("Another journal", "Fictional Press", "7", "2", "11-29"),
            (saved.Metadata.PublicationJournal, saved.Metadata.Publisher, saved.Metadata.Volume, saved.Metadata.Issue, saved.Metadata.Pages));
        Assert.AreEqual(summary, saved.Metadata.AbstractText, "A field not chosen changed.");
        Assert.AreEqual(title, saved.Title, "The title changed unasked.");
        Assert.AreEqual(Doi, saved.Metadata.Doi);
    }

    // Done when: a chosen journal lands in the shortlist and Save keeps it.
    [TestMethod]
    public void FindJournalsByKeyboardAddsAJournalThatSaveKeepsOnDisk()
    {
        var journals = new FakeJournals();
        using DiskLibrarySession session = OpenExample();
        Manuscript record = session.Manuscripts.Single(item => item.Metadata.Doi == Doi);
        int before = record.JournalShortlist.Count;

        (string notice, string[] cardRows) = Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Dark);
            Lookups(window).JournalsSource = () => journals;
            Button opener = window.Part<Button>("FindJournalsButton");
            Assert.AreEqual("Find Journals...", opener.Content);
            opener.BringIntoView();
            Settle();
            opener.Focus(NavigationMethod.Tab);
            window.Press(Key.Enter);
            Settle();

            LookupPanel place = window.Part<LookupPanel>("FindJournalsPanel");
            Assert.IsTrue(place.IsEffectivelyVisible, "The panel did not open on the shortlist card.");
            Assert.IsTrue(window.Focused is Control inPanel && place.IsVisualAncestorOf(inPanel), $"The keyboard is on {window.FocusedId}, not in the panel.");

            // A keyword typed and Enter: added and checked, and nothing searched.
            TextBox box = Within<TextBox>(place, "AddKeywordBox");
            box.Focus(NavigationMethod.Tab);
            Keyboard.Type(window.Window, "anchoring");
            window.Press(Key.Enter);
            Settle();
            StageViewModel model = Lookups(window).Slot!.Panel!;
            var stage = (FindJournalsStage)model.Adapter;
            Assert.IsTrue(stage.Input.Keywords.Any(row => row is { Text: "anchoring", IsChecked: true }), "Enter in the box did not add the keyword.");
            Assert.AreEqual(StageStep.Input, model.Step, "Enter in the keyword box searched.");
            Assert.IsEmpty(journals.Asked);
            Assert.Contains("\"anchoring\"", Within<TextBox>(place, "SentBox").Text ?? string.Empty, "What Search will send does not show the keyword.");
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "lookup-findjournals-before", TestContext);

            Button search = Within<Button>(place, "RunButton");
            Assert.AreEqual("Search", search.Content);
            search.Focus(NavigationMethod.Tab);
            Settle();
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review && !model.IsSideRunning, StageMachineTests.Limit), "Enter on Search did not bring the journals.");
            Settle();
            UseRow first = model.Review!.Rows[0];
            Assert.AreEqual("Memory Letters", first.Text);
            Assert.AreSame(first, (window.Focused as StageUseItem)?.DataContext, $"The keyboard is on {window.FocusedId}.");
            Assert.AreSame(first, model.SelectedRow, "The journal the keyboard is on is not the selected one.");
            TextBlock heading = Within<TextBlock>(place, "ExamplesHeading");
            Assert.IsTrue(heading.IsEffectivelyVisible);
            Assert.AreEqual("Recent matching articles in Memory Letters", heading.Text);
            Button link = place.GetVisualDescendants().OfType<Button>().Single(button => button.DataContext is ExampleLink && button.IsEffectivelyVisible);
            Assert.AreEqual("A study of Memory Letters (2025)", Avalonia.Automation.AutomationProperties.GetName(link));
            Easing.WaitUntilSteady(window.Window);
            Pictures.Save(window.Window, "lookup-findjournals-review", TestContext);

            window.Press(Key.Space);
            Assert.IsTrue(first.IsChecked, "Space did not check the journal.");
            Assert.AreEqual("Add 1 to Shortlist", Within<Button>(place, "ApplyButton").Content);
            window.Press(Key.Enter);
            Assert.IsTrue(BoardWindow.WaitFor(() => !Lookups(window).Slot!.IsOpen, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.AreSame(opener, window.Focused, $"The keyboard is on {window.FocusedId}, not back on the button.");
            string line = window.Board.Shell.Notice;
            string[] rows = [.. window.Page.Sections.OfType<OverviewSection>().Single().Shortlist.Rows.Select(row => row.JournalName)];

            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            Settle();
            return (line, rows);
        });

        Assert.AreEqual("Added 1 journal to the shortlist as Considering. Save the manuscript page to keep it.", notice);
        Assert.Contains("Memory Letters", cardRows);
        Manuscript saved = ReadBack(record.Id);
        Assert.HasCount(before + 1, saved.JournalShortlist);
        JournalCandidate added = saved.JournalShortlist.Single(item => item.JournalName == "Memory Letters");
        Assert.AreEqual(CandidateStatus.Considering, added.Status);
        Assert.AreEqual("S1", added.Evidence.OpenAlexId);
        Assert.Contains("anchoring", added.Evidence.Keywords);
        Assert.AreEqual("A study of Memory Letters", added.Evidence.Examples.Single().Title);
    }

    // Esc closes a panel at rest and the keyboard goes back to its button;
    // an open panel, at its input or with a review, is not unsaved work: the
    // page is left without a question, and the review waits for the return.
    [TestMethod]
    public void EscClosesAPanelAndAReviewDoesNotHoldThePage()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript record = session.Manuscripts.Single(item => item.Metadata.Doi == Doi);
        string before = System.Text.Json.JsonSerializer.Serialize(record);

        Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Light);
            OverviewLookups lookups = Lookups(window);
            lookups.PublicationSource = () => new FakeCrossref();
            lookups.JournalsSource = () => new FakeJournals();

            Button findJournals = window.Part<Button>("FindJournalsButton");
            BringToTheMouse(window, findJournals);
            window.Click(findJournals);
            Settle();
            Assert.IsTrue(lookups.IsFindJournalsOpen);

            // The whole panel is brought into view, down to its Search.
            LookupPanel shown = window.Part<LookupPanel>("FindJournalsPanel");
            Control search = shown.GetVisualDescendants().OfType<Control>().First(control => control.Name == "RunButton");
            ScrollViewer scroller = shown.FindAncestorOfType<ScrollViewer>()!;
            Avalonia.Point end = search.TranslatePoint(new Avalonia.Point(0, search.Bounds.Height), scroller)!.Value;
            Assert.IsTrue(end.Y <= scroller.Bounds.Height + 1, $"Search ends at {end.Y} of {scroller.Bounds.Height}; the panel is {shown.Bounds.Height} tall.");
            window.Press(Key.Escape);
            Settle();
            Assert.IsFalse(lookups.Slot!.IsOpen, "Esc did not close the panel.");
            Assert.AreSame(findJournals, window.Focused, $"The keyboard is on {window.FocusedId}.");

            Button crossref = window.Part<Button>("CrossrefButton");
            BringToTheMouse(window, crossref);
            window.Click(crossref);
            Settle();
            StageViewModel model = lookups.Slot.Panel!;
            model.RunCommand.Execute(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => model.Step == StageStep.Review, StageMachineTests.Limit), model.StatusLine);
            Settle();
            Assert.IsFalse(window.Page.HasUnsavedWork, "A review not applied is unsaved work.");
            Assert.IsFalse(findJournals.IsEffectivelyEnabled, "Find Journals... is on while the other lookup holds its review.");
            Assert.AreEqual("Finish or close DOI & Crossref Metadata first.", window.Part<TextBlock>("FindJournalsWhyOff").Text);
            Assert.IsTrue(window.Part<TextBlock>("FindJournalsWhyOff").IsEffectivelyVisible);

            // The page is left with no question, and the review waits.
            window.Go(new PageRequest(PageKey.Board));
            Assert.IsNull(window.Question, "Leaving with a review open asked something.");
            window.Go(new PageRequest(PageKey.Manuscript, record.Id, OverviewSection.SectionKey));
            Settle();
            Assert.AreSame(model, Lookups(window).Slot!.Panel, "The review did not wait for the return.");
            Assert.AreEqual(StageStep.Review, model.Step);
            Assert.IsTrue(window.Part<LookupPanel>("CrossrefPanel").IsEffectivelyVisible);

            // Esc from the review closes it; nothing was applied.
            window.Part<LookupPanel>("CrossrefPanel").Stage.TakeTheKeyboard();
            Settle();
            window.Press(Key.Escape);
            Settle();
            Assert.IsFalse(Lookups(window).Slot!.IsOpen);
            Assert.AreSame(window.Part<Button>("CrossrefButton"), window.Focused, $"The keyboard is on {window.FocusedId}.");
            Assert.IsFalse(window.Page.HasUnsavedWork);
            return true;
        });

        Assert.AreEqual(before, System.Text.Json.JsonSerializer.Serialize(ReadBack(record.Id)), "A lookup that was only looked at changed the record.");
    }

    // Another manuscript opened while a panel is open: the panel goes, and
    // the keyboard is not taken to its button on the page now shown.
    [TestMethod]
    public void AnotherManuscriptKeepsTheKeyboardFromTheLookupsButton()
    {
        using DiskLibrarySession session = OpenExample();
        Manuscript record = session.Manuscripts.Single(item => item.Metadata.Doi == Doi);
        Manuscript other = session.Manuscripts.First(item => item.Id != record.Id);
        Headless.Run(() =>
        {
            using PageWindow window = Show(session, record, ThemeVariant.Light);
            Button opener = window.Part<Button>("CrossrefButton");
            BringToTheMouse(window, opener);
            window.Click(opener);
            Settle();
            Assert.IsTrue(Lookups(window).IsCrossrefOpen);
            window.TitleBox.Focus(NavigationMethod.Tab);
            Settle();
            window.Go(new PageRequest(PageKey.Manuscript, other.Id, OverviewSection.SectionKey));
            Settle();
            Assert.IsFalse(Lookups(window).IsCrossrefOpen);
            Assert.AreNotSame(window.Part<Button>("CrossrefButton"), window.Focused, "The keyboard went to the lookup's button.");
            return true;
        });
    }

    // The item's four surfaces of the catalog, as the sweeps show them: each
    // opens with its panel in view, its Run button before the lookup and the
    // list of what was found after it.
    [TestMethod]
    public void TheCatalogSurfacesShowTheirPanelInView()
    {
        TargetSurface[] surfaces = [.. TargetSurfaceCatalog.Surfaces
            .Where(surface => surface.Key is "Stage/CrossrefMetadata" or "Stage/FindJournals")
            .OrderBy(surface => surface.Name, StringComparer.Ordinal)];
        CollectionAssert.AreEqual(
            new[] { "Stage/CrossrefMetadata/before", "Stage/CrossrefMetadata/review", "Stage/FindJournals/before", "Stage/FindJournals/review" },
            surfaces.Select(surface => surface.Name).ToArray());

        foreach (TargetSurface surface in surfaces)
        {
            using DiskLibrarySession session = OpenExample();
            string problem = Headless.Run(() =>
            {
                Control view = surface.Create(session);
                var window = new Window { Width = surface.Width, Height = surface.Height, Content = view };
                window.Show();
                try
                {
                    Settle();
                    LookupPanel? place = view.GetVisualDescendants().OfType<LookupPanel>().FirstOrDefault(panel => panel.IsEffectivelyVisible);
                    if (place is null)
                    {
                        return "no panel shows";
                    }

                    string name = surface.State == "review" ? "ReviewList" : "RunButton";
                    Control? part = place.GetVisualDescendants().OfType<Control>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible);
                    Avalonia.Point? at = part?.TranslatePoint(default, window);
                    return at is { Y: >= 0 } top && top.Y < window.Height - 40
                        ? string.Empty
                        : $"its {name} is at {at?.Y.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "no place"} of {window.Height}";
                }
                finally
                {
                    window.Close();
                }
            });
            Assert.AreEqual(string.Empty, problem, surface.Name);
        }
    }

    private static void Settle()
    {
        Dispatcher.UIThread.RunJobs();
        Dispatcher.UIThread.RunJobs();
    }

    // In view and at rest, so that a click at its place meets it: a page just
    // shown may still move under it.
    private static void BringToTheMouse(PageWindow window, Control control)
    {
        Easing.WaitUntilSteady(window.Window);
        control.BringIntoView();
        Settle();
        Easing.WaitUntilSteady(window.Window);
    }

    private static OverviewLookups Lookups(PageWindow window) => window.Page.Sections.OfType<OverviewSection>().Single().Lookups;

    private static PageWindow Show(ILibrarySession session, Manuscript paper, ThemeVariant theme)
    {
        PageWindow window = PageWindow.Show(session, variant: theme, width: 1280, height: 900);
        window.Go(new PageRequest(PageKey.Manuscript, paper.Id, OverviewSection.SectionKey));
        Settle();
        return window;
    }

    private static T Within<T>(Control part, string name)
        where T : Control =>
        part.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.Name == name && control.IsEffectivelyVisible)
        ?? throw new AssertFailedException($"{part.Name} shows no {typeof(T).Name} named {name}.");

    // The record as a new session reads it from the disk.
    private Manuscript ReadBack(Guid id)
    {
        using DiskLibrarySession again = OpenExample();
        return again.Manuscripts.Single(manuscript => manuscript.Id == id);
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
