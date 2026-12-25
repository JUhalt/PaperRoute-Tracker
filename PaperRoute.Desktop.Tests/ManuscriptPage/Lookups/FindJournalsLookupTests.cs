using System.Globalization;
using System.Net;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Lookups;

// Find Journals on the Overview's Journal shortlist card (#422, build 7,
// FINDDOI; target map row 71), beside today's window
// (JournalSuggestionsForm.vb): the keywords and exactly what is sent, each
// way the search can end and its words, the journals with their evidence,
// the examples of the journal the keyboard is on, and Add to Shortlist into
// the page's working copy, which its Save keeps. OpenAlex is FakeJournals;
// the key store the gate reads for its hint is the test's own, empty
// (KeyStoreDoubleTests), never this computer's.
[TestClass]
public sealed class FindJournalsLookupTests : KeyStoreDoubleTests
{
    private static DateTime Since => CoreClock.Now.Date.AddYears(-5);

    private static string SinceText => Since.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    [TestMethod]
    public void TheKeywordsAreTheManuscriptsCheckedAndTheTitlesUnchecked()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        Assert.IsTrue(page.Lookups.ShowsFindJournals);
        Assert.AreEqual("Find Journals...", FindJournalsStage.OpenText);
        page.OpenFindJournals();
        FindJournalsInput input = page.JournalsStage.Input;

        Assert.AreSame(page.Panel, page.Lookups.FindJournalsPanel);
        Assert.IsNull(page.Lookups.CrossrefPanel);
        Assert.AreEqual("Journals That Publish Work Like This", page.Panel.Texts.Title);
        Assert.AreEqual(
            "PaperRoute looks in OpenAlex, an open index of published research, for recent journal articles that mention the keywords you check, and groups them by journal. " +
            "Only the keywords you check are sent: never the abstract, notes, or files.",
            page.Panel.Lead);
        CollectionAssert.AreEqual(new[] { "working memory", "ageing", "older adults" }, input.Keywords.Select(row => row.Text).ToArray());
        CollectionAssert.AreEqual(new[] { true, true, false }, input.Keywords.Select(row => row.IsChecked).ToArray());
        Assert.AreEqual("Check the keywords that describe the work. Phrases from the title start unchecked.", input.Hint);
        Assert.IsTrue(input.MatchAll);
        CollectionAssert.AreEqual(new[] { "3 years", "5 years", "10 years" }, input.YearChoices.ToArray());
        Assert.AreEqual("5 years", input.YearChoices[input.SelectedYears]);
        Assert.AreEqual("Search", page.Panel.RunLabel);
        Assert.IsEmpty(page.Journals.Asked, "OpenAlex was asked before Search.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An open panel is unsaved work.");
    }

    // What the person reads before Search is what goes: the checked
    // keywords, every or any, and the years; never the abstract.
    [TestMethod]
    public void WhatSearchSendsIsShownBeforeAndIsExactlyThat()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.OpenFindJournals();
        FindJournalsInput input = page.JournalsStage.Input;
        string with = Environment.NewLine + "With it goes PaperRoute's name, version, and web address, and your OpenAlex key if you added one in Settings. Nothing else from your library is sent.";
        Assert.AreEqual("OpenAlex will receive: \"working memory\" AND \"ageing\" · journal articles published since " + SinceText + with, page.Panel.WhatIsSent);
        Assert.DoesNotContain("abstract kept at home", page.Panel.WhatIsSent);

        page.Do(() =>
        {
            input.NewKeyword = "  recall? (free) ";
            input.AddKeywordCommand.Execute(null);
            input.MatchAny = true;
            input.SelectedYears = 0;
            input.Keywords[1].IsChecked = false;
        });
        Assert.AreEqual(string.Empty, input.NewKeyword);
        Assert.AreEqual("recall free", input.Keywords[^1].Text, "The keyword was not cleaned as today.");
        string since3 = CoreClock.Now.Date.AddYears(-3).ToString("MMM d, yyyy", CultureInfo.CurrentCulture);
        Assert.AreEqual("OpenAlex will receive: \"working memory\" OR \"recall free\" · journal articles published since " + since3 + with, page.Panel.WhatIsSent);
        Assert.AreEqual(
            "https://api.openalex.org/works?search=%22working%20memory%22%20OR%20%22recall%20free%22&filter=from_publication_date:"
            + CoreClock.Now.Date.AddYears(-3).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture)
            + ",type:article,primary_location.source.type:journal&group_by=primary_location.source.id&per_page=" + JournalSuggestionService.JournalsShown.ToString(CultureInfo.InvariantCulture),
            input.Address);
        Assert.AreEqual("Show the exact web address", input.AddressToggleText);
        page.Do(() => input.ToggleAddressCommand.Execute(null));
        Assert.IsTrue(input.ShowsAddress);
        Assert.AreEqual("Hide the web address", input.AddressToggleText);
        Assert.IsEmpty(page.Journals.Asked);

        page.RunToReview();
        JournalSuggestionRequest asked = page.Journals.Asked.Single();
        CollectionAssert.AreEqual(new[] { "working memory", "recall free" }, asked.Keywords.ToArray());
        Assert.IsFalse(asked.MatchAll);
        Assert.AreEqual(CoreClock.Now.Date.AddYears(-3), asked.SinceDate);
        Assert.IsTrue(page.Journals.Threads.All(at => at.Thread != Environment.CurrentManagedThreadId && at.Context is not InterfaceThread), "The search ran on the interface thread.");
    }

    [TestMethod]
    public void NoCheckedKeywordSaysSoAndSendsNothing()
    {
        LookupsTestPage page = LookupsTestPage.Open(Papers.Paper("A"));
        page.OpenFindJournals();
        Assert.AreEqual("Add a keyword or two that describe the work, such as a method or topic.", page.JournalsStage.Input.Hint);
        FieldProblem problem = page.Panel.InputProblems.Single();
        Assert.AreEqual("Keywords to search for", problem.Field);
        Assert.AreEqual("Check at least one keyword.", problem.Message);
        Assert.IsFalse(page.Panel.RunCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, page.Panel.WhatIsSent);
        Assert.AreEqual(string.Empty, page.JournalsStage.Input.Address);
        Assert.IsEmpty(page.Journals.Asked);
    }

    [TestMethod]
    public void TheJournalsComeMostMatchesFirstWithTheirEvidence()
    {
        var library = new AuthorLibraryData();
        library.Journals.Add(new JournalRecord { Name = "Memory Letters", Issns = ["1234-5678"] });
        Manuscript earlier = Papers.Paper("Earlier").With(new JournalSubmission { JournalName = "Journal of Recall", SubmittedDate = new DateTime(2024, 5, 1) });
        Manuscript paper = Paper();
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = "Quarterly of Ageing" });
        LookupsTestPage page = LookupsTestPage.Open(paper, library, [earlier]);
        page.Journals.Gives(request => FakeJournals.Found(
            request,
            FakeJournals.Journal("Journal of Recall", 12, "S2"),
            FakeJournals.Journal("Quarterly of Ageing", 30, "S3"),
            FakeJournals.Journal("Memory Letters", 40, "S1", withExamples: true, "1234-5678")));
        page.OpenFindJournals();
        page.RunToReview();
        IReadOnlyList<UseRow> rows = page.Panel.Review!.Rows;

        CollectionAssert.AreEqual(new[] { "Memory Letters", "Quarterly of Ageing", "Journal of Recall" }, rows.Select(row => row.Text).ToArray());
        Assert.IsTrue(rows.All(row => !row.IsChecked), "A journal starts checked.");
        Assert.AreEqual("Journals that published matching articles", page.Panel.Texts.ReviewListName);
        Assert.AreEqual(
            "Journals that published articles mentioning \"working memory\" AND \"ageing\" since " + SinceText + ", most matches first. Check the ones to add to the shortlist as Considering.",
            page.Panel.Lead);
        CultureInfo culture = CultureInfo.CurrentCulture;
        CollectionAssert.AreEqual(
            new[] { "Example Press", "40", "40 of " + 1000.ToString("N0", culture) + " (" + 0.04.ToString("P1", culture) + ")", "Open access · in DOAJ" },
            rows[0].Facts.Select(fact => fact.Value).ToArray());
        CollectionAssert.AreEqual(
            new[] { "Publisher", "Matching articles", "Of all its articles", "Open access and listed fee" },
            rows[0].Facts.Select(fact => fact.Label).ToArray());
        Assert.AreEqual("In your Journal Library", rows[0].Note);
        Assert.IsFalse(rows[1].CanUse, "A journal on the shortlist can be added again.");
        Assert.AreEqual("On your shortlist", rows[1].Note);
        Assert.AreEqual("Submitted 1×, last 2024", rows[2].Note);
        Assert.AreEqual("Add Checked to Shortlist", page.Panel.ApplyLabel);
        Assert.IsFalse(page.Panel.ApplyCommand.CanExecute(null));
        Assert.AreEqual(
            "Counts come from OpenAlex and favor large journals. They are evidence to read, not a ranking of quality or of your chances. Data from OpenAlex (CC0), "
            + new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc).ToLocalTime().ToString("MMM d, yyyy", culture) + ".",
            page.Panel.SummaryLine);

        page.Do(() => rows[0].IsChecked = true);
        Assert.AreEqual("Add 1 to Shortlist", page.Panel.ApplyLabel);
        page.Do(() => rows[2].IsChecked = true);
        Assert.AreEqual("Add 2 to Shortlist", page.Panel.ApplyLabel);
        Assert.IsFalse(page.Frame.HasUnsavedWork, "A review not applied is unsaved work.");
    }

    // Done when: a chosen journal lands in the shortlist and Save keeps it.
    [TestMethod]
    public void AChosenJournalJoinsTheShortlistAndSaveKeepsIt()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.OpenFindJournals();
        page.RunToReview();
        page.Do(() => page.Row("Memory Letters").IsChecked = true);
        page.Apply();

        Assert.IsNull(page.Lookups.Slot!.Panel);
        CollectionAssert.AreEqual(new[] { "Added 1 journal to the shortlist as Considering. Save the manuscript page to keep it." }, page.Notices.Notices);
        CollectionAssert.AreEqual(new[] { OverviewLookups.FindJournalsOpener }, page.ClosedBy);
        JournalCandidate added = page.Working.JournalShortlist.Single();
        Assert.AreEqual("Memory Letters", added.JournalName);
        Assert.AreEqual(CandidateStatus.Considering, added.Status);
        Assert.AreEqual("S1", added.Evidence.OpenAlexId);
        Assert.AreEqual(40, added.Evidence.MatchingArticles);
        CollectionAssert.AreEqual(new[] { "working memory", "ageing" }, added.Evidence.Keywords.ToArray());
        Assert.AreEqual("A study of Memory Letters", added.Evidence.Examples.Single().Title);
        Assert.AreEqual("Memory Letters", page.Overview.Shortlist.Rows.Single().JournalName, "The card does not show the journal.");

        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.IsEmpty(page.Saved.JournalShortlist, "The journal was saved without Save.");
        Assert.IsTrue(page.Save());
        Assert.AreEqual("Memory Letters", page.Saved.JournalShortlist.Single().JournalName);
        Assert.AreEqual("S1", page.Saved.JournalShortlist.Single().Evidence.OpenAlexId);

        // Found again, it is on the shortlist; two more read "journals".
        page.OpenFindJournals();
        page.RunToReview();
        Assert.IsFalse(page.Row("Memory Letters").CanUse);
        Assert.AreEqual("Added 2 journals to the shortlist as Considering. Save the manuscript page to keep them.", FindJournalsStage.Added(2));
        page.Do(() => page.Row("Journal of Recall").IsChecked = true);
        page.Apply();
        Assert.HasCount(2, page.Working.JournalShortlist);
        page.Do(page.Frame.Discard);
        Assert.AreEqual("Memory Letters", page.Working.JournalShortlist.Single().JournalName, "Discard kept the journal added after the save.");
    }

    [TestMethod]
    public void NoJournalFoundSaysSoAndOffersBack()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Journals.Gives(request => new JournalSuggestionsResult { Request = request });
        page.OpenFindJournals();
        page.Press(page.Panel.RunCommand);
        page.WaitFor(() => page.Panel.Step == StageStep.Review, "The search did not end.");
        Assert.IsEmpty(page.Panel.Review!.Rows);
        Assert.Contains("No journals found for these keywords. Try fewer keywords, match any keyword, or search more years.", page.Panel.StatusLine);
        Assert.IsTrue(page.Panel.BackCommand.CanExecute(null), "Other keywords cannot be tried.");
        page.Press(page.Panel.BackCommand);
        Assert.AreEqual(StageStep.Input, page.Panel.Step);
        Assert.HasCount(3, page.JournalsStage.Input.Keywords, "Back lost the keywords.");
    }

    // A part of the answer that failed is said, and the rest is shown.
    [TestMethod]
    public void WhatOpenAlexCouldNotGiveIsSaidBesideTheRest()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Journals.Gives(request =>
        {
            JournalSuggestionsResult found = FakeJournals.Found(request);
            found.TotalsError = "OpenAlex had a problem on its side (HTTP 503). Try again later.";
            found.DetailsError = "OpenAlex didn't answer in time. Try again later.";
            found.ExamplesError = "OpenAlex is busy and asked PaperRoute to wait. Try again in a minute.";
            return found;
        });
        page.OpenFindJournals();
        page.RunToReview();

        string[] notes =
        [
            "Totals couldn't be loaded: OpenAlex had a problem on its side (HTTP 503). Try again later.",
            "Journal details couldn't be loaded: OpenAlex didn't answer in time. Try again later.",
            "Examples couldn't be loaded: OpenAlex is busy and asked PaperRoute to wait. Try again in a minute.",
        ];
        Assert.AreEqual(string.Join(Environment.NewLine, notes), ((FindJournalsNotes)page.Panel.Review!.ExtraPart!).Text);
        Assert.AreEqual(string.Join(" ", notes), page.Panel.StatusLine);
        Assert.HasCount(2, page.Panel.Review.Rows, "The journals found are not shown.");
    }

    // Each failed search in today's words, with today's ending.
    [TestMethod]
    public void AFailedSearchSaysWhatIsWrongAndThatNothingChanged()
    {
        string hint = " A free OpenAlex key, added in Settings > Preferences > Online services, raises the allowance.";
        (Exception Failure, string Words)[] cases =
        [
            (new HttpRequestException("no route"), "PaperRoute couldn't reach OpenAlex. Check your internet connection, then try again."),
            (new HttpRequestException("refused", null, HttpStatusCode.Unauthorized), "OpenAlex refused the request. If you added a key, check it in Settings > Preferences > Online services."),
            (new HttpRequestException("down", null, HttpStatusCode.BadGateway), "OpenAlex had a problem on its side (HTTP 502). Try again later."),
            (new TaskCanceledException("slow", new TimeoutException()), "OpenAlex didn't answer in time. Try again later."),
            (new InvalidOperationException("OpenAlex sent an answer PaperRoute could not read."), "OpenAlex sent an answer PaperRoute could not read."),
            (new OnlineServiceBusyException("OpenAlex", TimeSpan.FromSeconds(12), dailyAllowanceUsed: false), "OpenAlex is busy and asked PaperRoute to wait about 12 seconds." + hint),
            (new OnlineServiceBlockedException(OnlineServiceCatalog.Find(OnlineServiceCatalog.JournalSuggestions), OnlineBlockReason.ServiceOff),
                "Find journals (OpenAlex) is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online."),
        ];
        foreach ((Exception failure, string words) in cases)
        {
            LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
            page.Journals.Fails(failure);
            page.OpenFindJournals();
            Assert.AreEqual(words + " Nothing was changed.", page.RunToFailure());
            Assert.IsFalse(page.Frame.HasUnsavedWork);
            Assert.IsEmpty(page.Working.JournalShortlist);
            Assert.HasCount(3, page.JournalsStage.Input.Keywords, "The keywords were lost.");
        }

        LookupsTestPage used = LookupsTestPage.Open(Paper(), appGate: true);
        used.Journals.Fails(new OnlineServiceBusyException("OpenAlex", null, dailyAllowanceUsed: true));
        used.OpenFindJournals();
        string line = used.RunToFailure();
        Assert.StartsWith("OpenAlex's free daily allowance is used up. It starts again at ", line);
        Assert.EndsWith("." + hint + " Nothing was changed.", line);
        Assert.IsFalse(used.JournalsStage.IsWaiting, "A used allowance counts seconds down.");
        Assert.IsTrue(used.Panel.RunCommand.CanExecute(null));
    }

    // RefreshWait (JournalSuggestionsForm.vb:459-474): after a busy answer
    // Search waits and counts down.
    [TestMethod]
    public void ABusyAnswerMakesSearchWaitAndCountDown()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
        page.Journals.Fails(new OnlineServiceBusyException("OpenAlex", TimeSpan.FromSeconds(3), dailyAllowanceUsed: false));
        page.OpenFindJournals();
        page.RunToFailure();

        Assert.IsTrue(page.JournalsStage.IsWaiting);
        Assert.IsTrue(page.Wait.IsRunning, "Nothing counts the wait down.");
        Assert.AreEqual("Search (3)", page.Panel.RunLabel);
        Assert.AreEqual("OpenAlex asked PaperRoute to wait: Search is back in 3 seconds.", page.Panel.InputProblems.Single().Message);
        Assert.IsFalse(page.Panel.RunCommand.CanExecute(null));
        page.Do(() => page.Wait.Advance(TimeSpan.FromSeconds(2)));
        Assert.AreEqual("Search (1)", page.Panel.RunLabel);
        Assert.AreEqual("OpenAlex asked PaperRoute to wait: Search is back in 1 second.", page.Panel.InputProblems.Single().Message);
        page.Do(() => page.Wait.Advance(TimeSpan.FromSeconds(1)));
        Assert.AreEqual("Search", page.Panel.RunLabel);
        Assert.IsEmpty(page.Panel.InputProblems);
        Assert.IsTrue(page.Panel.RunCommand.CanExecute(null));
        Assert.IsFalse(page.Wait.IsRunning, "The clock runs on with nothing to count.");
        Assert.HasCount(1, page.Journals.Asked, "The search was sent again unasked.");
    }

    // As today the button is off while the service may not be used, with the
    // gate's sentence under the buttons.
    [TestMethod]
    public void FindJournalsIsOffWithTheGatesReason()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
        Assert.IsTrue(page.Lookups.OpenFindJournalsCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, page.Lookups.FindJournalsLine);

        page.ChangeGate(settings => settings.WorkOffline = true);
        string offline = "Work offline is on, so PaperRoute didn't go online. To use Find journals (OpenAlex), turn off Work offline in Settings > Preferences > Online services.";
        Assert.AreEqual(offline, page.Lookups.FindJournalsWhyOff);
        Assert.AreEqual(offline, page.Lookups.FindJournalsLine);
        Assert.IsFalse(page.Lookups.OpenFindJournalsCommand.CanExecute(null));
        Assert.IsTrue(page.Lookups.OpenCrossrefCommand.CanExecute(null), "DOI & Crossref Metadata... went off with it; today it stays on.");

        page.ChangeGate(settings =>
        {
            settings.WorkOffline = false;
            settings.TurnedOff.Add(OnlineServiceCatalog.JournalSuggestions);
        });
        Assert.AreEqual("Find journals (OpenAlex) is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.", page.Lookups.FindJournalsLine);
        page.ChangeGate(settings => settings.TurnedOff.Clear());
        Assert.IsTrue(page.Lookups.OpenFindJournalsCommand.CanExecute(null));

        // A read-only library: the card's own line says why, once.
        LookupsTestPage readOnly = LookupsTestPage.Open(Paper(), canSave: false);
        Assert.IsFalse(readOnly.Lookups.OpenFindJournalsCommand.CanExecute(null));
        Assert.AreEqual(readOnly.Overview.WhyNoWrite, readOnly.Lookups.FindJournalsWhyOff);
        Assert.AreEqual(string.Empty, readOnly.Lookups.FindJournalsLine, "The page's line is said twice on the card.");
    }

    [TestMethod]
    public void WorkOfflineTurnedOnDuringTheSearchStopsIt()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
        page.Journals.Waits();
        page.OpenFindJournals();
        page.Press(page.Panel.RunCommand);
        page.WaitFor(() => page.Journals.Asked.Count == 1, "The search did not start.");

        // The line comes from the search's own thread, a moment after.
        page.WaitFor(() => page.Panel.StatusLine == "Searching OpenAlex...", "The panel does not say that it searches.");

        page.ChangeGate(settings => settings.WorkOffline = true);
        page.WaitFor(() => page.Panel.Step == StageStep.Input, "The search went on with Work offline on.");
        Assert.AreEqual("The search was stopped. Nothing was changed.", page.Panel.StatusLine);
        Assert.StartsWith("Work offline is on", page.Panel.BlockReason);
        Assert.IsEmpty(page.Working.JournalShortlist);
    }

    [TestMethod]
    public void StopMidwayEndsTheSearchAndChangesNothing()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Journals.Waits();
        page.OpenFindJournals();
        page.Press(page.Panel.RunCommand);
        page.WaitFor(() => page.Journals.Asked.Count == 1, "The search did not start.");
        page.Press(page.Panel.StopCommand);
        page.WaitFor(() => page.Panel.Step == StageStep.Input, "Stop did not end the search.");
        Assert.AreEqual("The search was stopped. Nothing was changed.", page.Panel.StatusLine);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.IsTrue(page.Panel.RunCommand.CanExecute(null));
    }

    // ShowExamplesAsync (:606-649): the examples of the journal the keyboard
    // is on, read once when first needed; a failure is said in their place.
    [TestMethod]
    public void TheExamplesOfTheSelectedJournalAreReadWhenFirstNeeded()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Journals.Examples["S2"] = _ => Task.FromResult(new List<EvidenceExample>
        {
            FakeJournals.Example("Recall in later life", 2024, "10.1000/recall"),
            FakeJournals.Example("No address", null, string.Empty),
        });
        page.OpenFindJournals();
        page.RunToReview();
        Assert.IsEmpty(page.Journals.ExamplesAsked, "Examples were asked for before a journal was selected.");

        UseRow letters = page.Row("Memory Letters");
        var read = (JournalExamples)letters.Detail!;
        page.Do(() => page.Panel.SelectedRow = letters);
        Assert.AreEqual("Recent matching articles in Memory Letters", read.Heading);
        Assert.AreEqual("A study of Memory Letters (2025)", read.Links.Single().Text);
        Assert.IsEmpty(page.Journals.ExamplesAsked, "Examples read with the search were asked for again.");

        UseRow recall = page.Row("Journal of Recall");
        var examples = (JournalExamples)recall.Detail!;
        page.Do(() => page.Panel.SelectedRow = recall);
        Assert.AreEqual("Loading recent matching articles...", examples.Message);
        page.WaitFor(() => examples.Links.Count == 2, "The examples did not come: " + examples.Message);
        CollectionAssert.AreEqual(new[] { "S2" }, page.Journals.ExamplesAsked.ToArray());
        Assert.AreEqual(string.Empty, examples.Message);
        Assert.AreEqual("Recall in later life (2024)", examples.Links[0].Text);
        Assert.AreEqual("https://doi.org/10.1000/recall", examples.Links[0].Address!.AbsoluteUri);
        Assert.IsTrue(examples.Links[1].IsPlain, "An article with no address is a link.");
        Assert.AreEqual("No address", examples.Links[1].Text);
        Assert.IsFalse(page.Panel.IsSideRunning);

        page.Do(() => examples.Links[0].OpenCommand.Execute(null));
        Assert.AreEqual("https://doi.org/10.1000/recall", page.Questions.Opened.Single().AbsoluteUri);

        // Selected again, they are not asked for again; and they go with the journal.
        page.Do(() => page.Panel.SelectedRow = letters);
        page.Do(() => page.Panel.SelectedRow = recall);
        Assert.HasCount(1, page.Journals.ExamplesAsked);
        page.Do(() => recall.IsChecked = true);
        page.Apply();
        Assert.HasCount(2, page.Working.JournalShortlist.Single().Evidence.Examples);
    }

    [TestMethod]
    public void ExamplesThatCannotBeReadSayWhyAndABusyAnswerStopsTheAsking()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
        page.Journals.Gives(request => FakeJournals.Found(request, FakeJournals.Journal("Journal of Recall", 12, "S2"), FakeJournals.Journal("Annals of Memory", 9, "S4")));
        int asked = 0;
        page.Journals.Examples["S2"] = _ => Interlocked.Increment(ref asked) == 1
            ? Task.FromException<List<EvidenceExample>>(new OnlineServiceBusyException("OpenAlex", TimeSpan.FromSeconds(30), dailyAllowanceUsed: false))
            : Task.FromResult(new List<EvidenceExample> { FakeJournals.Example("Recall, later", 2025, "10.1000/later") });
        page.OpenFindJournals();
        page.RunToReview();

        UseRow recall = page.Row("Journal of Recall");
        var examples = (JournalExamples)recall.Detail!;
        page.Do(() => page.Panel.SelectedRow = recall);
        string busy = "Examples couldn't be loaded: OpenAlex is busy and asked PaperRoute to wait about 30 seconds. A free OpenAlex key, added in Settings > Preferences > Online services, raises the allowance.";
        page.WaitFor(() => examples.Message == busy, "The failure was not said: " + examples.Message);
        Assert.IsEmpty(examples.Links);

        // No more is asked while OpenAlex's wait lasts.
        UseRow annals = page.Row("Annals of Memory");
        page.Do(() => page.Panel.SelectedRow = annals);
        Assert.AreEqual(busy, ((JournalExamples)annals.Detail!).Message);
        Assert.HasCount(1, page.Journals.ExamplesAsked);
        Assert.IsTrue(page.Panel.ApplyCommand.CanExecute(null) || !page.Panel.Review!.CheckedRows.Any(), "The journals cannot be added without their examples.");

        // After the wait the examples are asked for again, one journal at a
        // time: the row left while its examples were read gets them, and so
        // does the row the keyboard went to.
        page.Do(() =>
        {
            page.Wait.Now += TimeSpan.FromSeconds(31);
            page.Panel.SelectedRow = recall;
            page.Panel.SelectedRow = annals;
        });
        var late = (JournalExamples)annals.Detail!;
        page.WaitFor(() => late.Links.Count == 1 && !page.Panel.IsSideRunning, "The examples were not asked for after the wait.");
        Assert.AreEqual(string.Empty, late.Message);
        Assert.AreEqual("Recall, later (2025)", examples.Links.Single().Text);
        CollectionAssert.AreEqual(new[] { "S2", "S2", "S4" }, page.Journals.ExamplesAsked.ToArray());
    }

    [TestMethod]
    public void StopEndsTheReadingOfExamplesAndKeepsTheJournals()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Journals.Examples["S2"] = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            return [];
        };
        page.Journals.Gives(request => FakeJournals.Found(request, FakeJournals.Journal("Journal of Recall", 12, "S2"), FakeJournals.Journal("Annals of Memory", 9, "S4")));
        page.OpenFindJournals();
        page.RunToReview();
        UseRow recall = page.Row("Journal of Recall");
        var next = (JournalExamples)page.Row("Annals of Memory").Detail!;
        page.Do(() => page.Panel.SelectedRow = recall);
        page.WaitFor(() => page.Journals.ExamplesAsked.Count == 1, "The examples were not asked for.");
        Assert.IsTrue(page.Panel.IsSideRunning);
        page.Do(() => page.Panel.SelectedRow = page.Row("Annals of Memory"));
        Assert.AreEqual("Loading recent matching articles...", next.Message);
        page.Press(page.Panel.StopCommand);
        page.WaitFor(() => !page.Panel.IsSideRunning, "Stop did not end the reading.");

        Assert.AreEqual(StageStep.Review, page.Panel.Step);
        Assert.HasCount(2, page.Panel.Review!.Rows, "Stop dropped the journals.");

        // The reading ends on its worker; then its line goes.
        page.WaitFor(() => ((JournalExamples)recall.Detail!).Message.Length == 0, "A stopped reading still says it is loading.");
        page.WaitFor(() => next.Message.Length == 0, "The journal the keyboard went to says for good that it is loading.");
        Assert.HasCount(1, page.Journals.ExamplesAsked, "More was asked for after Stop.");
        page.Do(() => recall.IsChecked = true);
        page.Apply();
        Assert.AreEqual("Journal of Recall", page.Working.JournalShortlist.Single().JournalName);
    }

    // RefreshAddButton (:563-569): Add to Shortlist waits for no examples.
    [TestMethod]
    public void AJournalIsAddedWhileExamplesAreRead()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Journals.Examples["S2"] = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            return [];
        };
        page.OpenFindJournals();
        page.RunToReview();
        page.Do(() =>
        {
            page.Row("Memory Letters").IsChecked = true;
            page.Panel.SelectedRow = page.Row("Journal of Recall");
        });
        Assert.IsTrue(page.Panel.IsSideRunning);
        page.Apply();
        Assert.IsNull(page.Lookups.Slot!.Panel, "The panel stayed open.");
        Assert.AreEqual("Memory Letters", page.Working.JournalShortlist.Single().JournalName);
    }

    // Back and another search while the first search's examples are still
    // being given up: the journal selected in the new list gets its own.
    [TestMethod]
    public void AnotherSearchReadsItsExamplesOnceTheFirstReadingHasEnded()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        var slow = new TaskCompletionSource<List<EvidenceExample>>(TaskCreationOptions.RunContinuationsAsynchronously);
        int asked = 0;
        page.Journals.Examples["S2"] = _ => Interlocked.Increment(ref asked) == 1
            ? slow.Task
            : Task.FromResult(new List<EvidenceExample> { FakeJournals.Example("Recall, again", 2025, "10.1000/again") });
        page.OpenFindJournals();
        page.RunToReview();
        page.Do(() => page.Panel.SelectedRow = page.Row("Journal of Recall"));
        page.WaitFor(() => page.Journals.ExamplesAsked.Count == 1, "The examples were not asked for.");
        page.Press(page.Panel.BackCommand);
        page.RunToReview();
        UseRow recall = page.Row("Journal of Recall");
        page.Do(() => page.Panel.SelectedRow = recall);
        slow.SetResult([]);
        var examples = (JournalExamples)recall.Detail!;
        page.WaitFor(() => examples.Links.Count == 1, "The new list's journal has no examples: " + examples.Message);
        Assert.AreEqual("Recall, again (2025)", examples.Links.Single().Text);
    }

    // One panel at a time: a lookup that runs or holds what it found keeps the
    // other's button off, with why; one still at its input gives way.
    [TestMethod]
    public void TheTwoLookupsShareOnePlace()
    {
        Manuscript paper = Paper();
        paper.Metadata.Doi = "10.1000/alpha";
        LookupsTestPage page = LookupsTestPage.Open(paper);
        page.OpenCrossref();
        Assert.IsTrue(page.Lookups.IsCrossrefOpen);
        page.OpenFindJournals();
        Assert.IsTrue(page.Lookups.IsFindJournalsOpen, "A panel at its input did not give way.");
        Assert.IsFalse(page.Lookups.IsCrossrefOpen);
        CollectionAssert.AreEqual(new[] { OverviewLookups.CrossrefOpener }, page.ClosedBy);

        page.RunToReview();
        Assert.AreEqual("Finish or close Journals That Publish Work Like This first.", page.Lookups.CrossrefWhyOff);
        Assert.IsFalse(page.Lookups.OpenCrossrefCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, page.Lookups.FindJournalsWhyOff);

        // Its own button, pressed again, puts the keyboard into the panel.
        StageViewModel open = page.Panel;
        page.Press(page.Lookups.OpenFindJournalsCommand);
        Assert.AreSame(open, page.Panel, "The panel was opened again, and what it found dropped.");
        Assert.AreEqual(1, page.PanelFocusAsked);

        page.Press(page.Panel.CloseCommand);
        Assert.IsNull(page.Lookups.Slot!.Panel);
        Assert.AreEqual(OverviewLookups.FindJournalsOpener, page.ClosedBy[^1]);
        Assert.IsTrue(page.KeyboardGivenBack[^1], "A panel closed by the person keeps the keyboard from its button.");
        Assert.IsTrue(page.Lookups.OpenCrossrefCommand.CanExecute(null));
        Assert.IsEmpty(page.Notices.Notices, "Closing without adding said something.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // The card's own editor open: Find Journals... is off as Add Journal... is.
    [TestMethod]
    public void FindJournalsFollowsTheCardsOwnButtons()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        JournalShortlist card = page.Overview.Shortlist;
        page.Press(card.AddCommand);
        Assert.IsFalse(card.CanAct);
        Assert.IsFalse(page.Lookups.OpenFindJournalsCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, page.Lookups.FindJournalsLine, "The open editor needs a sentence.");
    }

    private static Manuscript Paper()
    {
        Manuscript paper = Papers.Paper("Working memory in older adults");
        paper.Metadata.Keywords = ["working memory", "ageing"];
        paper.Metadata.AbstractText = "An abstract kept at home.";
        return paper;
    }
}
