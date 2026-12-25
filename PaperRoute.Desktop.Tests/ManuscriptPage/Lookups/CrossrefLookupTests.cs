using System.Net;
using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Settings;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Lookups;

// DOI & Crossref Metadata on the manuscript's Overview (#422, build 7,
// FINDDOI; target map row 69), beside today's window (CrossrefLookupForm.vb):
// what is sent and when, each way the lookup can end and its words, the
// preview and the choices, and the apply into the page's working copy, which
// the page's Save keeps and its Discard drops. Crossref is FakeCrossref; the
// page, its panel and the gate are the app's, on the test's interface thread;
// the gate's key store is the test's own, never this computer's.
[TestClass]
public sealed class CrossrefLookupTests : KeyStoreDoubleTests
{
    private const string Doi = "10.1000/alpha";

    [TestMethod]
    public void ThePanelOpensWithTheManuscriptsDoiAndAsksNothingYet()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        Assert.IsTrue(page.Lookups.ShowsMetadata);
        Assert.AreEqual("Metadata", OverviewLookups.MetadataLabel);
        Assert.AreEqual("DOI & Crossref Metadata...", CrossrefMetadataStage.OpenText);
        page.OpenCrossref();

        Assert.AreSame(page.Panel, page.Lookups.CrossrefPanel);
        Assert.IsNull(page.Lookups.FindJournalsPanel, "Both places show the one panel.");
        Assert.AreEqual("DOI & Crossref Metadata", page.Panel.Texts.Title);
        Assert.AreEqual(
            "Paste a DOI or doi.org link. PaperRoute will ask Crossref for metadata, show a preview, and only apply the fields you select.",
            page.Panel.Lead);
        Assert.AreEqual("Look Up", page.Panel.RunLabel);
        Assert.AreEqual(Doi, page.CrossrefStage.Input.Doi);
        Assert.AreEqual(
            "To Crossref (api.crossref.org) this DOI: 10.1000/alpha. With it goes PaperRoute's name, version, and web address. Nothing about you, and nothing else from your library, is sent.",
            page.Panel.WhatIsSent);
        Assert.IsEmpty(page.Crossref.Asked, "Crossref was asked before Look Up.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "An open panel is unsaved work.");
    }

    [TestMethod]
    public void AMalformedDoiSaysSoInTodaysWordsAndIsNotSent()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.OpenCrossref("not a doi");

        FieldProblem problem = page.Panel.InputProblems.Single();
        Assert.AreEqual("DOI", problem.Field);
        Assert.AreEqual("Please enter a valid DOI, such as 10.1037/amp0001234.", problem.Message);
        Assert.IsFalse(page.Panel.RunCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, page.Panel.WhatIsSent);

        page.Do(() => page.CrossrefStage.Input.Doi = string.Empty);
        Assert.AreEqual(CrossrefMetadataStage.InvalidDoi, page.Panel.InputProblems.Single().Message, "An empty box is looked up.");
        page.Do(() => page.CrossrefStage.Input.Doi = "https://doi.org/" + Doi);
        Assert.IsEmpty(page.Panel.InputProblems);
        Assert.IsTrue(page.Panel.RunCommand.CanExecute(null));
        Assert.IsEmpty(page.Crossref.Asked);
    }

    [TestMethod]
    public void ADoiLinkIsSentAsItsDoiAndTheLookupChangesNothing()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(paper => paper.Metadata.Doi = string.Empty));
        page.Crossref.Gives(Doi, FakeCrossref.Work(Doi));
        page.OpenCrossref("  https://doi.org/" + Doi + " ");
        Assert.Contains("this DOI: " + Doi + ".", page.Panel.WhatIsSent);
        page.RunToReview();

        CollectionAssert.AreEqual(new[] { Doi }, page.Crossref.Asked.ToArray(), "Not the DOI alone, once.");
        Assert.IsTrue(page.Crossref.Threads.All(at => at.Thread != Environment.CurrentManagedThreadId && at.Context is not InterfaceThread), "The lookup ran on the interface thread.");
        Assert.AreEqual(string.Empty, page.Working.Metadata.Doi, "The lookup itself changed the manuscript.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "A review not applied is unsaved work.");
        Assert.AreEqual(0, page.Store.Writes, "The lookup saved something.");
        Assert.AreEqual("Crossref match found. Review the preview and choose what PaperRoute should apply.", page.Panel.StatusLine);
    }

    [TestMethod]
    public void ADoiCrossrefDoesNotHaveSaysSoInTodaysWords()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
        page.Crossref.Gives(Doi, null);
        page.OpenCrossref();

        Assert.AreEqual("Crossref did not find a work for that DOI.", page.RunToFailure());
        Assert.AreEqual(Doi, page.CrossrefStage.Input.Doi, "The box lost its text.");
        Assert.IsTrue(page.Panel.RunCommand.CanExecute(null), "Another DOI cannot be tried.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // Each failed answer in the words today's window shows (OnlineAccess.Describe).
    [TestMethod]
    public void AFailedLookupSaysWhatIsWrongAndWhatToDo()
    {
        (Exception Failure, string Words)[] cases =
        [
            (new HttpRequestException("no route"), "PaperRoute couldn't reach Crossref. Check your internet connection, then try again."),
            (new HttpRequestException("refused", null, HttpStatusCode.Forbidden), "Crossref refused the request. If you added a key, check it in Settings > Preferences > Online services."),
            (new HttpRequestException("busy", null, HttpStatusCode.TooManyRequests), "Crossref is busy and asked PaperRoute to wait. Try again in a minute."),
            (new HttpRequestException("down", null, HttpStatusCode.ServiceUnavailable), "Crossref had a problem on its side (HTTP 503). Try again later."),
            (new TaskCanceledException("slow", new TimeoutException()), "Crossref didn't answer in time. Try again later."),
            (new JsonException("'<' is an invalid start of a value."), "Crossref sent an answer PaperRoute could not read. Try again later."),
            (new OnlineServiceBlockedException(OnlineServiceCatalog.Find(OnlineServiceCatalog.Crossref), OnlineBlockReason.WorkOffline),
                "Work offline is on, so PaperRoute didn't go online. To use DOI lookup (Crossref), turn off Work offline in Settings > Preferences > Online services."),
        ];
        foreach ((Exception failure, string words) in cases)
        {
            LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
            page.Crossref.Fails(Doi, failure);
            page.OpenCrossref();
            Assert.AreEqual(words, page.RunToFailure());
            Assert.IsFalse(page.Frame.HasUnsavedWork, "A failed lookup changed the manuscript.");
            Assert.IsTrue(page.Panel.RunCommand.CanExecute(null), "The lookup cannot be tried again after: " + words);
        }
    }

    // Today the button stays on while Work offline is on and its window says
    // why; here the panel does, and Look Up is off.
    [TestMethod]
    public void WorkOfflineAndTheServiceTurnedOffSayWhyLookUpIsOff()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
        page.ChangeGate(settings => settings.WorkOffline = true);
        Assert.AreEqual(string.Empty, page.Lookups.CrossrefWhyOff);
        page.OpenCrossref();
        Assert.AreEqual(
            "Work offline is on, so PaperRoute didn't go online. To use DOI lookup (Crossref), turn off Work offline in Settings > Preferences > Online services.",
            page.Panel.BlockReason);
        Assert.IsFalse(page.Panel.RunCommand.CanExecute(null));

        page.ChangeGate(settings =>
        {
            settings.WorkOffline = false;
            settings.TurnedOff.Add(OnlineServiceCatalog.Crossref);
        });
        Assert.AreEqual("DOI lookup (Crossref) is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.", page.Panel.BlockReason);
        Assert.IsFalse(page.Panel.RunCommand.CanExecute(null));

        page.ChangeGate(settings => settings.TurnedOff.Clear());
        Assert.AreEqual(string.Empty, page.Panel.BlockReason);
        Assert.IsTrue(page.Panel.RunCommand.CanExecute(null));
        Assert.IsEmpty(page.Crossref.Asked);
    }

    [TestMethod]
    public void WorkOfflineTurnedOnDuringTheLookupStopsIt()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(), appGate: true);
        page.Crossref.Waits(Doi);
        page.OpenCrossref();
        page.Press(page.Panel.RunCommand);
        page.WaitFor(() => page.Crossref.Asked.Count == 1, "The lookup did not start.");
        Assert.AreEqual(StageStep.Running, page.Panel.Step);

        page.ChangeGate(settings => settings.WorkOffline = true);
        page.WaitFor(() => page.Panel.Step == StageStep.Input, "The lookup went on with Work offline on.");
        Assert.AreEqual("The lookup was stopped. Nothing was changed.", page.Panel.StatusLine);
        Assert.StartsWith("Work offline is on", page.Panel.BlockReason);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    [TestMethod]
    public void StopMidwayEndsTheLookupAndChangesNothing()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Crossref.Waits(Doi);
        page.OpenCrossref();
        page.Press(page.Panel.RunCommand);
        page.WaitFor(() => page.Crossref.Asked.Count == 1, "The lookup did not start.");

        // The run's sentence comes from the worker to the interface thread.
        page.WaitFor(() => page.Panel.StatusLine.Length > 0, "The running lookup says nothing.");
        Assert.AreEqual("Looking up Crossref metadata...", page.Panel.StatusLine);
        page.Press(page.Panel.StopCommand);
        page.WaitFor(() => page.Panel.Step == StageStep.Input, "Stop did not end the lookup.");

        Assert.AreEqual("The lookup was stopped. Nothing was changed.", page.Panel.StatusLine);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.IsTrue(page.Panel.RunCommand.CanExecute(null));
    }

    // ConfigureDefaults (CrossrefLookupForm.vb:601-624): the DOI always, the
    // others only where the manuscript's own field is empty.
    [TestMethod]
    public void TheChoicesStartCheckedOnlyWhereTheManuscriptHasNothing()
    {
        var library = new AuthorLibraryData();
        library.Authors.Add(new AuthorRecord { GivenName = "Grace", FamilyName = "Hopper" });
        LookupsTestPage page = LookupsTestPage.Open(Paper(), library);
        page.Crossref.Gives(Doi, WorkWithAuthors());
        page.OpenCrossref();
        page.RunToReview();
        IReadOnlyList<UseRow> rows = page.Panel.Review!.Rows;

        CollectionAssert.AreEqual(
            new[] { "DOI", "Title", "Journal and publication details", "Abstract and keywords", "Add missing structured authors and affiliations" },
            rows.Select(row => row.Text).ToArray());
        CollectionAssert.AreEqual(new[] { true, false, true, true, true }, rows.Select(row => row.IsChecked).ToArray(), "Alpha Study has a title of its own, and nothing else.");
        Assert.AreEqual("Apply selected", page.Panel.Texts.ReviewListName);
        Assert.AreEqual("Apply Selected", page.Panel.ApplyLabel);
        Assert.AreEqual(
            "PaperRoute will not change manuscript stage, shelf/location, target journal, or existing author order. New Crossref authors are only added when selected.",
            page.Panel.Lead);

        CollectionAssert.AreEqual(new[] { "The published work", "Alpha Study" }, rows[1].Facts.Select(fact => fact.Value).ToArray());
        Assert.AreEqual("Crossref: The published work  ·  Now: Alpha Study", rows[1].FactsLine);
        CollectionAssert.AreEqual(
            new[] { "Journal of Examples; 2025-03-01; volume 12; issue 3; pages 101-119; Example Press; https://doi.org/10.1000/alpha", "empty" },
            rows[2].Facts.Select(fact => fact.Value).ToArray());
        CollectionAssert.AreEqual(
            new[] { "What was asked, how, and what was found.  Keywords: memory; learning", "empty" },
            rows[3].Facts.Select(fact => fact.Value).ToArray());
        CollectionAssert.AreEqual(new[] { "2 authors, 1 new to your library", "empty" }, rows[4].Facts.Select(fact => fact.Value).ToArray());

        var preview = (CrossrefPreview)page.Panel.Review.ExtraPart!;
        string[] expected =
        [
            "DOI: 10.1000/alpha",
            "Title: The published work",
            "Journal: Journal of Examples",
            "Published: 2025-03-01",
            "Volume: 12",
            "Issue: 3",
            "Pages: 101-119",
            "Publisher: Example Press",
            "URL: https://doi.org/10.1000/alpha",
            "Keywords: memory; learning",
            "",
            "Abstract",
            "What was asked, how, and what was found.",
            "",
            "Authors",
            "1. Ada Lovelace | ORCID 0000-0002-1825-0097 | new author",
            "2. Grace Hopper | matches Grace Hopper",
        ];
        Assert.AreEqual(string.Join(Environment.NewLine, expected), preview.Text);

        // A manuscript with values of its own keeps them unless asked.
        LookupsTestPage full = LookupsTestPage.Open(Paper(paper =>
        {
            paper.Metadata.PublicationJournal = "Kept Journal";
            paper.Metadata.AbstractText = "Kept abstract.";
            paper.Authors.Add(new ManuscriptAuthor { AuthorId = Guid.NewGuid() });
        }));
        full.Crossref.Gives(Doi, WorkWithAuthors());
        full.OpenCrossref();
        full.RunToReview();
        CollectionAssert.AreEqual(new[] { true, false, false, false, false }, full.Panel.Review!.Rows.Select(row => row.IsChecked).ToArray());
        Assert.AreEqual("Kept Journal", full.Row("Journal and publication details").Facts[1].Value);
    }

    // Done when: the chosen fields land in the Overview, the Save bar keeps
    // them, and the fields not chosen stay.
    [TestMethod]
    public void TheChosenFieldsLandInThePageAndSaveKeepsThem()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper(paper => paper.Metadata.AbstractText = "My own abstract."));
        page.Crossref.Gives(Doi, FakeCrossref.Work(Doi));
        page.OpenCrossref();
        page.RunToReview();
        Assert.IsFalse(page.Row("Abstract and keywords").IsChecked);
        Assert.IsFalse(page.Row("Title").IsChecked);
        page.Apply();

        Assert.IsNull(page.Lookups.Slot!.Panel, "The panel stayed open after Apply Selected.");
        CollectionAssert.AreEqual(new[] { "Applied the Crossref metadata you selected. Save the manuscript page to keep it." }, page.Notices.Notices);
        CollectionAssert.AreEqual(new[] { OverviewLookups.CrossrefOpener }, page.ClosedBy);
        Manuscript working = page.Working;
        Assert.AreEqual("Journal of Examples", working.Metadata.PublicationJournal);
        Assert.AreEqual("Example Press", working.Metadata.Publisher);
        Assert.AreEqual(new DateTime(2025, 3, 1), working.Metadata.PublishedDate);
        Assert.AreEqual("12", working.Metadata.Volume);
        Assert.AreEqual("3", working.Metadata.Issue);
        Assert.AreEqual("101-119", working.Metadata.Pages);
        Assert.AreEqual("https://doi.org/" + Doi, working.Metadata.PublicationUrl);
        Assert.AreEqual("My own abstract.", working.Metadata.AbstractText, "A field not chosen changed.");
        Assert.IsEmpty(working.Metadata.Keywords, "The keywords came without their choice.");
        Assert.AreEqual("Alpha Study", working.Title, "The title changed unasked.");
        Assert.AreEqual("Journal", working.TargetJournal);
        Assert.AreEqual(PaperStage.Draft, working.CurrentStage);

        Assert.IsTrue(page.Frame.HasUnsavedWork, "What was applied does not wait for Save.");
        Assert.AreEqual(string.Empty, page.Saved.Metadata.PublicationJournal ?? string.Empty, "The apply saved by itself.");
        Assert.IsTrue(page.Save());
        Assert.AreEqual("Journal of Examples", page.Saved.Metadata.PublicationJournal);
        Assert.AreEqual("My own abstract.", page.Saved.Metadata.AbstractText);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    [TestMethod]
    public void TitleCheckedTakesCrossrefsTitleAndDiscardDropsIt()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Crossref.Gives(Doi, FakeCrossref.Work(Doi));
        page.OpenCrossref();
        page.RunToReview();
        page.Do(() =>
        {
            foreach (UseRow row in page.Panel.Review!.Rows)
            {
                row.IsChecked = row.Text == "Title";
            }
        });
        page.Apply();
        Assert.AreEqual("The published work", page.Working.Title);
        Assert.AreEqual(string.Empty, page.Working.Metadata.PublicationJournal ?? string.Empty, "A choice not checked was applied.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);

        page.Do(page.Frame.Discard);
        Assert.AreEqual("Alpha Study", page.Working.Title, "Discard kept what was applied.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
        Assert.AreEqual("Alpha Study", page.Saved.Title);
    }

    // The page is not held still behind the panel as behind today's window: a
    // title typed while the review waits is shown, and is not replaced by a
    // box that was checked because there was none.
    [TestMethod]
    public void TheReviewFollowsWhatIsTypedMeanwhile()
    {
        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Crossref.Gives(Doi, FakeCrossref.Work(Doi));
        page.Do(() => page.Overview.TitleText.Text = string.Empty);
        page.OpenCrossref();
        page.RunToReview();
        UseRow title = page.Row("Title");
        Assert.IsTrue(title.IsChecked, "A manuscript with no title does not start with Crossref's checked.");
        Assert.AreEqual("Crossref: The published work  ·  Now: empty", title.FactsLine);

        page.Do(() => page.Overview.TitleText.Text = "Typed meanwhile");
        Assert.AreEqual("Crossref: The published work  ·  Now: Typed meanwhile", title.FactsLine, "The review shows a title the manuscript no longer has.");
        Assert.AreEqual("Title, Crossref: The published work, Now: Typed meanwhile", title.AutomationName);
        Assert.IsFalse(title.IsChecked, "The title typed meanwhile would be replaced unasked.");
        Assert.IsTrue(page.Row("Journal and publication details").IsChecked, "Another choice changed.");

        // Checked by the person, it stays checked while more is typed.
        page.Do(() =>
        {
            title.IsChecked = true;
            page.Overview.TitleText.Text = "Typed meanwhile, twice";
        });
        Assert.IsTrue(title.IsChecked, "The person's own choice was cleared.");
        page.Do(() => title.IsChecked = false);
        page.Apply();
        Assert.AreEqual("Typed meanwhile, twice", page.Working.Title);
        Assert.AreEqual("Journal of Examples", page.Working.Metadata.PublicationJournal);
    }

    // The new people wait in the page's own library records for its Save, as
    // every author the page adds.
    [TestMethod]
    public void NewAuthorsJoinThePageAndTheLibraryOnlyWithSave()
    {
        var library = new AuthorLibraryData();
        var grace = new AuthorRecord { GivenName = "Grace", FamilyName = "Hopper" };
        library.Authors.Add(grace);
        LookupsTestPage page = LookupsTestPage.Open(Paper(), library);
        page.Crossref.Gives(Doi, WorkWithAuthors());
        page.OpenCrossref();
        page.RunToReview();
        page.Apply();

        Assert.HasCount(2, page.Working.Authors);
        Assert.AreEqual(grace.Id, page.Working.Authors[1].AuthorId, "The author the library holds was added again.");
        AuthorRecord ada = page.Frame.Copy.Library.Authors.Single(person => person.FamilyName == "Lovelace");
        Assert.AreEqual(ada.Id, page.Working.Authors[0].AuthorId);
        Assert.HasCount(1, page.Store.AuthorFile.Authors, "The new author reached the library before Save.");
        Assert.IsTrue(page.Save());
        Assert.HasCount(2, page.Store.AuthorFile.Authors);
        Assert.HasCount(2, page.Saved.Authors);
    }

    // Read-only, a save under way, and another manuscript: nothing is applied,
    // and the panel or the button says why.
    [TestMethod]
    public void NothingIsAppliedWhereThePageCannotWrite()
    {
        LookupsTestPage readOnly = LookupsTestPage.Open(Paper(), canSave: false);
        Assert.IsFalse(readOnly.Lookups.OpenCrossrefCommand.CanExecute(null), "A read-only library offers the lookup.");
        Assert.AreEqual(readOnly.Overview.WhyNoWrite, readOnly.Lookups.CrossrefWhyOff);
        Assert.IsGreaterThan(0, readOnly.Lookups.CrossrefWhyOff.Length);

        LookupsTestPage page = LookupsTestPage.Open(Paper());
        page.Crossref.Gives(Doi, FakeCrossref.Work(Doi));
        page.OpenCrossref();
        page.RunToReview();
        page.Do(() => page.Store.CanSave = false);
        page.Apply();
        Assert.IsNotNull(page.Lookups.Slot!.Panel, "The panel closed on a refused apply.");
        Assert.AreEqual(page.Frame.WhyReadOnly is { Length: > 0 } line ? line : LibraryWrites.ReadOnlyLine, page.Panel.StatusLine);
        Assert.AreEqual(string.Empty, page.Working.Metadata.PublicationJournal ?? string.Empty);

        page.Do(() =>
        {
            page.Store.CanSave = true;
            page.Session.SetWorking(true);
        });
        page.Apply();
        Assert.AreEqual(LibrarySaveReport.SavingText, page.Panel.StatusLine);
        Assert.AreEqual(string.Empty, page.Working.Metadata.PublicationJournal ?? string.Empty);
        page.Do(() => page.Session.SetWorking(false));
        page.Apply();
        Assert.AreEqual("Journal of Examples", page.Working.Metadata.PublicationJournal);
    }

    [TestMethod]
    public void AnotherManuscriptShownAbandonsThePanelAndItsDoorRefuses()
    {
        Manuscript other = Papers.Paper("Beta Study");
        LookupsTestPage page = LookupsTestPage.Open(Paper(), others: [other]);
        var door = new ManuscriptCopyDoor(page.Frame);
        Assert.AreEqual(string.Empty, door.WhyNot());
        page.Crossref.Gives(Doi, FakeCrossref.Work(Doi));
        page.OpenCrossref();
        page.RunToReview();

        page.Do(() => page.Frame.Open(other.Id));
        Assert.IsNull(page.Lookups.Slot!.Panel, "The first manuscript's panel shows on the second.");
        CollectionAssert.AreEqual(new[] { false }, page.KeyboardGivenBack, "The keyboard is taken to the lookup's button on the second manuscript.");
        Assert.IsEmpty(page.Notices.Notices);
        Assert.AreEqual("This manuscript is no longer the one shown. Nothing was changed.", door.WhyNot());
        Assert.AreEqual(ManuscriptCopyDoor.AnotherManuscript, door.Apply(working => working.Title = "Changed"));
        Assert.AreEqual("Beta Study", page.Frame.Copy.Working.Title);
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    private static Manuscript Paper(Action<Manuscript>? change = null)
    {
        Manuscript paper = Papers.Paper("Alpha Study");
        paper.Metadata.Doi = Doi;
        change?.Invoke(paper);
        return paper;
    }

    private static CrossrefMetadataSuggestion WorkWithAuthors()
    {
        CrossrefMetadataSuggestion work = FakeCrossref.Work(Doi);
        work.Authors.Add(new CrossrefAuthorSuggestion { GivenName = "Ada", FamilyName = "Lovelace", Orcid = "https://orcid.org/0000-0002-1825-0097" });
        work.Authors.Add(new CrossrefAuthorSuggestion { GivenName = "Grace", FamilyName = "Hopper" });
        return work;
    }
}
