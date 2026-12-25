using System.Globalization;
using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// Check for Publications as a stage (#422, build 7, PUBCHECK; target map row
// 44), beside today's window (Forms\PublicationCheckForm.vb): which
// manuscripts are listed and checked, what is sent, the run and each way it
// can end, what is recorded when it ends, each match with its evidence, and
// Mark Published, Ignore and Review Match. The answers are FakePublications';
// the check is the core's own, and the machine the app's, on the test's
// interface thread.
[TestClass]
public sealed class CheckForPublicationsStageTests
{
    private const string Alpha = "Alpha study of working memory training";
    private const string Beta = "Beta survey of open materials practices";
    private const string Gamma = "Gamma trial of spaced retrieval practice";
    private const string Delta = "Delta analysis of sleep and consolidation";
    private const string Epsilon = "Epsilon notes on reading fluency";
    private const string Zeta = "Zeta null result on priming effects";
    private const string AlphaDoi = "10.1000/alpha";
    private const string BetaPreprint = "10.1000/beta.preprint";
    private const string BetaDoi = "10.1000/beta";
    private const string GammaDoi = "10.1000/gamma";
    private const string Orcid = "0000-0002-1825-0097";
    private const string Kept = " Any you leave stay on the Deadlines page, under No date.";

    private static readonly DateTime s_published = Papers.Today.AddDays(-20);

    [TestMethod]
    public void EveryManuscriptNotPublishedIsListedAndThoseSentToAJournalAreChecked()
    {
        var flow = new Flow();
        CollectionAssert.AreEqual(
            new[]
            {
                Alpha + "  ·  Submitted  ·  Journal A",
                Beta + "  ·  Under review  ·  Journal B",
                Delta + "  ·  Accepted  ·  Journal of Examples",
                Gamma + "  ·  Revision  ·  Journal C",
                Epsilon + "  ·  Draft",
                Zeta + "  ·  File Drawer  ·  Journal Z",
            },
            flow.Rows.Select(row => row.Text).ToArray(),
            "Not today's lines, those sent to a journal first, each group by title.");
        CollectionAssert.AreEqual(new[] { true, true, true, true, false, false }, flow.Rows.Select(row => row.IsChecked).ToArray());
        Assert.IsTrue(flow.Rows.All(row => row.CanUse), "Today any of them can be checked.");
        CollectionAssert.AreEqual(
            new[] { string.Empty, string.Empty, string.Empty, string.Empty, CheckForPublicationsStage.NotSentYet, CheckForPublicationsStage.InFileDrawer },
            flow.Rows.Select(row => row.Note).ToArray(),
            "A manuscript left unchecked does not say why.");
        Assert.AreEqual("Manuscripts to check", flow.Adapter.Input.List.Name);
        Assert.AreEqual("1 manuscript is not listed because it is already published.", flow.Adapter.Input.List.Note);
        Assert.AreEqual("4 of 6 selected", flow.Adapter.Input.SelectedLine);

        Assert.AreEqual("Check for Publications", flow.Machine.Texts.Title);
        Assert.AreEqual(CheckForPublicationsStage.Introduction, flow.Machine.Lead);
        Assert.AreEqual("What Check will send", flow.Machine.WhatIsSentName);
        Assert.AreEqual("Cancel", flow.Machine.CloseLabel, "Before a check there is something to cancel.");
    }

    [TestMethod]
    public void ALibraryWithNothingToCheckSaysWhy()
    {
        var empty = new Flow([]);
        Assert.AreEqual("Add a manuscript first; there is nothing to check yet.", empty.Machine.InputProblems.Single().Message);
        Assert.IsFalse(empty.Machine.RunCommand.CanExecute(null));

        var published = new Flow([Papers.Paper("Out already", PaperStage.Published, ManuscriptLocation.Published)]);
        Assert.AreEqual("Every manuscript is already on the Published shelf.", published.Machine.InputProblems.Single().Message);
        Assert.IsFalse(published.Machine.RunCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, published.Adapter.Input.List.Note, "The same is said twice.");
        Assert.AreEqual(string.Empty, published.Adapter.Input.SelectedLine);
    }

    [TestMethod]
    public void TheButtonCountsWhatIsCheckedAndSelectAllAndNoneSetEveryBox()
    {
        var flow = new Flow();
        Assert.AreEqual("Check 4 Manuscripts", flow.Machine.RunLabel);
        flow.Adapter.Input.SelectNoneCommand.Execute(null);
        Assert.AreEqual(("Check 0 Manuscripts", "0 of 6 selected"), (flow.Machine.RunLabel, flow.Adapter.Input.SelectedLine));
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null), "A check of nothing is offered.");
        Assert.AreEqual(CheckForPublicationsStage.NoneChecked, flow.Machine.InputProblems.Single().Message);
        Assert.AreEqual("Nothing: no manuscript is checked.", flow.Machine.WhatIsSent);

        flow.Rows[4].IsChecked = true;
        Assert.AreEqual(("Check 1 Manuscript", "1 of 6 selected"), (flow.Machine.RunLabel, flow.Adapter.Input.SelectedLine));
        Assert.IsTrue(flow.Machine.RunCommand.CanExecute(null));
        flow.Adapter.Input.SelectAllCommand.Execute(null);
        Assert.AreEqual(("Check 6 Manuscripts", "6 of 6 selected"), (flow.Machine.RunLabel, flow.Adapter.Input.SelectedLine));
    }

    // The iD of the author marked "This is me" is offered and checked; typing
    // one checks the box and clearing it clears the box, as today; an iD that
    // is not one holds the check back in the validator's words.
    [TestMethod]
    public void TheOrcidBoxStartsWithTheAuthorMarkedAsMeAndIsCheckedWhenItHasAnId()
    {
        var mine = new Flow(orcidOfMe: Orcid);
        Assert.AreEqual((Orcid, true), (mine.Adapter.Input.Orcid, mine.Adapter.Input.IncludeOrcid));

        var flow = new Flow();
        Assert.AreEqual((string.Empty, false), (flow.Adapter.Input.Orcid, flow.Adapter.Input.IncludeOrcid));
        flow.Adapter.Input.Orcid = "1234";
        Assert.IsTrue(flow.Adapter.Input.IncludeOrcid, "Typing an iD did not check the box.");
        FieldProblemOf(flow, "ORCID iD", "Please enter a valid ORCID iD, such as 0000-0002-1825-0097.");
        Assert.IsFalse(flow.Machine.RunCommand.CanExecute(null));

        flow.Adapter.Input.IncludeOrcid = false;
        Assert.IsEmpty(flow.Machine.InputProblems, "An iD that is not asked about holds the check back.");
        flow.Adapter.Input.Orcid = "https://orcid.org/" + Orcid;
        Assert.IsTrue(flow.Adapter.Input.IncludeOrcid);
        Assert.IsEmpty(flow.Machine.InputProblems);
        flow.Adapter.Input.Orcid = string.Empty;
        Assert.IsFalse(flow.Adapter.Input.IncludeOrcid, "Clearing the iD did not clear the box.");
    }

    // What the person reads before the start: today's sentence, then to whom,
    // exactly which DOIs, that titles go too, and the iD. Nothing is asked
    // before the check is started.
    [TestMethod]
    public void WhatWillBeSentIsSaidBeforeAnythingIsAsked()
    {
        var flow = new Flow();
        Assert.AreEqual(
            "Crossref receives the titles and DOIs of the checked manuscripts; ORCID is only read. Nothing else leaves this computer."
            + " To Crossref (api.crossref.org), one question at a time, for each of the 4 checked manuscripts:"
            + $" its DOI and preprint DOI where it has one ({AlphaDoi}, {BetaPreprint}) and the DOI of any published version Crossref names for it, then its title, unless a DOI gave the answer or the title is too short to search for."
            + " ORCID is not asked. With each question goes PaperRoute's name, version, and web address.",
            flow.Machine.WhatIsSent);

        flow.Adapter.Input.SelectNoneCommand.Execute(null);
        flow.Rows[3].IsChecked = true;
        flow.Adapter.Input.Orcid = "https://orcid.org/" + Orcid;
        Assert.AreEqual(
            "Crossref receives the titles and DOIs of the checked manuscripts; ORCID is only read. Nothing else leaves this computer."
            + " To Crossref (api.crossref.org), one question at a time, for the checked manuscript: its title, unless the title is too short to search for."
            + $" To ORCID (orcid.org and pub.orcid.org): the iD {Orcid}, to read that record's public works."
            + " With each question goes PaperRoute's name, version, and web address.",
            flow.Machine.WhatIsSent);
        Assert.IsEmpty(flow.Source.Asked, "Something was asked before the check was started.");
        Assert.AreEqual(0, flow.Session.SavesAsked);
    }

    // The questions are exactly those it said: the iD once, each DOI, a
    // preprint's published version, and a title only where no DOI answered.
    [TestMethod]
    public void TheCheckAsksOnlyWhatItSaidOffTheInterfaceThreadAndReportsProgress()
    {
        var flow = new Flow();
        flow.Adapter.Input.Orcid = Orcid;
        var said = new List<string>();
        flow.Machine.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(StageViewModel.StatusLine))
            {
                said.Add(flow.Machine.StatusLine);
            }
        };
        flow.RunToReview();

        CollectionAssert.AreEqual(
            new[] { "orcid " + Orcid, "doi " + AlphaDoi, "doi " + BetaPreprint, "doi " + BetaDoi, "title " + Delta, "title " + Gamma },
            flow.Source.Asked.ToArray(),
            "Not the questions it said, each once, in the list's order.");
        CollectionAssert.IsSubsetOf(new[] { "Checking 1 of 4:  " + Alpha, "Checking 4 of 4:  " + Gamma }, said);
        Assert.IsTrue(flow.Source.Threads.All(at => at.Thread != Environment.CurrentManagedThreadId && at.Context is not InterfaceThread), "A question was asked on the interface thread.");
    }

    // Each way a match is found is a row that starts unchecked, with the
    // work found and why beside its manuscript, and what Mark Published
    // will change under it.
    [TestMethod]
    public void EachMatchIsARowWithItsEvidenceThatStartsUnchecked()
    {
        var flow = new Flow();
        flow.Adapter.Input.Orcid = Orcid;
        flow.RunToReview();
        IReadOnlyList<UseRow> rows = flow.Machine.Review!.Rows;
        string date = s_published.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

        CollectionAssert.AreEqual(new[] { Alpha, Beta, Delta, Gamma }, rows.Select(row => row.Text).ToArray());
        Assert.IsFalse(rows.Any(row => row.IsChecked), "A match starts accepted.");
        Assert.IsTrue(rows.All(row => row.CanUse));
        CollectionAssert.AreEqual(
            new[]
            {
                $"May have appeared as: \"{Alpha}\"  ·  Journal of Examples  ·  {date}  ·  DOI {AlphaDoi}  ·  Why: The manuscript's DOI now resolves to this article.",
                $"May have appeared as: \"{Beta}: the published version\"  ·  Journal of Examples  ·  {date}  ·  DOI {BetaDoi}  ·  Why: The manuscript's preprint links to this published version.",
                $"May have appeared as: \"{Delta}\"  ·  Journal of Examples  ·  Why: The ORCID record lists a work with the same title.",
                $"May have appeared as: \"{Gamma}\"  ·  Journal of Examples  ·  {date}  ·  DOI {GammaDoi}  ·  Why: Crossref lists a work with the same title.",
            },
            rows.Select(row => row.FactsLine).ToArray());
        Assert.AreEqual(
            "PaperRoute will: Move it to the Published shelf with the stage Published, from " + s_published.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture) + "."
            + $" Add \"Published in Journal of Examples (DOI {GammaDoi}). Marked from a publication check.\" to its history."
            + " Change the journal from Journal C to Journal of Examples."
            + " Fill empty fields: DOI, Journal, Publisher, Publication date, Volume, Issue, Pages, Publication URL. Fields that already have a value are kept."
            + " Recorded submissions and decisions are left as they are.",
            rows[3].Note,
            "Not what today's confirmation lists.");

        Assert.AreEqual("Checked 4 manuscripts. 4 possible publications to review." + Kept, flow.Machine.StatusLine);
        Assert.AreEqual(CheckForPublicationsStage.MayHaveAppeared, flow.Machine.Lead);
        Assert.AreEqual("Possible publications", flow.Machine.Texts.ReviewListName, "The list is not named as in today's window.");
        Assert.IsFalse(flow.Machine.ApplyCommand.CanExecute(null), "Mark Published is on with nothing accepted.");
        rows[0].IsChecked = true;
        Assert.AreEqual("Mark 1 Published and Save the Library", flow.Machine.ApplyLabel);
        rows[1].IsChecked = true;
        Assert.AreEqual("Mark 2 Published and Save the Library", flow.Machine.ApplyLabel);
        Assert.AreEqual("Close", flow.Machine.CloseLabel, "What was found is kept: there is nothing to cancel.");
        CollectionAssert.AreEqual(new[] { "Review Match", "Ignore" }, rows[0].Actions.Select(action => action.Label).ToArray());
        CollectionAssert.AreEqual(new[] { "Ignore" }, rows[2].Actions.Select(action => action.Label).ToArray(), "A match with no DOI or address offers a page to open.");
    }

    // Today's RecordMatches: what was found is on its manuscripts, to be
    // answered, in one save, before anything is chosen.
    [TestMethod]
    public void WhatWasFoundIsRecordedAndSavedWhenTheCheckEnds()
    {
        var flow = new Flow();
        flow.RunToReview();
        Assert.AreEqual(1, flow.Session.SavesAsked, "Three manuscripts are one save.");
        foreach (string title in new[] { Alpha, Beta, Gamma })
        {
            Assert.AreEqual(PublicationMatchStatus.Pending, flow.Record(title).PublicationMatches.Single().Status, title);
        }

        Assert.AreEqual((PaperStage.Submitted, ManuscriptLocation.Pipeline, "Journal A"), StateOf(flow.Record(Alpha)), "A match changed its manuscript.");
        Assert.AreEqual("Checked 4 manuscripts. 3 possible publications to review." + Kept, flow.Machine.StatusLine);

        // With nothing found nothing is saved, and only Close and Back are left.
        var none = new Flow();
        none.Adapter.Input.SelectNoneCommand.Execute(null);
        none.Rows[2].IsChecked = true;
        none.RunToReview();
        Assert.AreEqual("Checked 1 manuscript. No new possible publications.", none.Machine.StatusLine);
        Assert.AreEqual((0, false, "Close"), (none.Session.SavesAsked, none.Machine.HasRows, none.Machine.CloseLabel));
    }

    [TestMethod]
    public void AFailedSaveOfWhatWasFoundTakesItBackOutAndSaysItWasNotKept()
    {
        var flow = new Flow();
        flow.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        string before = JsonSerializer.Serialize(flow.Session.Library);
        flow.RunToReview();

        Assert.AreEqual(before, JsonSerializer.Serialize(flow.Session.Library), "A record kept a match that was not saved.");
        Assert.AreEqual(
            "Checked 4 manuscripts. 3 possible publications found, but PaperRoute could not save them, so they were not kept."
            + " Check again once your library can be saved. PaperRoute could not save your data: The disk is full.",
            flow.Machine.StatusLine);
        Assert.IsTrue(flow.Machine.Review!.Rows.All(row => !row.CanUse && !row.IsChecked && row.Note == CheckForPublicationsStage.NotKeptUnsaved && row.Actions.Count == 0),
            "A match that is not kept can still be answered.");
        Assert.IsFalse(flow.Machine.ApplyCommand.CanExecute(null));
        Assert.IsTrue(flow.Machine.CanGoBack, "There is no way to check again.");

        var one = new Flow();
        one.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        one.Adapter.Input.SelectNoneCommand.Execute(null);
        one.Rows[0].IsChecked = true;
        one.RunToReview();
        Assert.StartsWith("Checked 1 manuscript. 1 possible publication found, but PaperRoute could not save it, so it was not kept. Check again once your library can be saved.", one.Machine.StatusLine);
    }

    // Mark Published fills what today's does and saves once: the stage, the
    // shelf, the journal, the publication's fields, a history entry and the
    // match's answer. A match that was not accepted is left to be answered.
    [TestMethod]
    public void AnAcceptedMatchMarksItsManuscriptPublishedInOneSave()
    {
        var flow = new Flow();
        flow.RunToReview();
        Manuscript gamma = flow.Record(Gamma);
        flow.Row(Gamma).IsChecked = true;
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "Mark Published did not close the panel: " + flow.Machine.StatusLine);

        Assert.AreEqual($"Marked \"{Gamma}\" published.", flow.Closed!.Notice);
        Assert.AreEqual(2, flow.Session.SavesAsked, "One save for what was found and one for Mark Published.");
        Assert.AreEqual((PaperStage.Published, ManuscriptLocation.Published, "Journal of Examples"), StateOf(gamma));
        Assert.AreEqual(s_published, gamma.StageEnteredDate);
        Assert.IsNull(gamma.TargetJournalId);
        Assert.AreEqual(
            (GammaDoi, "Journal of Examples", "Example Press", s_published, "12", "3", "101-119", "https://doi.org/" + GammaDoi),
            (gamma.Metadata.Doi, gamma.Metadata.PublicationJournal, gamma.Metadata.Publisher, gamma.Metadata.PublishedDate!.Value, gamma.Metadata.Volume,
                gamma.Metadata.Issue, gamma.Metadata.Pages, gamma.Metadata.PublicationUrl));
        HistoryEvent last = gamma.History[^1];
        Assert.AreEqual((PaperStage.Published, s_published, $"Published in Journal of Examples (DOI {GammaDoi}). Marked from a publication check."), (last.Stage, last.EventDate, last.Note));
        Assert.AreEqual(PublicationMatchStatus.Confirmed, gamma.PublicationMatches.Single().Status);

        Assert.AreEqual((PaperStage.Submitted, ManuscriptLocation.Pipeline, "Journal A"), StateOf(flow.Record(Alpha)), "A match that was not accepted changed its manuscript.");
        Assert.AreEqual(PublicationMatchStatus.Pending, flow.Record(Alpha).PublicationMatches.Single().Status);

        var two = new Flow();
        two.RunToReview();
        two.Row(Alpha).IsChecked = true;
        two.Row(Beta).IsChecked = true;
        two.Press(two.Machine.ApplyCommand);
        two.WaitFor(() => two.Closed is not null, "Mark Published did not close the panel.");
        Assert.AreEqual("Marked 2 manuscripts published.", two.Closed!.Notice);
        Assert.AreEqual(2, two.Session.SavesAsked, "Two manuscripts are one save.");
        Assert.AreEqual(BetaDoi, two.Record(Beta).Metadata.Doi);
        Assert.AreEqual(BetaPreprint, two.Record(Beta).Metadata.PreprintDoi, "The preprint's DOI was replaced.");
    }

    // A match the person does not accept changes nothing but its own answer:
    // closing leaves it to be answered, and Ignore marks it ignored, saves at
    // once, and a later check does not show it again.
    [TestMethod]
    public void ARefusedMatchChangesNothingAndIgnoreIsRemembered()
    {
        var flow = new Flow();
        flow.RunToReview();
        Manuscript alpha = flow.Record(Alpha);
        string before = WithoutMatches(alpha);
        UseRow row = flow.Row(Alpha);
        row.IsChecked = true;
        flow.Act(row, "Ignore");

        Assert.AreEqual(PublicationMatchStatus.Ignored, alpha.PublicationMatches.Single().Status);
        Assert.IsNotNull(alpha.PublicationMatches.Single().ReviewedAtUtc);
        Assert.AreEqual(before, WithoutMatches(alpha), "Ignore changed the manuscript.");
        Assert.AreEqual(2, flow.Session.SavesAsked, "Ignore did not save at once.");
        Assert.AreEqual("Ignored. Later checks will not show this match again.", flow.Machine.StatusLine);
        Assert.AreEqual((false, false, "Ignored. Later checks will not show this match again."), (row.CanUse, row.IsChecked, row.Note));
        CollectionAssert.AreEqual(new[] { "Review Match" }, row.Actions.Select(action => action.Label).ToArray());
        Assert.AreSame(row, flow.Machine.ReturnRow, "The keyboard does not go back to the row.");

        flow.Press(flow.Machine.CloseCommand);
        Assert.IsNull(flow.Closed!.Notice);
        Assert.AreEqual(2, flow.Session.SavesAsked, "Closing saved something.");
        Assert.AreEqual((PaperStage.UnderReview, ManuscriptLocation.Pipeline, "Journal B"), StateOf(flow.Record(Beta)));
        Assert.AreEqual(PublicationMatchStatus.Pending, flow.Record(Beta).PublicationMatches.Single().Status, "A match left alone is not waiting on the Deadlines page.");

        var again = new Flow(flow.Session.Library);
        again.RunToReview();
        Assert.AreEqual("Checked 4 manuscripts. No new possible publications.", again.Machine.StatusLine, "A match answered or waiting was found again.");
        Assert.AreEqual(0, again.Session.SavesAsked);
    }

    [TestMethod]
    public void AFailedIgnorePutsTheMatchBack()
    {
        var flow = new Flow();
        flow.RunToReview();
        UseRow row = flow.Row(Alpha);
        string status = row.Note;
        flow.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        flow.Act(row, "Ignore");

        Assert.AreEqual(PublicationMatchStatus.Pending, flow.Record(Alpha).PublicationMatches.Single().Status);
        Assert.IsNull(flow.Record(Alpha).PublicationMatches.Single().ReviewedAtUtc);
        Assert.Contains("The disk is full.", flow.Machine.StatusLine);
        Assert.AreEqual((true, status, 2), (row.CanUse, row.Note, row.Actions.Count), "The row was settled by an Ignore that did not hold.");
    }

    // The library can change while a review waits: each accepted match is
    // looked up again, as its manuscript is then, when Mark Published is
    // pressed. A field filled meanwhile keeps its value; a manuscript
    // published another way, gone, or whose match was answered is left.
    [TestMethod]
    public void AManuscriptChangedMeanwhileIsCheckedAgainWhenMarkPublishedIsPressed()
    {
        var flow = new Flow();
        flow.RunToReview();
        Manuscript alpha = flow.Record(Alpha);
        Manuscript beta = flow.Record(Beta);
        Manuscript gamma = flow.Record(Gamma);
        foreach (UseRow row in flow.Machine.Review!.Rows)
        {
            row.IsChecked = true;
        }

        gamma.Metadata.Volume = "Mine";
        gamma.TargetJournal = "Journal of Examples";
        alpha.CurrentStage = PaperStage.Published;
        alpha.Location = ManuscriptLocation.Published;
        PublicationMatchService.Ignore(beta.PublicationMatches.Single());
        string alphaBefore = JsonSerializer.Serialize(alpha);
        string betaBefore = JsonSerializer.Serialize(beta);

        // The page reads the library again when it changes: the rows say so.
        flow.Ui.Do(flow.Adapter.ReadLibrary);
        Assert.AreEqual(CheckForPublicationsStage.NoLongerWaiting, flow.Row(Alpha).Note);
        Assert.AreEqual(CheckForPublicationsStage.NoLongerWaiting, flow.Row(Beta).Note);
        Assert.DoesNotContain("Change the journal", flow.Row(Gamma).Note, "The row still says what the manuscript was.");
        Assert.DoesNotContain("Volume", flow.Row(Gamma).Note);

        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "Mark Published did not close the panel: " + flow.Machine.StatusLine);
        Assert.AreEqual($"Marked \"{Gamma}\" published. 2 were left as they are, because they changed after the check.", flow.Closed!.Notice);
        Assert.AreEqual((PaperStage.Published, "Mine", "3"), (gamma.CurrentStage, gamma.Metadata.Volume, gamma.Metadata.Issue), "A value typed meanwhile was replaced.");
        Assert.AreEqual(alphaBefore, JsonSerializer.Serialize(alpha), "A manuscript published another way was marked again.");
        Assert.AreEqual(betaBefore, JsonSerializer.Serialize(beta), "A match answered elsewhere was accepted.");

        // With none left to mark, nothing is saved and the review says so.
        var none = new Flow();
        none.RunToReview();
        none.Row(Alpha).IsChecked = true;
        none.Session.Library.Clear();
        none.Press(none.Machine.ApplyCommand);
        none.WaitFor(() => none.Machine.Step == StageStep.Review && !none.Machine.IsInputBlocked, "The review went.");
        Assert.AreEqual(CheckForPublicationsStage.NothingMarked, none.Machine.StatusLine);
        Assert.AreEqual(1, none.Session.SavesAsked);

        var one = new Flow();
        one.RunToReview();
        one.Row(Alpha).IsChecked = true;
        one.Row(Gamma).IsChecked = true;
        one.Session.Library.Remove(one.Record(Alpha));
        one.Press(one.Machine.ApplyCommand);
        one.WaitFor(() => one.Closed is not null, "Mark Published did not close the panel.");
        Assert.AreEqual($"Marked \"{Gamma}\" published. 1 was left as it is, because it changed after the check.", one.Closed!.Notice);
    }

    [TestMethod]
    public void AFailedMarkPublishedSaveTakesEveryRecordBack()
    {
        var flow = new Flow();
        flow.RunToReview();
        flow.Row(Alpha).IsChecked = true;
        flow.Row(Gamma).IsChecked = true;
        string status = flow.Row(Alpha).Note;
        string before = JsonSerializer.Serialize(flow.Session.Library);
        flow.Session.SaveAnswer = SaveOutcome.Failed("The disk is full.");
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The failed save did not come back to the review.");

        Assert.AreEqual(before, JsonSerializer.Serialize(flow.Session.Library), "A record kept what was not saved.");
        Assert.Contains("The disk is full.", flow.Machine.StatusLine);
        Assert.Contains("Nothing was changed.", flow.Machine.StatusLine);
        Assert.IsNull(flow.Closed, "The review closed on a failed save.");
        Assert.HasCount(2, flow.Machine.Review!.CheckedRows.ToList(), "The choices were lost.");
        Assert.AreEqual(status, flow.Row(Alpha).Note, "The row does not say what Mark Published will change any more.");

        flow.Session.SaveAnswer = SaveOutcome.Saved(null);
        flow.Press(flow.Machine.ApplyCommand);
        flow.WaitFor(() => flow.Closed is not null, "The second try did not mark them.");
        Assert.AreEqual("Marked 2 manuscripts published.", flow.Closed!.Notice);
    }

    // Stop keeps what was found before it, as today's Cancel does, and that
    // is recorded like the whole check's.
    [TestMethod]
    public void StopKeepsAndRecordsWhatWasFound()
    {
        var flow = new Flow();
        flow.Source.TitleWaits(Gamma);
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Source.Asked.Contains("title " + Gamma), "The last question was not asked.");
        flow.Press(flow.Machine.StopCommand);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The stopped check did not reach its review.");

        Assert.AreEqual("Stopped early: The check was cancelled. Checked 3 manuscripts. 2 possible publications to review." + Kept, flow.Machine.StatusLine);
        CollectionAssert.AreEqual(new[] { Alpha, Beta }, flow.Machine.Review!.Rows.Select(row => row.Text).ToArray(), "What was found before Stop is not offered.");
        Assert.IsNull(flow.Machine.Review.ExtraPart, "The question that was stopped is listed as a failure.");
        Assert.AreEqual(1, flow.Session.SavesAsked);
        Assert.AreEqual(PublicationMatchStatus.Pending, flow.Record(Alpha).PublicationMatches.Single().Status, "What was found before Stop was dropped.");
        Assert.IsEmpty(flow.Record(Gamma).PublicationMatches ?? []);
        Assert.IsTrue(flow.Machine.CanGoBack, "There is no way to check the rest.");
    }

    [TestMethod]
    public void ARateLimitOrABlockedServiceStopsEarlyWithItsReason()
    {
        Exception[] reasons =
        [
            new CrossrefRateLimitException(),
            new OnlineServiceBlockedException(OnlineServiceCatalog.Find(OnlineServiceCatalog.PublicationCheck), OnlineBlockReason.WorkOffline),
        ];
        foreach (Exception reason in reasons)
        {
            var flow = new Flow();
            flow.Source.TitleFails(Delta, reason);
            flow.RunToReview();
            Assert.DoesNotContain("title " + Gamma, flow.Source.Asked.ToArray(), "The check went on after it was told to stop.");
            Assert.AreEqual("Stopped early: " + reason.Message + " Checked 2 manuscripts. 2 possible publications to review." + Kept, flow.Machine.StatusLine);
            Assert.HasCount(2, flow.Machine.Review!.Rows, "What was found before is not offered.");
            Assert.AreEqual(1, flow.Session.SavesAsked, "What was found before was not recorded.");

            // Told to wait at the first question: nothing was found, and the
            // person can go back and try again.
            var first = new Flow();
            first.Source.Dois[AlphaDoi] = _ => Task.FromException<CrossrefMetadataSuggestion?>(reason);
            first.RunToReview();
            Assert.AreEqual("Stopped early: " + reason.Message + " Checked 0 manuscripts. No new possible publications.", first.Machine.StatusLine);
            Assert.IsFalse(first.Machine.HasRows);
            Assert.IsTrue(first.Machine.CanGoBack, "There is no way to try again.");
            first.Press(first.Machine.BackCommand);
            Assert.IsTrue(first.Machine.RunCommand.CanExecute(null));
            Assert.AreEqual("Close", first.Machine.CloseLabel);
        }
    }

    [TestMethod]
    public void WorkOfflineTurnedOnDuringACheckStopsIt()
    {
        const string why = "Work offline is on, so PaperRoute didn't go online. To use Publication check, turn off Work offline in Settings > Preferences > Online services.";
        var flow = new Flow();
        flow.Source.TitleWaits(Gamma);
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Source.Asked.Contains("title " + Gamma), "The last question was not asked.");
        flow.Ui.Do(() => flow.Services.Change(services => services.Blocked[OnlineServiceCatalog.PublicationCheck] = why));
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "Work offline did not stop the check.");
        Assert.AreEqual("Stopped early: " + why + " Checked 3 manuscripts. 2 possible publications to review." + Kept, flow.Machine.StatusLine);
        Assert.HasCount(2, flow.Machine.Review!.Rows);

        // With a save that fails, or warns, as what was found is recorded, the
        // reason is still Work offline, not that the person stopped the check.
        foreach (SaveOutcome save in new[] { SaveOutcome.Failed("The disk is full."), SaveOutcome.Saved("A file was in use.") })
        {
            var other = new Flow();
            other.Session.SaveAnswer = save;
            other.Source.TitleWaits(Gamma);
            other.Press(other.Machine.RunCommand);
            other.WaitFor(() => other.Source.Asked.Contains("title " + Gamma), "The last question was not asked.");
            other.Ui.Do(() => other.Services.Change(services => services.Blocked[OnlineServiceCatalog.PublicationCheck] = why));
            other.WaitFor(() => other.Machine.Step == StageStep.Review && !other.Machine.IsInputBlocked, "Work offline did not stop the check.");
            Assert.StartsWith("Stopped early: " + why + " Checked 3 manuscripts. 2 possible publications ", other.Machine.StatusLine);
            Assert.EndsWith(save.Message.Length > 0 ? save.Message : save.Warning, other.Machine.StatusLine);
        }
    }

    // No network, a slow answer, an answer that is not Crossref's and a
    // server fault are each listed in the core's words, and the rest go on;
    // an ORCID record that could not be read is listed without a manuscript.
    [TestMethod]
    public void AManuscriptThatCouldNotBeCheckedIsListedUnderNotCheckedAndTheRestGoOn()
    {
        (Exception Error, string Words)[] failures =
        [
            (new HttpRequestException("No such host."), "PaperRoute couldn't reach Crossref. Check your internet connection, then try again."),
            (new TaskCanceledException("Timed out.", new TimeoutException()), "Crossref didn't answer in time. Try again later."),
            (new JsonException("'<' is an invalid start of a value."), "'<' is an invalid start of a value."),
            (new InvalidOperationException("Crossref returned HTTP 503. Please try again later."), "Crossref returned HTTP 503. Please try again later."),
        ];
        foreach ((Exception error, string words) in failures)
        {
            var flow = new Flow();
            flow.Source.TitleFails(Delta, error);
            flow.RunToReview();
            var notes = (StageNotes)flow.Machine.Review!.ExtraPart!;
            Assert.AreEqual("Not checked", notes.Heading);
            CollectionAssert.AreEqual(new[] { Delta + ": " + words }, notes.Lines.ToArray());
            Assert.AreEqual("Checked 3 manuscripts. 3 possible publications to review." + Kept + " 1 was not checked; the list says why.", flow.Machine.StatusLine);
            CollectionAssert.AreEqual(new[] { Alpha, Beta, Gamma }, flow.Machine.Review.Rows.Select(row => row.Text).ToArray(), "The rest did not go on.");
        }

        var orcid = new Flow();
        orcid.Adapter.Input.Orcid = Orcid;
        orcid.Source.Orcid = _ => Task.FromException<List<OrcidWorkSuggestion>>(new HttpRequestException("No such host."));
        orcid.Source.TitleFails(Gamma, new HttpRequestException("No such host."));
        orcid.RunToReview();
        CollectionAssert.AreEqual(
            new[]
            {
                "The ORCID record could not be read: PaperRoute couldn't reach ORCID. Check your internet connection, then try again.",
                Gamma + ": PaperRoute couldn't reach Crossref. Check your internet connection, then try again.",
            },
            ((StageNotes)orcid.Machine.Review!.ExtraPart!).Lines.ToArray());
        Assert.EndsWith(" 2 were not checked; the list says why.", orcid.Machine.StatusLine);
    }

    // Review Match opens the DOI's page in the person's browser; a browser
    // that did not open is said in the panel's line.
    [TestMethod]
    public void ReviewMatchOpensTheWorkFoundAndSaysWhenItCouldNot()
    {
        var flow = new Flow();
        flow.RunToReview();
        string line = flow.Machine.StatusLine;
        UseRow row = flow.Row(Alpha);
        flow.Act(row, "Review Match");
        CollectionAssert.AreEqual(new[] { "https://doi.org/" + AlphaDoi }, flow.Opened.Select(page => page.AbsoluteUri).ToArray());
        Assert.AreEqual(line, flow.Machine.StatusLine);
        Assert.AreEqual(1, flow.Session.SavesAsked, "Review Match saved something.");

        flow.Opens = false;
        flow.Act(row, "Review Match");
        Assert.AreEqual("PaperRoute could not open the web page.", flow.Machine.StatusLine);
        Assert.IsTrue(row.CanUse);
    }

    [TestMethod]
    public void MarkPublishedAndIgnoreAreRefusedForAReadOnlyLibraryAndWhileASaveRuns()
    {
        foreach (bool readOnly in new[] { true, false })
        {
            var flow = new Flow();
            flow.RunToReview();
            flow.Row(Alpha).IsChecked = true;
            string before = JsonSerializer.Serialize(flow.Session.Library);
            flow.Session.IsReadOnly = readOnly;
            flow.Session.IsWorking = !readOnly;
            flow.Press(flow.Machine.ApplyCommand);
            flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The review went.");
            Assert.IsGreaterThan(0, flow.Machine.StatusLine.Length, "The refusal gives no reason.");
            flow.Act(flow.Row(Beta), "Ignore");
            Assert.IsGreaterThan(0, flow.Machine.StatusLine.Length, "The refusal gives no reason.");
            Assert.AreEqual(1, flow.Session.SavesAsked);
            Assert.AreEqual(before, JsonSerializer.Serialize(flow.Session.Library));
        }
    }

    // What was found waits for other library work to end before it is
    // recorded, as today's window waited behind it.
    [TestMethod]
    public void WhatWasFoundIsRecordedOnceOtherLibraryWorkHasEnded()
    {
        var flow = new Flow();
        flow.Press(flow.Machine.RunCommand);
        flow.Session.IsWorking = true;
        flow.WaitFor(() => flow.Machine.Step == StageStep.Applying, "The check did not end.");
        Assert.AreEqual(0, flow.Session.SavesAsked, "It saved while other library work ran.");
        Assert.IsEmpty(flow.Record(Alpha).PublicationMatches ?? [], "A record was changed while other library work ran.");

        flow.Ui.Do(() => flow.Session.SetWorking(false));
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "What was found was not recorded.");
        Assert.AreEqual(1, flow.Session.SavesAsked);
        Assert.HasCount(1, flow.Record(Alpha).PublicationMatches);
    }

    // A manuscript published while the check ran wants no match, and the
    // others are kept.
    [TestMethod]
    public void AManuscriptPublishedDuringTheCheckIsNotGivenAMatch()
    {
        var flow = new Flow();
        var answer = new TaskCompletionSource<List<CrossrefMetadataSuggestion>>(TaskCreationOptions.RunContinuationsAsynchronously);
        flow.Source.Titles[Gamma] = _ => answer.Task;
        flow.Press(flow.Machine.RunCommand);
        flow.WaitFor(() => flow.Source.Asked.Contains("title " + Gamma), "The last question was not asked.");
        Manuscript alpha = flow.Record(Alpha);
        alpha.CurrentStage = PaperStage.Published;
        alpha.Location = ManuscriptLocation.Published;
        answer.SetResult([FakePublications.Article(Gamma, GammaDoi, s_published)]);
        flow.WaitFor(() => flow.Machine.Step == StageStep.Review && !flow.Machine.IsInputBlocked, "The check did not end.");

        Assert.IsEmpty(alpha.PublicationMatches ?? []);
        Assert.AreEqual((false, CheckForPublicationsStage.NotKeptChanged), (flow.Row(Alpha).CanUse, flow.Row(Alpha).Note));
        Assert.IsTrue(flow.Row(Gamma).CanUse);
        Assert.HasCount(1, flow.Record(Gamma).PublicationMatches);
    }

    // The opener's manuscript (the manuscript page's) is listed first and
    // alone checked, whatever its stage.
    [TestMethod]
    public void AManuscriptAskedForIsListedFirstAndAloneChecked()
    {
        var library = Library();
        var flow = new Flow(library, requested: library.Single(record => record.Title == Epsilon).Id);
        Assert.AreEqual(Epsilon + "  ·  Draft", flow.Rows[0].Text);
        CollectionAssert.AreEqual(new[] { true, false, false, false, false, false }, flow.Rows.Select(row => row.IsChecked).ToArray());
        Assert.IsTrue(flow.Rows.All(row => row.Note.Length == 0), "A row explains a choice the person made.");
        Assert.AreEqual("Check 1 Manuscript", flow.Machine.RunLabel);
    }

    // The library read again keeps the person's boxes, and the same rows
    // where nothing changed, so the list does not jump.
    [TestMethod]
    public void TheListFollowsTheLibraryAndKeepsTheChoices()
    {
        var flow = new Flow();
        flow.Rows[0].IsChecked = false;
        IReadOnlyList<UseRow> rows = flow.Rows;
        flow.Ui.Do(flow.Adapter.ReadLibrary);
        Assert.AreSame(rows, flow.Rows);

        flow.Session.Library.Add(Papers.Paper("A new submission about something", PaperStage.Submitted));
        flow.Record(Zeta).CurrentStage = PaperStage.Published;
        flow.Ui.Do(flow.Adapter.ReadLibrary);
        Assert.HasCount(6, flow.Rows);
        Assert.IsFalse(flow.Rows.Single(row => row.Text.StartsWith(Alpha, StringComparison.Ordinal)).IsChecked, "A box went back.");
        Assert.AreEqual("Check 4 Manuscripts", flow.Machine.RunLabel);
        Assert.AreEqual("2 manuscripts are not listed because they are already published.", flow.Adapter.Input.List.Note);

        // Not while library work runs, when no reader touches the records.
        flow.Session.IsWorking = true;
        flow.Session.Library.Clear();
        flow.Ui.Do(flow.Adapter.ReadLibrary);
        Assert.HasCount(6, flow.Rows);
    }

    private static void FieldProblemOf(Flow flow, string field, string message)
    {
        var problem = flow.Machine.InputProblems.Single();
        Assert.AreEqual((field, message), (problem.Field, problem.Message));
    }

    private static (PaperStage Stage, ManuscriptLocation Location, string Journal) StateOf(Manuscript record) =>
        (record.CurrentStage, record.Location, record.TargetJournal);

    // The record without its possible publications, which an answer changes.
    private static string WithoutMatches(Manuscript record)
    {
        Manuscript copy = ManuscriptCloneService.CloneManuscript(record);
        copy.PublicationMatches = [];
        return JsonSerializer.Serialize(copy);
    }

    // Four sent to a journal (a DOI, a preprint's DOI, two with neither), a
    // draft, one in the File Drawer and one published.
    private static List<Manuscript> Library()
    {
        Manuscript alpha = Papers.Paper(Alpha, PaperStage.Submitted, journal: "Journal A");
        alpha.Metadata.Doi = "https://doi.org/" + AlphaDoi;
        Manuscript beta = Papers.Paper(Beta, PaperStage.UnderReview, journal: "Journal B");
        beta.Metadata.PreprintDoi = BetaPreprint;
        return
        [
            Papers.Paper(Zeta, PaperStage.Draft, ManuscriptLocation.FileDrawer, "Journal Z"),
            Papers.Paper(Gamma, PaperStage.Revision, journal: "Journal C"),
            Papers.Paper("Eta paper that is out", PaperStage.Published, ManuscriptLocation.Published),
            beta,
            Papers.Paper(Epsilon, PaperStage.Draft, journal: string.Empty),
            alpha,
            Papers.Paper(Delta, PaperStage.Accepted, journal: "Journal of Examples"),
        ];
    }

    private sealed class Flow
    {
        public Flow(IEnumerable<Manuscript>? library = null, Guid? requested = null, string? orcidOfMe = null)
        {
            AuthorLibraryData? authors = orcidOfMe is null ? null : new AuthorLibraryData
            {
                Authors = [new AuthorRecord { GivenName = "Avery", FamilyName = "Example" }, new AuthorRecord { GivenName = "Sam", FamilyName = "Sample", IsMe = true, Orcid = orcidOfMe }],
            };
            Session = new MemorySession(library ?? Library(), Papers.Today, authorLibrary: authors) { SaveAnswer = SaveOutcome.Saved(null) }.Writable();
            Source
                .Gives(AlphaDoi, FakePublications.Article(Alpha, AlphaDoi, s_published))
                .Gives(BetaPreprint, new CrossrefMetadataSuggestion { Doi = BetaPreprint, Title = Beta, WorkType = "posted-content", PublishedVersionDois = [BetaDoi] })
                .Gives(BetaDoi, FakePublications.Article(Beta + ": the published version", BetaDoi, s_published))
                .Finds(Gamma, FakePublications.Article("Another work about something else entirely", "10.1000/other", s_published), FakePublications.Article(Gamma, GammaDoi, s_published))
                .Lists(new OrcidWorkSuggestion { Title = Delta, JournalTitle = "Journal of Examples", WorkType = "journal-article" });
            Adapter = new CheckForPublicationsStage(
                Session,
                new LibrarySaveDoor(Session, new DialogLog(new ScriptedDialogs())),
                requested is { } id ? [id] : null,
                () => Source,
                TimeSpan.Zero,
                page =>
                {
                    Opened.Add(page);
                    return Task.FromResult(Opens);
                });
            Machine = Ui.Enter(() => new StageViewModel(Adapter, Services, new ManualTicker(), new ManualDebouncer()));
            Machine.Closed += (_, e) => Closed = e;
        }

        public InterfaceThread Ui { get; } = new();

        public MemorySession Session { get; }

        public FakePublications Source { get; } = new();

        public FakeOnlineServices Services { get; } = new();

        public CheckForPublicationsStage Adapter { get; }

        public StageViewModel Machine { get; }

        public StageClosedEventArgs? Closed { get; private set; }

        public List<Uri> Opened { get; } = [];

        public bool Opens { get; set; } = true;

        public IReadOnlyList<UseRow> Rows => Adapter.Input.List.Rows;

        public Manuscript Record(string title) => Session.Library.Single(record => record.Title == title);

        public UseRow Row(string title) => Machine.Review!.Rows.Single(row => row.Text == title);

        public void Press(System.Windows.Input.ICommand command) => Ui.Do(() => command.Execute(null));

        public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

        public void RunToReview()
        {
            Press(Machine.RunCommand);
            WaitFor(() => Machine.Step == StageStep.Review && !Machine.IsInputBlocked, "The check did not reach its review: " + Machine.StatusLine);
        }

        // A row's own button, pressed, and its change waited for.
        public void Act(UseRow row, string label)
        {
            Task pressed = Task.CompletedTask;
            Ui.Do(() => pressed = Machine.PressRowActionAsync(row, row.Actions.Single(action => action.Label == label)));
            WaitFor(() => pressed.IsCompleted, label + " did not end.");
            pressed.GetAwaiter().GetResult();
        }
    }
}
