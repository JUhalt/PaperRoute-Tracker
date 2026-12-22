using System.Globalization;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Shortlist;

// Build 9 (#424, SHORTLIST) with no window: the Overview's Journal shortlist
// card as 1.0.x has it (EditManuscriptForm.vb:1801-2136,
// JournalShortlistList.vb, JournalCandidateForm.vb): the rows in the
// person's order with their status numbers, the candidate editor in place
// for Add Journal... and Edit..., the row menu (Make Target Journal, Move
// Up, Move Down, Remove from Shortlist), the offer of the next journal after
// a rejection or a withdrawal, the history as Insights computes it, and the
// commands off while the library may not be written. Every change waits for
// the page's Save. Nothing touches a disk.
[TestClass]
public sealed class ShortlistModelTests : StorageCheckedTests
{
    private const string Methods = "Journal of Careful Methods";
    private const string Assessment = "Assessment Quarterly";
    private const string Open = "Open Psychology Letters";

    private static DateTime Today => CoreClock.Now.Date;

    // The rows show the shortlist in its order: the place in the whole list
    // and the status, the name, the details (target, submission, the note
    // cut at 90 characters, the checks), and the library's facts.
    [TestMethod]
    public async Task RowsShowTheShortlistInOrder()
    {
        JournalRecord record = new() { Name = Assessment, Publisher = "Careful Press" };
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods, Status = CandidateStatus.Preferred });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment, JournalId = record.Id, Status = CandidateStatus.Considering, Notes = new string('a', 100), Checks = ["trust.known"] });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Open, Status = CandidateStatus.RuledOut });
        paper.Submissions.Add(Submission(Methods, 20));
        ShortlistTestPage page = await ShortlistTestPage.Open(paper, new AuthorLibraryData { Journals = [record] });

        CollectionAssert.AreEqual(new[] { Methods, Assessment, Open }, page.Card.Rows.Select(row => row.JournalName).ToArray());
        CollectionAssert.AreEqual(new[] { "1.  Preferred", "2.  Considering", "3.  Ruled out" }, page.Card.Rows.Select(row => row.StatusText).ToArray());
        Assert.IsTrue(page.Row(Methods).IsPreferred);
        Assert.IsTrue(page.Row(Open).IsRuledOut);
        Assert.IsFalse(page.Row(Assessment).IsRuledOut);

        JournalCandidate methods = page.Working.JournalShortlist[0];
        Assert.AreEqual("Target journal" + "  ·  " + JournalShortlistService.SubmissionText(page.Working, methods, Today), page.Row(Methods).DetailsText);
        JournalCandidate assessment = page.Working.JournalShortlist[1];
        Assert.AreEqual(new string('a', 90) + "\u2026" + "  ·  " + JournalChoiceGuide.Summary(assessment), page.Row(Assessment).DetailsText);
        Assert.AreEqual(JournalFactsService.OneLine(record), page.Row(Assessment).FactsText);
        Assert.IsFalse(page.Row(Open).HasDetails);
        Assert.AreEqual("Edit " + Assessment, page.Row(Assessment).EditName);
        Assert.AreEqual("More actions for " + Assessment, page.Row(Assessment).MoreName);
        Assert.IsFalse(page.Card.IsEmpty);
        Assert.IsFalse(page.Card.HasOffer, "An offer shows with no closed submission.");
        Assert.AreEqual("One line two", ShortlistTexts.ShortNote(" One line\r\ntwo "), "A note written on Windows keeps its line break.");
        Assert.AreEqual("One line two", ShortlistTexts.ShortNote("One line\ntwo"), "A note written on Linux or macOS keeps its line break.");
    }

    // Add Journal... opens the editor in place: Add is off until a journal is
    // named; a library journal's name links it; status, reasons and checks
    // are kept; the shortlist changes in the working copy only, and Save
    // writes it. A repeat name changes the journal already listed.
    [TestMethod]
    public async Task AddJournalAddsOnceAndWaitsForSave()
    {
        JournalRecord record = new() { Name = Assessment };
        ShortlistTestPage page = await ShortlistTestPage.Open(Paper(Methods), new AuthorLibraryData { Journals = [record] });
        Assert.IsTrue(page.Card.IsEmpty);
        Assert.IsTrue(page.Card.AddCommand.CanExecute(null));

        page.Card.AddCommand.Execute(null);
        CandidateEditor editor = page.Editor;
        Assert.IsTrue(editor.IsNew);
        Assert.AreEqual("Add Journal to Shortlist", editor.Heading);
        Assert.AreEqual("Add", editor.OkText);
        Assert.AreEqual(CandidateStatus.Considering, editor.SelectedStatus.Status);
        Assert.AreEqual("Choose or type a journal.", editor.HistoryText);
        Assert.IsFalse(editor.OkCommand.CanExecute(null), "Add is on with no journal named.");
        Assert.IsFalse(page.Card.AddCommand.CanExecute(null), "Add Journal... stayed on with the editor open.");
        Assert.AreEqual(ShortlistFocus.EditorJournal, page.Focus.Last().Part);

        editor.JournalText = "  assessment   QUARTERLY ";
        editor.SelectedStatus = CandidateEditor.Statuses.Single(choice => choice.Status == CandidateStatus.Preferred);
        editor.Notes = "  Reads our field.  ";
        editor.TrustChecks[0].IsChecked = true;
        Assert.IsTrue(editor.OkCommand.CanExecute(null));
        Assert.IsTrue(page.Frame.HasUnsavedWork, "Typed values are not pending.");
        editor.OkCommand.Execute(null);

        Assert.IsNull(page.Card.Editor);
        JournalCandidate added = page.Working.JournalShortlist.Single();
        Assert.AreEqual(Assessment, added.JournalName, "The library's name was not taken.");
        Assert.AreEqual(record.Id, added.JournalId);
        Assert.AreEqual(CandidateStatus.Preferred, added.Status);
        Assert.AreEqual("Reads our field.", added.Notes);
        CollectionAssert.AreEqual(new[] { JournalChoiceGuide.TrustChecks[0].Id }, added.Checks.ToArray());
        Assert.AreEqual("1.  Preferred", page.Row(Assessment).StatusText);
        Assert.AreEqual(new ShortlistFocusRequest(added.Id, ShortlistFocus.Edit), page.Focus.Last());
        Assert.AreEqual(0, page.Store.Writes, "Add wrote before Save.");
        Assert.IsEmpty(page.Saved.JournalShortlist);

        page.Card.AddCommand.Execute(null);
        page.Editor.JournalText = Assessment;
        page.Editor.SelectedStatus = CandidateEditor.Statuses.Single(choice => choice.Status == CandidateStatus.Backup);
        page.Editor.OkCommand.Execute(null);
        Assert.HasCount(1, page.Working.JournalShortlist, "A repeat name was added twice.");
        Assert.AreEqual(CandidateStatus.Backup, page.Working.JournalShortlist.Single().Status);

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(Assessment, page.Saved.JournalShortlist.Single().JournalName);
        Assert.AreEqual(CandidateStatus.Backup, page.Saved.JournalShortlist.Single().Status);
    }

    // Edit... opens the same editor with the journal's values; a renamed
    // journal is linked again by its new name and loses its evidence; Cancel
    // keeps nothing; Discard drops what was kept.
    [TestMethod]
    public async Task EditChangesTheJournalAndRelinksARenamedOne()
    {
        JournalRecord record = new() { Name = Open };
        Manuscript paper = Paper(Methods);
        var candidate = new JournalCandidate
        {
            JournalName = Assessment,
            Status = CandidateStatus.Backup,
            Notes = "Second choice.",
            Checks = [JournalChoiceGuide.FitChecks[0].Id],
            Evidence = new CandidateEvidence { Source = "Example", Keywords = ["grit"] },
        };
        paper.JournalShortlist.Add(candidate);
        ShortlistTestPage page = await ShortlistTestPage.Open(paper, new AuthorLibraryData { Journals = [record] });
        Assert.IsTrue(page.Row(Assessment).HasEvidence);

        page.Row(Assessment).EditCommand.Execute(null);
        CandidateEditor editor = page.Editor;
        Assert.IsFalse(editor.IsNew);
        Assert.AreSame(editor, page.Row(Assessment).Editor, "The editor did not open under its row.");
        Assert.IsNull(page.Card.NewEditor);
        Assert.AreEqual("Shortlisted Journal", editor.Heading);
        Assert.AreEqual("OK", editor.OkText);
        Assert.AreEqual(Assessment, editor.JournalText);
        Assert.AreEqual(CandidateStatus.Backup, editor.SelectedStatus.Status);
        Assert.AreEqual("Second choice.", editor.Notes);
        Assert.IsTrue(editor.FitChecks[0].IsChecked);
        Assert.IsFalse(editor.HasInput, "An editor just opened has input.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);

        editor.Notes = "Changed.";
        editor.CancelCommand.Execute(null);
        Assert.IsNull(page.Card.Editor);
        Assert.AreEqual("Second choice.", page.Working.JournalShortlist.Single().Notes, "Cancel kept the change.");
        Assert.AreEqual(new ShortlistFocusRequest(candidate.Id, ShortlistFocus.Edit), page.Focus.Last());

        page.Row(Assessment).EditCommand.Execute(null);
        page.Editor.JournalText = Open.ToUpperInvariant();
        page.Editor.SelectedStatus = CandidateEditor.Statuses.Single(choice => choice.Status == CandidateStatus.RuledOut);
        page.Editor.OkCommand.Execute(null);
        JournalCandidate edited = page.Working.JournalShortlist.Single();
        Assert.AreEqual(candidate.Id, edited.Id);
        Assert.AreEqual(Open, edited.JournalName);
        Assert.AreEqual(record.Id, edited.JournalId);
        Assert.IsNull(edited.Evidence, "A renamed journal kept another's evidence.");
        Assert.AreEqual(CandidateStatus.RuledOut, edited.Status);
        Assert.IsTrue(page.Row(Open).IsRuledOut);

        page.Frame.Discard();
        Assert.AreEqual(Assessment, page.Working.JournalShortlist.Single().JournalName, "Discard kept the edit.");
        Assert.AreEqual(Assessment, page.Card.Rows.Single().JournalName);
    }

    // Move Up and Move Down change the order and the numbers; the first
    // row's Move Up and the last row's Move Down are off.
    [TestMethod]
    public async Task MovesReorderAndRenumber()
    {
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods, Status = CandidateStatus.Preferred });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment, Status = CandidateStatus.Backup });
        ShortlistTestPage page = await ShortlistTestPage.Open(paper);

        Assert.IsFalse(page.Row(Methods).MoveUpCommand.CanExecute(null));
        Assert.IsTrue(page.Row(Methods).MoveDownCommand.CanExecute(null));
        Assert.IsFalse(page.Row(Assessment).MoveDownCommand.CanExecute(null));

        page.Row(Assessment).MoveUpCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { Assessment, Methods }, page.Working.JournalShortlist.Select(item => item.JournalName).ToArray());
        CollectionAssert.AreEqual(new[] { "1.  Backup", "2.  Preferred" }, page.Card.Rows.Select(row => row.StatusText).ToArray());
        Assert.AreEqual(ShortlistFocus.More, page.Focus.Last().Part);
        Assert.IsFalse(page.Row(Assessment).MoveUpCommand.CanExecute(null));

        page.Row(Assessment).MoveDownCommand.Execute(null);
        CollectionAssert.AreEqual(new[] { Methods, Assessment }, page.Card.Rows.Select(row => row.JournalName).ToArray());
        Assert.AreEqual(0, page.Store.Writes);
    }

    // Remove from Shortlist asks first, No the default: No keeps the
    // journal; Yes removes it and the keyboard goes to the next row, or to
    // Add Journal... when none is left.
    [TestMethod]
    public async Task RemoveAsksAndNoKeepsTheJournal()
    {
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment });
        ShortlistTestPage page = await ShortlistTestPage.Open(paper);

        await page.Row(Methods).RemoveCommand.ExecuteAsync(null);
        Assert.AreEqual("Remove " + Methods + " from the shortlist?", page.Questions.RemoveQuestions.Single());
        Assert.HasCount(2, page.Working.JournalShortlist, "No removed the journal.");

        page.Questions.RemoveAnswers.Enqueue(true);
        await page.Row(Methods).RemoveCommand.ExecuteAsync(null);
        Assert.AreEqual(Assessment, page.Working.JournalShortlist.Single().JournalName);
        Assert.AreEqual(new ShortlistFocusRequest(page.Row(Assessment).Id, ShortlistFocus.Edit), page.Focus.Last());

        page.Questions.RemoveAnswers.Enqueue(true);
        await page.Row(Assessment).RemoveCommand.ExecuteAsync(null);
        Assert.IsTrue(page.Card.IsEmpty);
        Assert.AreEqual(new ShortlistFocusRequest(null, ShortlistFocus.Add), page.Focus.Last());
        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.IsEmpty(page.Saved.JournalShortlist);
    }

    // Make Target Journal changes only the target journal (its name and its
    // library link), and is off for the target itself.
    [TestMethod]
    public async Task MakeTargetChangesOnlyTheTargetJournal()
    {
        JournalRecord record = new() { Name = Assessment };
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods, Status = CandidateStatus.Preferred });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment, JournalId = record.Id });
        ShortlistTestPage page = await ShortlistTestPage.Open(paper, new AuthorLibraryData { Journals = [record] });
        Assert.IsFalse(page.Row(Methods).MakeTargetCommand.CanExecute(null), "Make Target Journal is on for the target.");
        Assert.IsTrue(page.Row(Assessment).MakeTargetCommand.CanExecute(null));
        PaperStage stage = page.Working.CurrentStage;

        page.Row(Assessment).MakeTargetCommand.Execute(null);

        Assert.AreEqual(Assessment, page.Working.TargetJournal);
        Assert.AreEqual(record.Id, page.Working.TargetJournalId);
        Assert.AreEqual(stage, page.Working.CurrentStage);
        CollectionAssert.AreEqual(new[] { Methods, Assessment }, page.Working.JournalShortlist.Select(item => item.JournalName).ToArray());
        Assert.IsFalse(page.Row(Assessment).MakeTargetCommand.CanExecute(null));
        Assert.IsTrue(page.Row(Assessment).DetailsText.StartsWith("Target journal", StringComparison.Ordinal));
        Assert.AreEqual(0, page.Store.Writes);

        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(Assessment, page.Saved.TargetJournal);
        Assert.AreEqual(record.Id, page.Saved.TargetJournalId);
    }

    // After a rejection, while the manuscript is in the Pipeline, the card
    // offers the next journal (JournalShortlistService.NextCandidate); Make
    // It the Target Journal changes only the target, and the offer goes.
    [TestMethod]
    [DataRow(EditorialDecision.RejectedAfterReview, "Rejected by ")]
    [DataRow(EditorialDecision.DeskRejected, "Desk rejected by ")]
    [DataRow(EditorialDecision.Withdrawn, "Withdrawn from ")]
    public async Task AClosedSubmissionOffersTheNextJournal(EditorialDecision decision, string opening)
    {
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods, Status = CandidateStatus.Preferred });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Open, Status = CandidateStatus.Backup });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment, Status = CandidateStatus.Considering });
        paper.Submissions.Add(Submission(Methods, 40, (decision, 6)));
        ShortlistTestPage page = await ShortlistTestPage.Open(paper);

        Assert.IsTrue(page.Card.HasOffer, "No offer after the submission closed.");
        Assert.AreEqual(
            opening + Methods + " on " + Today.AddDays(-6).ToString("MMM d, yyyy", CultureInfo.CurrentCulture) + ". Next on your shortlist: " + Assessment + " (Considering).",
            page.Card.OfferText);
        Assert.AreEqual(Assessment, JournalShortlistService.NextCandidate(page.Working).JournalName);
        Assert.IsTrue(page.Card.TakeOfferCommand.CanExecute(null));
        int shortlist = page.Working.JournalShortlist.Count;

        page.Card.TakeOfferCommand.Execute(null);

        Assert.AreEqual(Assessment, page.Working.TargetJournal);
        Assert.AreEqual(shortlist, page.Working.JournalShortlist.Count);
        Assert.AreEqual(1, page.Working.Submissions.Count);
        Assert.IsFalse(page.Card.HasOffer, "The offer stayed once its journal became the target.");
        Assert.IsFalse(page.Card.TakeOfferCommand.CanExecute(null));
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(Assessment, page.Saved.TargetJournal);
    }

    // Nothing is offered when every journal was tried or ruled out, while
    // the submission is open or accepted, or off the Pipeline.
    [TestMethod]
    [DataRow("every journal tried")]
    [DataRow("open")]
    [DataRow("accepted")]
    [DataRow("file drawer")]
    public async Task NothingIsOfferedWhenThereIsNoNextJournal(string state)
    {
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods, Status = CandidateStatus.Preferred });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Open, Status = CandidateStatus.RuledOut });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment });
        paper.Submissions.Add(Submission(Assessment, 90, (EditorialDecision.DeskRejected, 80)));
        switch (state)
        {
            case "every journal tried":
                paper.Submissions.Add(Submission(Methods, 40, (EditorialDecision.Rejected, 6)));
                break;
            case "open":
                paper.Submissions.Add(Submission(Open, 40));
                break;
            case "accepted":
                paper.Submissions.Add(Submission(Open, 40, (EditorialDecision.Accepted, 6)));
                break;
            default:
                paper.Submissions.Add(Submission(Open, 40, (EditorialDecision.Rejected, 6)));
                paper.Location = ManuscriptLocation.FileDrawer;
                break;
        }

        ShortlistTestPage page = await ShortlistTestPage.Open(paper);

        Assert.IsFalse(page.Card.HasOffer, $"An offer shows ({state}).");
        Assert.IsFalse(page.Card.TakeOfferCommand.CanExecute(null));
    }

    // The editor's history line is RouteAnalyticsService's, over every
    // manuscript of the library, as Insights computes it; the names offered
    // are the library's, every target and every journal submitted to.
    [TestMethod]
    public async Task TheHistoryIsInsightsOwnAndTheNamesAreTheLibrarys()
    {
        JournalRecord record = new() { Name = Methods };
        Manuscript paper = Paper(Assessment);
        paper.Submissions.Add(Submission(Methods, 300, (EditorialDecision.DeskRejected, 290)));
        Manuscript other = Papers.Paper("Another study", PaperStage.Submitted, journal: "Zeta Letters");
        other.Submissions.Add(Submission(Methods, 120, (EditorialDecision.MajorRevision, 60), (EditorialDecision.Accepted, 10)));
        other.Submissions.Add(Submission("beta reports", 400, (EditorialDecision.Rejected, 380)));
        ShortlistTestPage page = await ShortlistTestPage.Open(paper, new AuthorLibraryData { Journals = [record] }, [other]);

        page.Card.AddCommand.Execute(null);
        CandidateEditor editor = page.Editor;
        CollectionAssert.AreEqual(new[] { Assessment, "beta reports", Methods, "Zeta Letters" }, editor.JournalNames.ToArray());

        editor.JournalText = Methods;
        LibraryStatistics statistics = RouteAnalyticsService.ForLibrary(page.Store.Manuscripts, Today, [record]);
        string expected = RouteAnalyticsService.DescribeHistory(RouteAnalyticsService.FindHistory(statistics, Methods, record.Id));
        Assert.AreEqual("Your history with this journal: " + expected, editor.HistoryText);

        editor.JournalText = string.Empty;
        Assert.AreEqual("Choose or type a journal.", editor.HistoryText);
    }

    // The questions show what the Journals page knows beside them, and the
    // links open in the system's browser; a link that would not open says so.
    [TestMethod]
    public async Task HintsAndLinksOpenThroughThePage()
    {
        JournalRecord record = new() { Name = Methods, HomepageUrl = "https://methods.example.org/" };
        ShortlistTestPage page = await ShortlistTestPage.Open(Paper(Methods), new AuthorLibraryData { Journals = [record] });
        page.Card.AddCommand.Execute(null);
        CandidateEditor editor = page.Editor;
        editor.JournalText = Methods;

        foreach (CheckChoice check in editor.TrustChecks.Concat(editor.FitChecks))
        {
            CollectionAssert.AreEqual(
                JournalFactsService.HintFor(check.Id, record, null).Select(part => part.Text).ToArray(),
                check.Hints.Select(hint => hint.Text).ToArray(),
                $"The hints of {check.Id} differ.");
        }

        await editor.OpenSourceCommand.ExecuteAsync(null);
        Assert.AreEqual(new Uri(JournalChoiceGuide.SourceUrl), page.Questions.Opened.Last());
        Assert.IsFalse(editor.HasLinkMessage);

        page.Questions.OpenAnswer = false;
        await editor.OpenLicenseCommand.ExecuteAsync(null);
        Assert.AreEqual(new Uri(JournalChoiceGuide.LicenseUrl), page.Questions.Opened.Last());
        Assert.AreEqual("PaperRoute could not open the link.", editor.LinkMessage);
    }

    // A Save with typed values in the editor stops and says so under its
    // Add; an editor with nothing typed closes on Save.
    [TestMethod]
    public async Task SaveStopsOnTypedValuesAndClosesAnUntouchedEditor()
    {
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Open });
        ShortlistTestPage page = await ShortlistTestPage.Open(paper);
        page.Card.AddCommand.Execute(null);
        page.Editor.JournalText = Assessment;

        Assert.IsFalse(await page.Frame.SaveAsync());
        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(JournalShortlist.EditorField, page.Frame.Problems.Single().Field);
        Assert.AreEqual("Choose Add to keep this journal, or Cancel.", page.Editor.UnfinishedProblem);

        page.Editor.CancelCommand.Execute(null);
        page.Row(Open).MoveUpCommand.Execute(null);
        page.Row(Methods).EditCommand.Execute(null);
        Assert.IsNotNull(page.Card.Editor);
        Assert.IsTrue(await page.Frame.SaveAsync());
        Assert.AreEqual(Open, page.Saved.JournalShortlist[0].JournalName);
        Assert.IsNull(page.Card.Editor, "An untouched editor stayed open after Save.");
    }

    // The card's commands are off while the library may not be written, and
    // the line under them says why.
    [TestMethod]
    [DataRow("read-only")]
    [DataRow("busy")]
    public async Task EveryCommandIsOffWhileTheLibraryMayNotBeWritten(string state)
    {
        Manuscript paper = Paper(Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment });
        paper.Submissions.Add(Submission(Methods, 40, (EditorialDecision.Rejected, 6)));
        ShortlistTestPage page = await ShortlistTestPage.Open(paper);
        Assert.IsTrue(page.Card.AddCommand.CanExecute(null));
        Assert.IsFalse(page.Card.HasWhyOff);
        int told = 0;
        page.Card.AddCommand.CanExecuteChanged += (_, _) => told++;

        if (state == "read-only")
        {
            page.Store.CanSave = false;
        }
        else
        {
            // Library work runs (a backup, another page's save).
            page.Session.SetWorking(true);
        }

        string expected = state == "read-only" ? page.Frame.WhyReadOnly : LibrarySaveReport.SavingText;
        Assert.IsFalse(string.IsNullOrEmpty(expected), "No line says why.");
        Assert.AreEqual(expected, page.Card.WhyOff);
        Assert.IsGreaterThan(0, told, $"Add Journal... was not told ({state}).");
        Assert.IsFalse(page.Card.AddCommand.CanExecute(null), $"Add Journal... is on ({state}).");
        Assert.IsFalse(page.Card.TakeOfferCommand.CanExecute(null), $"The offer is on ({state}).");
        ShortlistRow row = page.Row(Assessment);
        Assert.IsFalse(row.CanAct);
        Assert.IsFalse(row.EditCommand.CanExecute(null));
        Assert.IsFalse(row.MakeTargetCommand.CanExecute(null));
        Assert.IsFalse(row.MoveUpCommand.CanExecute(null));
        Assert.IsFalse(row.RemoveCommand.CanExecute(null));
        page.Card.AddCommand.Execute(null);
        row.EditCommand.Execute(null);
        row.MoveUpCommand.Execute(null);
        Assert.IsNull(page.Card.Editor);
        Assert.AreEqual(Methods, page.Working.JournalShortlist[0].JournalName);

        if (state == "busy")
        {
            page.Session.SetWorking(false);
            Assert.IsFalse(page.Card.HasWhyOff, "The line stayed after the work ended.");
            Assert.IsTrue(page.Card.AddCommand.CanExecute(null), "Add Journal... stayed off after the work ended.");
            Assert.IsTrue(row.EditCommand.CanExecute(null));
        }
    }

    // Library work that starts while the editor holds typed values (a
    // backup, another page's save) turns its Add off and keeps what was
    // typed; once the work ends, Add keeps it.
    [TestMethod]
    public async Task LibraryWorkTurnsTheOpenEditorsAddOffAndKeepsItsValues()
    {
        ShortlistTestPage page = await ShortlistTestPage.Open(Paper(Methods));
        page.Card.AddCommand.Execute(null);
        CandidateEditor editor = page.Editor;
        editor.JournalText = Assessment;
        editor.Notes = "Typed before the backup.";
        Assert.IsTrue(editor.OkCommand.CanExecute(null));
        int told = 0;
        editor.OkCommand.CanExecuteChanged += (_, _) => told++;

        page.Session.SetWorking(true);

        Assert.IsGreaterThan(0, told, "Add was not told that library work began.");
        Assert.IsFalse(editor.OkCommand.CanExecute(null), "Add stayed on while library work runs.");
        Assert.AreEqual(LibrarySaveReport.SavingText, page.Card.WhyOff);
        editor.OkCommand.Execute(null);
        Assert.IsEmpty(page.Working.JournalShortlist, "Add kept the journal while library work ran.");
        Assert.AreSame(editor, page.Card.Editor, "The editor closed with what was typed in it.");
        Assert.IsTrue(page.Frame.HasUnsavedWork, "What was typed is no longer pending.");

        page.Session.SetWorking(false);

        Assert.IsTrue(editor.OkCommand.CanExecute(null), "Add stayed off after the work ended.");
        Assert.AreEqual(Assessment, editor.JournalText);
        Assert.AreEqual("Typed before the backup.", editor.Notes);
        editor.OkCommand.Execute(null);
        JournalCandidate added = page.Working.JournalShortlist.Single();
        Assert.AreEqual(Assessment, added.JournalName);
        Assert.AreEqual("Typed before the backup.", added.Notes);
        Assert.AreEqual(0, page.Store.Writes);
    }

    // One editor at a time on the page: while the shortlist's editor is
    // open the card's other commands are off; while the Overview's revision
    // deadline editor is open, the card's are.
    [TestMethod]
    public async Task TheEditorsLockEachOther()
    {
        Manuscript paper = Papers.Paper("A Study of Shortlists", PaperStage.Revision, journal: Methods);
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Methods });
        paper.JournalShortlist.Add(new JournalCandidate { JournalName = Assessment });
        paper.Submissions.Add(Submission(Methods, 40, (EditorialDecision.MajorRevision, 6)));
        ShortlistTestPage page = await ShortlistTestPage.Open(paper);

        page.Row(Methods).EditCommand.Execute(null);
        Assert.IsFalse(page.Row(Assessment).EditCommand.CanExecute(null), "A second editor could open.");
        Assert.IsFalse(page.Row(Assessment).RemoveCommand.CanExecute(null));
        Assert.IsFalse(page.Card.AddCommand.CanExecute(null));
        page.Editor.CancelCommand.Execute(null);
        Assert.IsTrue(page.Row(Assessment).EditCommand.CanExecute(null));

        RevisionDeadlineEditing deadline = page.Overview.RevisionDeadline;
        int told = 0;
        page.Card.AddCommand.CanExecuteChanged += (_, _) => told++;
        deadline.OpenCommand.Execute(null);
        Assert.IsNotNull(deadline.Editor, "The revision deadline editor did not open.");
        Assert.IsGreaterThan(0, told, "The card did not hear the deadline editor open.");
        Assert.IsFalse(page.Card.AddCommand.CanExecute(null), "Add Journal... stayed on.");
        Assert.IsFalse(page.Row(Assessment).EditCommand.CanExecute(null), "Edit... stayed on.");
        deadline.Editor!.CancelCommand.Execute(null);
        Assert.IsTrue(page.Card.AddCommand.CanExecute(null));
    }

    private static Manuscript Paper(string target) => Papers.Paper("A Study of Shortlists", PaperStage.Draft, journal: target);

    private static JournalSubmission Submission(string journal, int daysAgo, params (EditorialDecision Decision, int DaysAgo)[] decisions)
    {
        var submission = new JournalSubmission { JournalName = journal, SubmittedDate = Today.AddDays(-daysAgo) };
        foreach ((EditorialDecision decision, int decidedDaysAgo) in decisions)
        {
            submission.Decisions.Add(new EditorialDecisionEvent { Decision = decision, DecisionDate = Today.AddDays(-decidedDaysAgo) });
        }

        return submission;
    }
}
