using System.Globalization;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Insights;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Insights;

// Your Citations on the Insights page, with no window (#433, build 18,
// CITATIONS; target map rows 14 and 48), beside today's tab
// (ManuscriptPipeline\Form1.Citations.vb, the line numbers named): what
// the card says in each state, when Update from OpenAlex... is on and why
// not, the table, and the update from its button to the session. The page
// is the catalog's own, over a library held in memory; the citation source
// is the tests' (FakeCitationSource); nothing is sent.
[TestClass]
public sealed class CitationsModelTests
{
    [TestInitialize]
    public void Start() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void End() => OnlineAccess.ResetForTests();

    [TestMethod]
    public void TheFourthViewIsYourCitationsAndThePagesLineNamesIt()
    {
        var harness = new Harness(Library());
        CollectionAssert.AreEqual(
            new[] { "Your Journals", "Your Routes", "Route Map", "Your Citations" },
            harness.Page.Views.Select(view => view.TabName).ToArray());
        Assert.AreEqual("Your Citations", harness.Page.Views[InsightsViewModel.CitationsIndex].TabText, "The tab has a count.");
        Assert.EndsWith(" Your Citations adds figures from OpenAlex, only when you update them.", harness.Page.Description);
        Assert.IsTrue(harness.Page.IsJournalsView && harness.Page.HasFootnote, "A visit does not begin on Your Journals.");
        Assert.AreEqual(0, harness.Session.CitationReads, "The saved figures were read before the view was shown.");

        // The scope line and the page's footnote are the other views' (:357-358).
        harness.Page.Journals.SelectedRow = harness.Page.Journals.Rows[0];
        harness.Page.ChooseSelectedJournalCommand.Execute(null);
        Assert.IsTrue(harness.Page.HasScope);
        harness.Citations();
        Assert.IsTrue(harness.Page.IsCitationsView && harness.Page.IsCitationsCardShown);
        Assert.IsFalse(harness.Page.HasScope || harness.Page.HasFootnote, "The scope line or the footnote shows on Your Citations.");
    }

    // The done-when: with nothing saved yet the panel says what to do.
    [TestMethod]
    public async Task WithNothingSavedAndNoIdThePanelSaysWhatToDo()
    {
        var harness = new Harness(Library(), Me(orcid: string.Empty));
        harness.Citations();
        CollectionAssert.AreEqual(
            new[] { "See how your published work has been cited, using open data. Mark yourself in Authors & Affiliations (Edit, then This is me) and add your ORCID iD." },
            harness.Lines);
        Assert.IsTrue(harness.Page.OffersAuthors && !harness.Page.OffersUpdate);
        Assert.IsFalse(harness.Page.HasCitationTiles || harness.Page.HasCitedRows || harness.Page.UpdateCitationsCommand.CanExecute(null));
        Assert.AreEqual("Open Authors & Affiliations", harness.Page.OpenAuthorsText);

        // The button opens Authors & Affiliations and says what to do there (:321-327).
        await harness.Page.OpenAuthorsCommand.ExecuteAsync(null);
        Assert.IsTrue(harness.Navigator.CurrentPage is LibraryViewModel { IsAuthorsView: true }, "Authors & Affiliations did not open.");
        Assert.AreEqual("Select yourself, choose Edit, check This is me, and add your ORCID iD. Then come back to Insights > Your Citations.", harness.Log.Last);
    }

    [TestMethod]
    public void WithNothingSavedAndAnIdThePanelOffersTheUpdate()
    {
        var harness = new Harness(Library());
        harness.Citations();
        CollectionAssert.AreEqual(
            new[]
            {
                "See how your published work has been cited, from OpenAlex, an open index of scholarly works. Update from OpenAlex reads the works on your public ORCID record (0000-0002-1825-0097) "
                + "and looks them up, with your published manuscripts' DOIs, in OpenAlex. You confirm which works are yours before anything is saved.",
            },
            harness.Lines);
        Assert.IsTrue(harness.Page.OffersUpdate && !harness.Page.OffersAuthors);
        Assert.AreEqual("Update from OpenAlex...", harness.Page.UpdateCitationsText);
        Assert.IsTrue(harness.Page.UpdateCitationsCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, harness.Page.CitationsWhyOff);
        Assert.IsTrue(harness.Source.Asked.IsEmpty, "Showing the view asked ORCID or OpenAlex.");
    }

    // The done-when: the saved figures are shown with the date of the update.
    [TestMethod]
    public void SavedFiguresAreShownWithTheDateOfTheUpdate()
    {
        var harness = new Harness(Library());
        harness.Session.Citations = new SavedCitations(Saved(CitationAnswers.Mine, CitationAnswers.Other), Unreadable: false);
        harness.Citations();

        CitationSummary summary = CitationMetricsService.Summarize([CitationAnswers.Mine, CitationAnswers.Other], 2026);
        CollectionAssert.AreEqual(
            new[] { "52 Citations", "2 h-index", "2 i10-index", "2 g-index", summary.MQuotient!.Value.ToString("N2", CultureInfo.CurrentCulture) + " m-quotient" },
            harness.Page.CitationTiles.Select(tile => tile.Text).ToArray());
        Assert.AreEqual(CitationMetricsService.HDefinition, harness.Page.CitationTiles[1].Definition);
        Assert.AreEqual("The sum of each confirmed work's citations in OpenAlex.", harness.Page.CitationTiles[0].Definition);
        Assert.AreEqual(
            "From OpenAlex on " + CitationAnswers.Retrieved.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + ", for the 2 works you confirmed (ORCID iD 0000-0002-1825-0097).",
            harness.Lines[0]);
        Assert.AreEqual(
            "Citations by year: 2017 0  ·  2018 0  ·  2019 0  ·  2020 0  ·  2021 0  ·  2022 0  ·  2023 0  ·  2024 0  ·  2025 26  ·  2026 26 so far",
            harness.Lines[1]);
        Assert.HasCount(2, harness.Lines);
        Assert.IsTrue(harness.Page.CitationLines[0].IsNote && !harness.Page.CitationLines[1].IsNote);

        // The person's manuscripts, joined by DOI (:171-191): one row, and the other work counted.
        InsightsCitationRow row = (InsightsCitationRow)harness.Page.Cited.Rows.Single();
        CollectionAssert.AreEqual(
            new[] { "A Made-Up Study of Mine", "Journal of Made-Up Results", InsightsWords.Date(Papers.Today.AddDays(-400)), "12", 1.47.ToString("N2", CultureInfo.CurrentCulture) + " (provisional)", "89th", "2" },
            new[] { row.Title, row.Journal, row.Published, row.Citations, row.Fwci, row.Percentile, row.JournalsTried });
        CollectionAssert.AreEqual(
            new[] { "Manuscript", "Journal", "Published", "Citations", "FWCI", "Percentile", "Journals tried" },
            harness.Page.Cited.Columns.Select(column => column.Header).ToArray());
        Assert.AreEqual("Your manuscripts in PaperRoute with their citations. Press Enter to open the selected manuscript.", harness.Page.Cited.Name);
        Assert.AreEqual(CitationMetricsService.FwciDefinition, harness.Page.Cited.Columns[4].Note);
        Assert.AreEqual("Among works of the same type, year, and field, in OpenAlex.", harness.Page.Cited.Columns[5].Note);
        Assert.AreEqual("Other works on your record: 1 (not tracked in PaperRoute).", harness.Page.OtherWorksLine);
        Assert.StartsWith(CitationMetricsService.HDefinition, harness.Page.CitationsNotes);
        Assert.IsTrue(harness.Page.UpdateCitationsCommand.CanExecute(null));
        Assert.IsTrue(harness.Source.Asked.IsEmpty, "Showing the figures asked ORCID or OpenAlex.");
    }

    [TestMethod]
    public void FiguresOfAnotherIdAndFiguresWithNoIdSaySo()
    {
        var harness = new Harness(Library());
        CitationSnapshot saved = Saved(CitationAnswers.Mine);
        saved.Orcid = "0000-0001-5109-3700";
        harness.Session.Citations = new SavedCitations(saved, Unreadable: false);
        harness.Citations();
        Assert.AreEqual("These figures are for another ORCID iD than the one marked as yours (0000-0002-1825-0097). Update to use yours.", harness.Lines[1]);
        Assert.IsTrue(harness.Page.CitationLines[1].IsNotice);

        // Figures, and no iD to update them with (:167).
        var noId = new Harness(Library(), Me(orcid: string.Empty));
        noId.Session.Citations = new SavedCitations(Saved(CitationAnswers.Mine), Unreadable: false);
        noId.Citations();
        Assert.AreEqual("To update, mark yourself in Authors & Affiliations (Edit, then This is me) and add your ORCID iD.", noId.Lines[^1]);
        Assert.IsTrue(noId.Page.OffersUpdate && !noId.Page.UpdateCitationsCommand.CanExecute(null), "Update is on with no iD.");
        Assert.IsTrue(noId.Page.HasCitationTiles);
    }

    [TestMethod]
    public void AFileThatCannotBeReadSaysSoAndCanBeReplaced()
    {
        var harness = new Harness(Library());
        harness.Session.Citations = SavedCitations.CouldNotBeRead;
        harness.Citations();
        Assert.AreEqual("PaperRoute couldn't read your saved citations. Updating them again replaces the file.", harness.Lines[0]);
        Assert.IsTrue(harness.Page.CitationLines[0].IsNotice);
        Assert.StartsWith("See how your published work has been cited, from OpenAlex", harness.Lines[1]);
        Assert.IsTrue(harness.Page.UpdateCitationsCommand.CanExecute(null));
    }

    // The example library: its fictional figures, and no update (:150, 165).
    [TestMethod]
    public void TheExampleShowsFictionalFiguresAndDoesNotUpdate()
    {
        (List<Manuscript> manuscripts, AuthorLibraryData library) = ExampleLibraryService.Create(Papers.Today);
        var harness = new Harness(manuscripts, library, LibraryKind.Example);
        harness.Session.Citations = new SavedCitations(ExampleLibraryService.CreateCitations(Papers.Today, manuscripts), Unreadable: false);
        harness.Citations();
        Assert.AreEqual("Fictional figures for the example library, for 6 works.", harness.Lines[0]);
        Assert.AreEqual("Updating is off in the example library.", harness.Lines[^1]);
        Assert.IsFalse(harness.Page.UpdateCitationsCommand.CanExecute(null), "The example can be updated.");
        Assert.AreEqual(string.Empty, harness.Page.CitationsWhyOff);
        Assert.AreEqual("Example: anchoring effects in clinical risk estimates, a preregistered replication", ((InsightsCitationRow)harness.Page.Cited.Rows.Single()).Title);
        Assert.AreEqual("Other works on your record: 5 (not tracked in PaperRoute).", harness.Page.OtherWorksLine);

        // With no figures the example says so, naming no iD (:118-119).
        var bare = new Harness(manuscripts, library, LibraryKind.Example);
        bare.Citations();
        Assert.StartsWith("See how your published work has been cited, from OpenAlex, an open index of scholarly works. Update from OpenAlex reads the works on your public ORCID record and looks them up", bare.Lines[0]);
        Assert.AreEqual("The example library has no citations to show.", bare.Lines[1]);
        Assert.IsFalse(bare.Page.UpdateCitationsCommand.CanExecute(null));
    }

    // Work offline and the service's own switch (:92-98), heard as they change.
    [TestMethod]
    public async Task WorkOfflineAndTheServiceTurnedOffSayWhyUpdateIsOff()
    {
        var harness = new Harness(Library());
        harness.Session.SavesSettings = true;
        harness.Citations();
        harness.Session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual("You're working offline, so updating is off. Turn off Work offline in Settings to update.", harness.Lines[^1]);
        Assert.IsTrue(harness.Page.CitationLines[^1].IsNotice);
        Assert.IsFalse(harness.Page.UpdateCitationsCommand.CanExecute(null));

        harness.Session.Settings.OnlineServices.WorkOffline = false;
        harness.Session.Settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.Citations);
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.AreEqual("Your citations is turned off in Settings > Online services, so updating is off.", harness.Lines[^1]);
        Assert.IsFalse(harness.Page.UpdateCitationsCommand.CanExecute(null));

        harness.Session.Settings.OnlineServices.TurnedOff.Clear();
        Assert.IsTrue(await harness.Navigator.Services.Online.SaveSettingsAsync());
        Assert.HasCount(1, harness.Lines);
        Assert.IsTrue(harness.Page.UpdateCitationsCommand.CanExecute(null));
        Assert.IsTrue(harness.Source.Asked.IsEmpty);
    }

    // A library that cannot be saved, and one at work: the rule's own lines.
    [TestMethod]
    public void AReadOnlyOrBusyLibrarySaysWhyUpdateIsOff()
    {
        var readOnly = new Harness(Library(), writable: false);
        readOnly.Citations();
        Assert.AreEqual("This library is read-only: nothing changed here is saved.", readOnly.Page.CitationsWhyOff);
        Assert.IsFalse(readOnly.Page.UpdateCitationsCommand.CanExecute(null));

        var busy = new Harness(Library());
        busy.Citations();
        busy.Session.SetWorking(true);
        busy.Dispatcher.RunAll();
        Assert.AreEqual(LibraryWrites.WhyNotNow(busy.Session), busy.Page.CitationsWhyOff);
        Assert.IsFalse(busy.Page.UpdateCitationsCommand.CanExecute(null));
        busy.Session.SetWorking(false);
        busy.Dispatcher.RunAll();
        Assert.AreEqual(string.Empty, busy.Page.CitationsWhyOff);
        Assert.IsTrue(busy.Page.UpdateCitationsCommand.CanExecute(null), "Update stayed off after the work ended.");
    }

    // The whole of it without a window: the button, the lookup, one work
    // left out, Save, and the card showing the saved figures.
    [TestMethod]
    public void TheUpdateGoesThroughThePageToTheSessionAndTheCardShowsIt()
    {
        var harness = new Harness(Library());
        harness.Citations();
        var ui = new InterfaceThread();
        var closed = new List<string>();
        harness.Page.UpdateClosed += (_, e) => closed.Add(e.OpenedBy);
        ui.Do(() => harness.Page.UpdateCitationsCommand.Execute(null));
        StageViewModel panel = harness.Page.Stage.Panel ?? throw new AssertFailedException("The panel did not open.");
        Assert.IsTrue(harness.Page.IsCitationsStageShown && !harness.Page.IsCitationsCardShown, "The panel is not in the card's place.");
        Assert.AreEqual("Update Your Citations", panel.Texts.Title);
        Assert.IsTrue(harness.Source.Asked.IsEmpty, "Opening the panel asked ORCID or OpenAlex.");

        ui.Do(() => panel.RunCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);
        Assert.AreSame(SavedCitations.None, harness.Session.Citations, "The lookup saved something.");
        ui.Do(() =>
        {
            panel.Review!.Rows.Single(row => row.Text == "Somebody Else's Made-Up Study").IsChecked = false;
            panel.ApplyCommand.Execute(null);
        });
        Assert.IsTrue(ui.RunUntil(() => !harness.Page.Stage.IsOpen, StageMachineTests.Limit), panel.StatusLine);

        CollectionAssert.AreEqual(new[] { CitationAnswers.MineDoi }, harness.Session.Citations.Snapshot!.Works.Select(work => work.Doi).ToArray());
        Assert.AreEqual(CitationsDoor.Updated, harness.Log.Last);
        CollectionAssert.AreEqual(new[] { InsightsViewModel.UpdateOpener }, closed);
        Assert.IsTrue(harness.Page.IsCitationsCardShown);
        Assert.AreEqual("12 Citations", harness.Page.CitationTiles[0].Text, "The card does not show the saved figures.");
        Assert.StartsWith("From OpenAlex on ", harness.Lines[0]);
        Assert.HasCount(1, harness.Page.Cited.Rows);
        Assert.AreEqual(string.Empty, harness.Page.OtherWorksLine, "The work left out is counted.");
    }

    // The panel stays, with its review, while another view or page shows,
    // and a visit comes back to it.
    [TestMethod]
    public async Task ThePanelStaysWhileAnotherViewOrPageShows()
    {
        var harness = new Harness(Library());
        harness.Citations();
        harness.Page.UpdateCitationsCommand.Execute(null);
        StageViewModel panel = harness.Page.Stage.Panel!;
        harness.Page.SelectedViewIndex = InsightsViewModel.RoutesIndex;
        Assert.IsTrue(harness.Page.Stage.IsOpen && !harness.Page.IsCitationsStageShown && harness.Page.IsRoutesView);
        harness.Citations();
        Assert.IsTrue(harness.Page.IsCitationsStageShown);

        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        harness.Session.Library.Add(Published("Another Study", "10.5555/made-up.another", 100));
        harness.Session.RaiseChanged();
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Insights)));
        Assert.AreSame(panel, harness.Page.Stage.Panel, "Leaving the page closed the panel.");
        Assert.IsTrue(harness.Page.IsCitationsView && harness.Page.IsCitationsStageShown, "The visit did not come back to the open panel.");
        Assert.Contains("and your 2 published manuscripts with a DOI,", panel.WhatIsSent, "The open panel does not follow the library.");

        panel.CloseCommand.Execute(null);
        Assert.IsTrue(harness.Page.IsCitationsCardShown);
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Insights)));
        Assert.IsTrue(harness.Page.IsJournalsView, "With no panel open a visit does not begin on Your Journals.");
    }

    // An open panel belongs to the iD it was opened for. With another iD
    // marked as the person's meanwhile, coming back closes it, its review
    // unsaved, and the next update asks for the iD marked now.
    [TestMethod]
    public async Task AnOpenPanelClosesWhenAnotherIdIsMarked()
    {
        const string Another = "0000-0001-5109-3700";
        var harness = new Harness(Library());
        harness.Citations();
        var ui = new InterfaceThread();
        ui.Do(() => harness.Page.UpdateCitationsCommand.Execute(null));
        StageViewModel panel = harness.Page.Stage.Panel!;
        ui.Do(() => panel.RunCommand.Execute(null));
        Assert.IsTrue(ui.RunUntil(() => panel.Step == StageStep.Review, StageMachineTests.Limit), panel.StatusLine);

        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        harness.Session.AuthorLibrary = Me(Another);
        harness.Session.RaiseChanged();
        Assert.IsTrue(await harness.Navigator.GoAsync(new PageRequest(PageKey.Insights)));
        Assert.IsFalse(panel.IsOpen || harness.Page.Stage.IsOpen, "The works of the iD marked before can still be saved.");
        Assert.IsTrue(harness.Page.IsCitationsCardShown, "The visit did not come back to Your Citations.");
        Assert.AreEqual("The ORCID iD marked as yours changed, so Update Your Citations was closed. Nothing was saved.", harness.Log.Last);
        Assert.IsEmpty(harness.Session.CitationSavesAsked);
        Assert.Contains("(" + Another + ")", harness.Lines[0]);

        ui.Do(() => harness.Page.UpdateCitationsCommand.Execute(null));
        Assert.Contains("sends your iD, " + Another + ", to ORCID", harness.Page.Stage.Panel!.WhatIsSent);
        Assert.HasCount(1, harness.Source.Asked, "Something was asked before Look Up.");
    }

    [TestMethod]
    public async Task EnterOnARowOpensItsManuscript()
    {
        var harness = new Harness(Library());
        harness.Session.Citations = new SavedCitations(Saved(CitationAnswers.Mine), Unreadable: false);
        harness.Citations();
        harness.Page.Cited.SelectedRow = harness.Page.Cited.Rows[0];
        await harness.Page.OpenSelectedCitedManuscriptCommand.ExecuteAsync(null);
        Assert.AreEqual(
            (PageKey.Manuscript, harness.Session.Library.Single(item => item.Title == "A Made-Up Study of Mine").Id),
            (harness.Navigator.Current!.Page, harness.Navigator.Current.ManuscriptId));
    }

    // Ctrl+C (INSIGHTSCOPY): the row as today's grid copied it, FWCI and
    // Percentile in the words the table shows, not the numbers they sort by.
    [TestMethod]
    public async Task CopyPutsTheRowsWordsOnTheClipboard()
    {
        var harness = new Harness(
        [
            Published("A Made-Up Study of Mine", CitationAnswers.MineDoi, 400),
            Published("A Newer Study", CitationAnswers.LinkedDoi, 30),
        ]);
        harness.Session.Citations = new SavedCitations(Saved(CitationAnswers.Mine, CitationAnswers.Linked), Unreadable: false);
        harness.Citations();
        List<string> copied = [];
        harness.Page.CopyText = text =>
        {
            copied.Add(text);
            return Task.FromResult(true);
        };
        InsightsTable cited = harness.Page.Cited;
        await harness.Page.CopyRowCommand.ExecuteAsync(cited);
        cited.SelectedRow = cited.Rows[1];
        await harness.Page.CopyRowCommand.ExecuteAsync(cited);
        CollectionAssert.AreEqual(
            new[]
            {
                string.Join('\t', "A Newer Study", "Made-Up Quarterly", InsightsWords.Date(Papers.Today.AddDays(-30)), "3", "Not available", "Not available", "0"),
                string.Join('\t', "A Made-Up Study of Mine", "Journal of Made-Up Results", InsightsWords.Date(Papers.Today.AddDays(-400)), "12", 1.47.ToString("N2", CultureInfo.CurrentCulture) + " (provisional)", "89th", "0"),
            },
            copied);
    }

    // FWCI and Percentile sort by their numbers, and a work without one is
    // last going up and going down (:270-286); rows start newest first.
    [TestMethod]
    public void TheTableSortsAndKeepsNotAvailableLast()
    {
        var harness = new Harness(
        [
            Published("A Made-Up Study of Mine", CitationAnswers.MineDoi, 400),
            Published("An Older Study", CitationAnswers.OtherDoi, 900),
            Published("A Newer Study", CitationAnswers.LinkedDoi, 30),
        ]);
        harness.Session.Citations = new SavedCitations(Saved(CitationAnswers.Mine, CitationAnswers.Other, CitationAnswers.Linked), Unreadable: false);
        harness.Citations();
        InsightsTable table = harness.Page.Cited;
        string[] Titles() => [.. table.Rows.Select(row => row.Texts[0])];
        CollectionAssert.AreEqual(new[] { "A Newer Study", "A Made-Up Study of Mine", "An Older Study" }, Titles(), "Not by the published date, newest first.");
        Assert.AreEqual("Not available", ((InsightsCitationRow)table.Rows[0]).Fwci);
        Assert.AreEqual(string.Empty, harness.Page.OtherWorksLine);

        InsightsColumn fwci = table.Columns.Single(column => column.Key == "Fwci");
        table.SortCommand.Execute(fwci);
        CollectionAssert.AreEqual(new[] { "A Made-Up Study of Mine", "An Older Study", "A Newer Study" }, Titles());
        table.SortCommand.Execute(fwci);
        CollectionAssert.AreEqual(new[] { "An Older Study", "A Made-Up Study of Mine", "A Newer Study" }, Titles(), "Not available is not last going down.");

        InsightsColumn percentile = table.Columns.Single(column => column.Key == "Percentile");
        table.SortCommand.Execute(percentile);
        CollectionAssert.AreEqual(new[] { "A Made-Up Study of Mine", "An Older Study", "A Newer Study" }, Titles());
        table.SortCommand.Execute(table.Columns.Single(column => column.Key == "Citations"));
        CollectionAssert.AreEqual(new[] { "A Newer Study", "A Made-Up Study of Mine", "An Older Study" }, Titles());
    }

    private static CitationSnapshot Saved(params CitedWork[] works)
    {
        var snapshot = new CitationSnapshot { Orcid = CitationAnswers.Orcid, Source = JournalFactCatalog.OpenAlexSource, RetrievedUtc = CitationAnswers.Retrieved };
        snapshot.Works.AddRange(works);
        return snapshot;
    }

    private static Manuscript Published(string title, string doi, int publishedDaysAgo)
    {
        Manuscript manuscript = Papers.Paper(title, PaperStage.Published, ManuscriptLocation.Published);
        manuscript.Metadata.Doi = doi;
        manuscript.Metadata.PublishedDate = Papers.Today.AddDays(-publishedDaysAgo);
        return manuscript;
    }

    // One published manuscript with a DOI, sent to two journals, and a draft.
    private static List<Manuscript> Library()
    {
        Manuscript mine = Published("A Made-Up Study of Mine", CitationAnswers.MineDoi, 400);
        mine.Submissions.Add(Papers.Submission(700, (EditorialDecision.RejectedAfterReview, 650, null)));
        JournalSubmission second = Papers.Submission(600, (EditorialDecision.Accepted, 450, null));
        second.JournalName = "Journal of Made-Up Results";
        mine.Submissions.Add(second);
        return [mine, Papers.Paper("A Draft")];
    }

    private static AuthorLibraryData Me(string orcid)
    {
        var library = new AuthorLibraryData();
        library.Authors.Add(new AuthorRecord { GivenName = "Avery", FamilyName = "Example", IsMe = true, Orcid = orcid });
        library.Authors.Add(new AuthorRecord { GivenName = "Blake", FamilyName = "Example", Orcid = "0000-0001-5109-3700" });
        return library;
    }

    // The Insights page as the shell makes it, after the Board, over a
    // person's own library that can be saved unless a test says otherwise.
    private sealed class Harness
    {
        public Harness(IEnumerable<Manuscript> manuscripts, AuthorLibraryData? library = null, LibraryKind kind = LibraryKind.Own, bool writable = true)
        {
            Session = new MemorySession(manuscripts, Papers.Today) { Kind = kind, SaveAnswer = SaveOutcome.Saved(null) };
            Session.Writable(writable);
            Session.AuthorLibrary = library ?? Me("https://orcid.org/0000-0002-1825-0097");
            Log = new DialogLog(new ScriptedDialogs());
            Navigator = new Navigator(PageCatalog.Standard, Session, Log, Dispatcher, new ManualDebouncer());
            Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
            Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Insights)).GetAwaiter().GetResult(), "Insights did not show.");
            Page = Navigator.CurrentPage as InsightsViewModel
                ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Insights page.");
            Page.CitationSource = () => Source;
        }

        public MemorySession Session { get; }

        public DialogLog Log { get; }

        public QueuedUiDispatcher Dispatcher { get; } = new();

        public Navigator Navigator { get; }

        public InsightsViewModel Page { get; }

        public FakeCitationSource Source { get; } = new();

        public string[] Lines => [.. Page.CitationLines.Select(line => line.Text)];

        public void Citations() => Page.SelectedViewIndex = InsightsViewModel.CitationsIndex;
    }
}
