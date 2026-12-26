using System.Text.Json;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Errors;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Recovery.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shared;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Recovery;

// The manuscript page's recovery drafts and their notices (#424, build 9,
// DRAFTS): the frame design's R1 and X1 (tests L-3 to L-10, R-1 to R-10,
// X-1 to X-4) and the start-up design's D2 (5.3). The page is the shell's own
// (the catalog's row) over a library in memory whose page store is the fake
// store (NewPageSession), with the app's one RecoveryDrafts over a folder of
// the test's own; the window's tests show the example library on disk.
// "An earlier session kept" a draft: it was written through the core's store
// and no RecoveryDrafts of this test owns it.
[TestClass]
public sealed class DraftNoticeTests : StorageCheckedTests
{
    private static readonly DateTime s_older = new(2026, 11, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime s_newer = new(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);
    private static readonly Guid s_journal = new("5b0c6d3e-1111-4c2d-8e9f-0a1b2c3d4e01");

    private string _root = string.Empty;
    private string _data = string.Empty;

    private string MainFile => Path.Combine(_data, "recovery", RecoveryDraftStore.FileName);

    [TestInitialize]
    public void MakeTheFolder()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-DraftNotices-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "data");
        Directory.CreateDirectory(_data);
    }

    [TestCleanup]
    public void RemoveTheFolder()
    {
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

    // L-3: with nothing added to the author library, a draft holds no library
    // part, so it keeps 1.0.0's four keys.
    [TestMethod]
    public void AnEmptyDeltaWritesNoLibraryToADraft()
    {
        WorkingCopy copy = Loaded(Papers.Paper("A Study of Tests"));
        Assert.IsTrue(copy.Edit(working => working.Title = "A Better Study"));

        RecoveryDraft draft = copy.ToRecoveryDraft(copy.Original!.Id, RecoveryReasons.Error, s_newer);

        Assert.IsNull(draft.UnsavedLibrary);
        Assert.IsNull(copy.ToRecoveryLibrary(new LibraryChanges()), "Nothing typed adds nothing either.");
    }

    // L-4: today's RecoveryCopy: the typed title, trimmed; the saved one when
    // the typed one is blank.
    [TestMethod]
    public void ADraftHoldsTheTypedTitleOrTheSavedOneWhenBlank()
    {
        WorkingCopy copy = Loaded(Papers.Paper("A Study of Tests"));
        Assert.IsTrue(copy.Edit(working => working.Title = "  A Better Study  "));
        Assert.AreEqual("A Better Study", copy.ToRecoveryDraft(copy.Original!.Id, RecoveryReasons.Error, s_newer).Manuscript.Title);

        Assert.IsTrue(copy.Edit(working => working.Title = "   "));
        Assert.AreEqual("A Study of Tests", copy.ToRecoveryDraft(copy.Original!.Id, RecoveryReasons.Error, s_newer).Manuscript.Title);
        Assert.AreEqual("   ", copy.Working.Title, "The page's own copy was changed.");
    }

    // L-5: the target journal's link stays while the text is the one it was
    // made under, or the linked journal's name; other text drops it. The text
    // is trimmed.
    [TestMethod]
    public void ADraftKeepsTheJournalLinkByTheRule()
    {
        Manuscript paper = Papers.Paper("A Study of Tests", journal: "J. Tests");
        paper.TargetJournalId = s_journal;
        WorkingCopy copy = Loaded(paper);

        Assert.AreEqual(s_journal, Draft(copy).Manuscript.TargetJournalId, "Unchanged text keeps the link.");
        Assert.IsTrue(copy.Edit(working => working.TargetJournal = " journal of tests "));
        RecoveryDraft named = Draft(copy);
        Assert.AreEqual(s_journal, named.Manuscript.TargetJournalId, "The linked journal's name keeps the link.");
        Assert.AreEqual("journal of tests", named.Manuscript.TargetJournal);
        Assert.IsTrue(copy.Edit(working => working.TargetJournal = "Another Journal"));
        Assert.IsNull(Draft(copy).Manuscript.TargetJournalId, "Other text dropped no link.");
    }

    // L-6: the File Drawer reason is trimmed only while the record is in the
    // File Drawer; elsewhere it goes as it is.
    [TestMethod]
    public void ADraftHoldsTheReasonOnlyWhenFiled()
    {
        Manuscript filed = Papers.Paper("Filed", location: ManuscriptLocation.FileDrawer);
        WorkingCopy drawer = Loaded(filed);
        Assert.IsTrue(drawer.Edit(working => working.FileDrawerReason = "  No time  "));
        Assert.AreEqual("No time", Draft(drawer).Manuscript.FileDrawerReason);

        WorkingCopy pipeline = Loaded(Papers.Paper("In the Pipeline"));
        Assert.IsTrue(pipeline.Edit(working => working.FileDrawerReason = "  left over  "));
        Assert.AreEqual("  left over  ", Draft(pipeline).Manuscript.FileDrawerReason);
    }

    // L-7: a stage held for its step is not in the draft: the draft holds the
    // working copy's stage.
    [TestMethod]
    public void ADraftLeavesTheHeldStageOut()
    {
        WorkingCopy copy = Loaded(Papers.Paper("A Study of Tests"));
        Assert.IsTrue(copy.HoldStage(PaperStage.UnderReview));
        Assert.AreEqual(PaperStage.UnderReview, copy.HeldStage);

        Assert.AreEqual(PaperStage.Draft, Draft(copy).Manuscript.CurrentStage);
    }

    // L-8: a draft the page writes goes through the core's store and back
    // whole: 1.0.0's keys, its manuscript under the record's id, its reason;
    // loaded again it shows the same edits as unsaved changes.
    [TestMethod]
    public async Task ADraftRoundTripsThroughTheStoresJsonShape()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Kept through the store";

        Assert.IsTrue(rig.Drafts.WriteFrom(page, RecoveryReasons.Error));

        using (JsonDocument json = JsonDocument.Parse(File.ReadAllText(MainFile)))
        {
            CollectionAssert.AreEqual(new[] { "ManuscriptId", "WrittenAtUtc", "Reason", "Manuscript" }, json.RootElement.EnumerateObject().Select(item => item.Name).ToArray());
        }

        RecoveryDraft read = new RecoveryDraftStore(_data).Read() ?? throw new AssertFailedException("The core's store did not read the draft.");
        Assert.AreEqual((paper.Id, paper.Id, RecoveryReasons.Error), (read.ManuscriptId, read.Manuscript.Id, read.Reason));
        var copy = new WorkingCopy();
        copy.Load(paper, new AuthorLibraryData(), read);
        Assert.AreEqual("Kept through the store", copy.Working.Title);
        Assert.IsTrue(copy.HasUnsavedChanges(), "The draft did not load as unsaved changes.");
    }

    // L-10: a journal added on the page cannot go into a draft (the core's
    // draft holds no journals), so its link falls back to the text.
    [TestMethod]
    public void JournalsAddedOnThePageAreNotInADraftAndTheLinkFallsBackToText()
    {
        WorkingCopy copy = Loaded(Papers.Paper("A Study of Tests"));
        var added = new JournalRecord { Id = Guid.NewGuid(), Name = "Journal Added Here" };
        Assert.IsTrue(copy.EditLibrary(delta => delta.Journals.Add(added)));
        Assert.IsTrue(copy.ChooseTargetJournal(added));

        RecoveryDraft draft = Draft(copy);

        Assert.IsNull(draft.Manuscript.TargetJournalId);
        Assert.AreEqual("Journal Added Here", draft.Manuscript.TargetJournal);
        Assert.IsNull(draft.UnsavedLibrary, "A journal alone made a library part.");
    }

    // R-1: the page gives a draft only with unsaved work.
    [TestMethod]
    public async Task ADraftIsWrittenOnlyWithUnsavedWork()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);

        Assert.IsNull(page.DraftForRecovery(RecoveryReasons.Error));
        Assert.IsFalse(rig.Drafts.WriteFrom(page, RecoveryReasons.Error));
        Assert.IsFalse(File.Exists(MainFile));

        rig.Overview.TitleText.Text = "Typed";
        Assert.IsTrue(rig.Drafts.WriteFrom(page, RecoveryReasons.Error));
        Assert.AreEqual("Typed", ReadMain()?.Manuscript.Title);
    }

    // R-2: a save that failed leaves the edits unsaved, and a draft keeps them.
    [TestMethod]
    public async Task ADraftIsWrittenAfterAFailedSave()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Not saved";
        rig.Session.Store.Results.Enqueue(ManuscriptSaveResult.Failed("The disk is full.", authorLibraryWritten: false));

        Assert.IsFalse(await page.SaveAsync());

        Assert.IsTrue(page.HasUnsavedWork);
        Assert.IsTrue(rig.Drafts.WriteFrom(page, RecoveryReasons.Error));
        Assert.AreEqual("Not saved", ReadMain()?.Manuscript.Title);
    }

    // R-3 with the error path: a draft written after an error, through the
    // shell's one RecoveryDrafts, goes when the person saves.
    [TestMethod]
    public async Task SavingDeletesThisSessionsDraft()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Saved after the error";

        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error), "The error path wrote no draft.");
        Assert.IsTrue(File.Exists(MainFile));
        Assert.IsTrue(await page.SaveAsync());

        Assert.IsFalse(File.Exists(MainFile), "The save left the error's draft.");
    }

    // R-4: Discard deletes it, and so does No to the question on leaving.
    [TestMethod]
    public async Task DiscardDeletesThisSessionsDraft()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Discarded";
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error));

        page.Discard();
        Assert.IsFalse(File.Exists(MainFile), "Discard left the draft.");

        rig.Overview.TitleText.Text = "Left with No";
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error));
        var questions = new ScriptedInteractions();
        questions.Answers.Enqueue(SaveChoice.No);
        page.PageInteractions = questions;
        Assert.IsTrue(await rig.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.HasCount(1, questions.Questions);
        Assert.IsFalse(File.Exists(MainFile), "No on leaving left the draft.");
    }

    // R-5: a draft an earlier session kept and nobody answered is not this
    // session's to delete: a save of another manuscript, a normal close and
    // a shutdown leave it.
    [TestMethod]
    public async Task ADraftNobodyAnsweredOutlivesThisSessionsSavesAndClose()
    {
        Manuscript kept = Papers.Paper("Kept Elsewhere");
        Manuscript other = Papers.Paper("Edited Here");
        Keep(_data, kept.Id, "Kept Elsewhere, changed", s_older);
        byte[] before = File.ReadAllBytes(MainFile);
        var rig = await Rig.Start(_data, kept, other);
        rig.Shell.OfferRecoveryDrafts();
        ManuscriptEditorViewModel page = await rig.Open(other.Id);
        rig.Overview.TitleText.Text = "Edited Here, saved";
        Assert.IsTrue(await page.SaveAsync());

        rig.Shell.DraftsAtWindowClosed();

        CollectionAssert.AreEqual(before, File.ReadAllBytes(MainFile), "The unanswered draft was changed or deleted.");
    }

    // R-6 and R-10: opening a manuscript with a waiting draft shows the
    // draft's changes as unsaved, its notice goes, and its file stays until
    // the page saves or discards; a save of another manuscript keeps a
    // pending draft waiting.
    [TestMethod]
    public async Task OpeningWithADraftShowsItsChangesAsUnsaved()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        Manuscript other = Papers.Paper("Another Study");
        Keep(_data, paper.Id, "Kept title", s_older);
        var rig = await Rig.Start(_data, paper, other);
        rig.Shell.OfferRecoveryDrafts();

        ManuscriptEditorViewModel page = await rig.Open(other.Id);
        rig.Overview.TitleText.Text = "Another Study, saved";
        Assert.IsTrue(await page.SaveAsync());
        Assert.AreEqual("Kept title", rig.Drafts.PendingDraftFor(paper.Id)?.Manuscript.Title, "Saving another manuscript took the pending draft.");

        await rig.Open(paper.Id);

        Assert.AreEqual(("Kept title", true, true), (page.Copy.Working.Title, page.Copy.IsRecovered, page.HasUnsavedWork));
        Assert.AreEqual("A Study of Tests", page.Copy.Original?.Title, "The saved record is not the one compared with.");
        Assert.IsEmpty(rig.Drafts.Offers);
        Assert.IsEmpty(rig.Shell.NoticeStrip.StandingNotices);
        Assert.IsTrue(File.Exists(MainFile), "The adopted draft was deleted before a save or a discard.");
        Assert.IsTrue(await page.SaveAsync());
        Assert.IsFalse(File.Exists(MainFile));
        Assert.AreEqual("Kept title", rig.Session.Store.Find(paper.Id)?.Title);
    }

    // R-7 and D2 5.3: the operating system's shutdown writes the page's
    // draft, with today's reason, and asks nothing; the window's close that
    // follows keeps it for the next start.
    [TestMethod]
    public async Task AShutdownWritesTheDraftAndAsksNothing()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        var questions = new ScriptedInteractions();
        page.PageInteractions = questions;
        rig.Overview.TitleText.Text = "Typed before the shutdown";

        Assert.IsTrue(rig.Shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully);
        rig.Shell.DraftsAtWindowClosed();

        Assert.IsEmpty(questions.Questions, "The shutdown asked a question.");
        RecoveryDraft? draft = ReadMain();
        Assert.AreEqual(("Typed before the shutdown", RecoveryReasons.Shutdown), (draft?.Manuscript.Title, draft?.Reason));
        Assert.AreEqual(OperatingSystem.IsWindows() ? "Windows was shutting down" : "the computer was shutting down", RecoveryReasons.Shutdown,
            "Today's reason (Form1.ManuscriptPage.vb:1431).");
    }

    // R-8: pending input goes in as typed and the page keeps it: the Authors
    // section's open New person form (a person once a name is typed, an ORCID
    // iD only when valid) and New affiliation form (once an institution is
    // typed), as records of the draft's library.
    [TestMethod]
    public async Task ADraftHoldsTheOpenNewPersonAndAffiliationFormsAsTyped()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        AuthorsSection authors = page.Sections.OfType<AuthorsSection>().Single();
        authors.AddAuthorCommand.Execute(null);
        AuthorEditor editor = authors.Editor ?? throw new AssertFailedException("Add Author opened no editor.");
        editor.StartNewPersonCommand.Execute(null);
        NewPersonForm person = editor.NewPerson ?? throw new AssertFailedException("New person did not open.");
        person.Orcid = "1234";
        Assert.IsTrue(page.HasUnsavedWork);
        Assert.IsNull(page.DraftForRecovery(RecoveryReasons.Error)?.UnsavedLibrary, "A form with no name made a person.");

        person.GivenName = " Ada ";
        person.FamilyName = "Lovelace";
        RecoveryDraftLibrary withPerson = page.DraftForRecovery(RecoveryReasons.Error)?.UnsavedLibrary ?? throw new AssertFailedException("The typed person is not in the draft.");
        AuthorRecord typed = withPerson.Authors.Single();
        Assert.AreEqual(("Ada", "Lovelace", string.Empty), (typed.GivenName, typed.FamilyName, typed.Orcid));
        Assert.AreEqual((" Ada ", true), (person.GivenName, ReferenceEquals(person, editor.NewPerson)), "The page's form changed.");

        // The affiliation's form waits for the person typed, whom opening it would drop.
        editor.StartNewAffiliationCommand.Execute(null);
        Assert.AreEqual((NewPersonForm.Unfinished, true, true), (editor.NewAffiliationHint, editor.NewAffiliation is null, ReferenceEquals(person, editor.NewPerson)), "New affiliation opened over a typed person.");
        person.CancelCommand.Execute(null);
        editor.StartNewAffiliationCommand.Execute(null);
        NewAffiliationForm affiliation = editor.NewAffiliation ?? throw new AssertFailedException("New affiliation did not open.");
        affiliation.Department = "Physics";
        Assert.IsNull(page.DraftForRecovery(RecoveryReasons.Error)?.UnsavedLibrary, "An affiliation with no institution was made.");
        affiliation.Institution = " University of Tests ";
        RecoveryDraftLibrary withAffiliation = page.DraftForRecovery(RecoveryReasons.Error)?.UnsavedLibrary ?? throw new AssertFailedException("The typed affiliation is not in the draft.");
        Assert.AreEqual(("University of Tests", "Physics"), (withAffiliation.Affiliations.Single().Institution, withAffiliation.Affiliations.Single().Department));
        Assert.AreEqual(" University of Tests ", affiliation.Institution);
        Assert.AreEqual(0, rig.Session.Store.Writes, "Nothing was saved.");
    }

    // R-8 with the Overview's open Add a journal form: Add would make the
    // journal and choose it as the target, but a draft holds no journals, so
    // the typed name goes in as the target journal's text, unlinked (as
    // L-10's journal added on the page), and the page keeps its form.
    [TestMethod]
    public async Task ADraftHoldsTheOpenAddAJournalFormsNameAsTheTargetJournal()
    {
        Manuscript paper = Papers.Paper("A Study of Tests", journal: "J. Tests");
        paper.TargetJournalId = s_journal;
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        JournalChooserViewModel chooser = rig.Overview.Chooser;
        chooser.OpenCommand.Execute(null);
        chooser.StartAddingCommand.Execute(null);
        chooser.NewName = "  A Review Typed Here  ";
        Assert.IsTrue(chooser.HasFormInput, "The form holds no typed text.");

        Assert.IsTrue(rig.Drafts.WriteFrom(page, RecoveryReasons.Error));

        RecoveryDraft draft = ReadMain() ?? throw new AssertFailedException("No draft was written.");
        Assert.AreEqual(("A Review Typed Here", (Guid?)null), (draft.Manuscript.TargetJournal, draft.Manuscript.TargetJournalId));
        Assert.IsNull(draft.UnsavedLibrary, "The typed journal made a library part.");
        Assert.AreEqual(("J. Tests", (Guid?)s_journal, "  A Review Typed Here  "), (page.Copy.Working.TargetJournal, page.Copy.Working.TargetJournalId, chooser.NewName),
            "The page's copy or its form changed.");
    }

    // A new page's draft is keyed by its new id: a later start keeps it and
    // does not offer it (the library does not hold that id), and the page's
    // first save, which creates the record, deletes it.
    [TestMethod]
    public async Task ANewPagesDraftIsKeyedByItsNewId()
    {
        Manuscript other = Papers.Paper("Another Study");
        var rig = await Rig.Start(_data, other);
        rig.Shell.OfferRecoveryDrafts();
        PageRequest request = PageRequest.NewManuscript();
        Assert.IsTrue(await rig.Shell.Navigator.GoAsync(request), "The new page did not show.");
        ManuscriptEditorViewModel page = rig.Page;
        rig.Overview.TitleText.Text = "A Study Begun Here";

        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error), "The new page gave no draft.");

        RecoveryDraft draft = ReadMain() ?? throw new AssertFailedException("No draft was written.");
        Assert.AreEqual((request.ManuscriptId, request.ManuscriptId, "A Study Begun Here"), (draft.ManuscriptId, draft.Manuscript.Id, draft.Manuscript.Title));
        var next = new RecoveryDrafts(_data);
        next.ReadAtStart([other.Id]);
        next.OpenWith(_ => Task.FromResult(true));
        Assert.IsEmpty(next.Offers, "A later start offered a draft of a record the library does not hold.");

        Assert.IsTrue(await page.SaveAsync(), "The new manuscript's save did not go through.");
        Assert.AreEqual("A Study Begun Here", rig.Session.Store.Find(request.ManuscriptId)?.Title);
        Assert.IsFalse(File.Exists(MainFile), "The first save left the new page's draft.");
    }

    // A new page's Discard deletes the draft an error wrote for it, as the
    // Discard of a saved record does (R-4): the page starts again empty.
    [TestMethod]
    public async Task ANewPagesDiscardDeletesItsErrorDraft()
    {
        Manuscript other = Papers.Paper("Another Study");
        var rig = await Rig.Start(_data, other);
        Assert.IsTrue(await rig.Shell.Navigator.GoAsync(PageRequest.NewManuscript()), "The new page did not show.");
        ManuscriptEditorViewModel page = rig.Page;
        rig.Overview.TitleText.Text = "A Study Begun Here";
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error), "The new page gave no draft.");
        Assert.IsTrue(File.Exists(MainFile));

        page.Discard();

        Assert.IsTrue(page.IsNewManuscript);
        Assert.IsFalse(File.Exists(MainFile), "A new page's Discard left the error's draft.");
    }

    // An edit applied in the Versions section is in the draft a shutdown
    // writes, and the next start's Open shows it as unsaved work.
    [TestMethod]
    public async Task AVersionAddedOnThePageIsInTheShutdownDraftAndComesBack()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        var versions = page.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Versions.VersionsSection>().Single();
        versions.AddVersionCommand.Execute(null);
        versions.Editor!.Label = "Kept through the shutdown";
        versions.Editor.FinishCommand.Execute(null);
        Assert.IsNull(versions.Editor, "The version was not applied.");
        Assert.IsTrue(page.HasUnsavedWork);

        Assert.IsTrue(rig.Shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully);
        rig.Shell.DraftsAtWindowClosed();
        Assert.AreEqual("Kept through the shutdown", ReadMain()?.Manuscript.Versions.SingleOrDefault()?.Label, "The draft does not hold the version.");

        var next = await Rig.Start(_data, paper);
        next.Shell.OfferRecoveryDrafts();
        ManuscriptEditorViewModel again = await next.Open(paper.Id);
        Assert.AreEqual("Kept through the shutdown", again.Copy.Working.Versions.SingleOrDefault()?.Label);
        Assert.IsTrue(again.HasUnsavedWork);
        Assert.HasCount(1, again.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Versions.VersionsSection>().Single().Rows);
    }

    // An edit applied in the Submissions section is in the draft a shutdown
    // writes, and the next start's Open shows it as unsaved work.
    [TestMethod]
    public async Task ASubmissionEditedOnThePageIsInTheShutdownDraftAndComesBack()
    {
        Manuscript paper = Papers.Waiting("A Study of Tests", 30);
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        var submissions = page.Sections.OfType<PaperRoute.ViewModels.ManuscriptPage.Submissions.SubmissionsSection>().Single();
        submissions.EditCommand.Execute(null);
        submissions.Editor!.ManuscriptNumber = "KEPT-7";
        await submissions.Editor.SaveCommand.ExecuteAsync(null);
        Assert.IsNull(submissions.Editor, "The edit was not applied.");
        Assert.IsTrue(page.HasUnsavedWork);

        Assert.IsTrue(rig.Shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully);
        rig.Shell.DraftsAtWindowClosed();
        Assert.AreEqual("KEPT-7", ReadMain()?.Manuscript.Submissions.Single().ManuscriptNumber, "The draft does not hold the edit.");

        var next = await Rig.Start(_data, paper);
        next.Shell.OfferRecoveryDrafts();
        ManuscriptEditorViewModel again = await next.Open(paper.Id);
        Assert.AreEqual("KEPT-7", again.Copy.Working.Submissions.Single().ManuscriptNumber);
        Assert.IsTrue(again.HasUnsavedWork);
    }

    // R-9: every route that opens a manuscript (a request, a waypoint's
    // section, a card, the notice's Open) offers its waiting draft first.
    [TestMethod]
    [DataRow("request", DisplayName = "a request (the Library, history)")]
    [DataRow("section", DisplayName = "a waypoint's section")]
    [DataRow("card", DisplayName = "a card on the Board")]
    [DataRow("notice", DisplayName = "the notice's Open")]
    public async Task OpeningADraftedManuscriptByAnyRouteOffersTheDraftFirst(string route)
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        Keep(_data, paper.Id, "Kept title", s_older);
        var rig = await Rig.Start(_data, paper);
        rig.Shell.OfferRecoveryDrafts();

        switch (route)
        {
            case "request":
                Assert.IsTrue(await rig.Shell.Navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id)));
                break;
            case "section":
                Assert.IsTrue(await rig.Shell.Navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Authors)));
                break;
            case "card":
                rig.Board.Render();
                CardViewModel card = rig.Board.Shelves.SelectMany(shelf => shelf.Cards).Single(item => item.Id == paper.Id);
                await rig.Board.OpenCardCommand.ExecuteAsync(card);
                break;
            default:
                StandingNotice notice = rig.Shell.NoticeStrip.StandingNotices.Single();
                await ((IAsyncRelayCommand)notice.Actions[0].Command).ExecuteAsync(null);
                break;
        }

        ManuscriptEditorViewModel page = rig.Page;
        Assert.AreEqual(("Kept title", true), (page.Copy.Working.Title, page.Copy.IsRecovered), route);
        Assert.IsEmpty(rig.Shell.NoticeStrip.StandingNotices, route + ": the notice stayed.");
    }

    // X-1 to X-4 are the page's delete (DeleteOnThePageTests); here only its
    // draft: a deleted manuscript takes this session's draft of it along,
    // and a cancelled delete keeps it.
    [TestMethod]
    public async Task ADeletedManuscriptsDraftGoesWithIt()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        rig.Shell.OfferRecoveryDrafts();
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Typed before the delete";
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error));

        page.PageInteractions = new DeleteAnswers(confirm: false);
        await page.DeleteManuscriptCommand.ExecuteAsync(null);
        Assert.IsTrue(File.Exists(MainFile), "A cancelled delete took the draft.");
        Assert.AreEqual(("A Study of Tests", true, (Guid?)paper.Id), (rig.Session.Store.Find(paper.Id)?.Title, page.HasUnsavedWork, rig.Shell.Navigator.Current?.ManuscriptId),
            "A cancelled delete changed the record or left the page.");

        page.PageInteractions = new DeleteAnswers(confirm: true);
        await page.DeleteManuscriptCommand.ExecuteAsync(null);

        Assert.IsNull(rig.Session.Store.Find(paper.Id), "The record was not deleted.");
        Assert.IsFalse(File.Exists(MainFile), "The deleted manuscript's draft stayed.");
    }

    // A person's own library, which saves since 1.1.0-preview.1, keeps
    // drafts as the example does: the draft an earlier session kept is
    // offered, and a shutdown writes the page's unsaved work, with today's
    // reason.
    [TestMethod]
    public async Task APersonsOwnLibraryKeepsDraftsAsALibraryThatSaves()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        Manuscript other = Papers.Paper("Another Study");
        Keep(Path.Combine(_data, "recovery", RecoveryDrafts.WaitingSlotPrefix + other.Id.ToString("N")), other.Id, "Kept title", s_older);
        var rig = await Rig.Start(_data, paper, other);
        rig.Session.Kind = LibraryKind.Own;

        rig.Shell.OfferRecoveryDrafts();
        Assert.IsNotNull(rig.Shell.DraftNotices, "The kept draft was not offered.");
        CollectionAssert.AreEqual(new[] { DraftNotices.KeyOf(other.Id) }, rig.Shell.NoticeStrip.StandingNotices.Select(notice => notice.Key).ToArray());
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Typed on a person's own library";
        Assert.IsTrue(page.HasUnsavedWork);

        Assert.IsTrue(rig.Shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully);
        rig.Shell.DraftsAtWindowClosed();

        RecoveryDraft? draft = ReadMain();
        Assert.AreEqual(("Typed on a person's own library", RecoveryReasons.Shutdown), (draft?.Manuscript.Title, draft?.Reason), "The shutdown wrote no draft for the own library.");
    }

    // A library that cannot be written (a snapshot; a person's own library
    // too until 1.1.0-preview.1 lifted its guard): nothing is offered, opened
    // from a draft, written or deleted, by the shutdown or the error path.
    [TestMethod]
    [DataRow(LibraryKind.Snapshot, DisplayName = "a snapshot")]
    public async Task NoDraftIsReadOrWrittenForALibraryThatCannotBeWritten(LibraryKind kind)
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        Manuscript other = Papers.Paper("Another Study");
        Keep(_data, paper.Id, "Kept title", s_older);
        byte[] before = File.ReadAllBytes(MainFile);
        var rig = await Rig.Start(_data, paper, other);
        rig.Session.Kind = kind;
        rig.Session.Store.CanSave = false;

        rig.Shell.OfferRecoveryDrafts();
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        Assert.AreEqual(("A Study of Tests", false), (page.Copy.Working.Title, page.Copy.IsRecovered), "The draft was opened.");
        await rig.Open(other.Id);
        Assert.IsTrue(page.Copy.Edit(working => working.Title = "Typed anyway"));
        Assert.IsFalse(rig.ErrorPath().WriteDraft(RecoveryReasons.Error), "The error path wrote a draft.");
        Assert.IsTrue(rig.Shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully);
        rig.Shell.DraftsAtWindowClosed();

        Assert.IsNull(rig.Shell.DraftNotices);
        Assert.IsEmpty(rig.Shell.NoticeStrip.StandingNotices);
        CollectionAssert.AreEqual(new[] { MainFile }, Directory.GetFiles(_data, "*", SearchOption.AllDirectories), "A draft was written.");
        CollectionAssert.AreEqual(before, File.ReadAllBytes(MainFile), "The kept draft was changed.");
    }

    // D2 5.3: nothing before the first render's offer; then one notice per
    // draft, newest first, in today's words with when it was kept, Open and
    // Discard, staying through library changes until answered.
    [TestMethod]
    public async Task TheNoticesComeAfterTheFirstRenderNewestFirstAndStayUntilAnswered()
    {
        Manuscript older = Papers.Paper("The Older Study");
        Manuscript newer = Papers.Paper("The Newer Study");
        Keep(_data, older.Id, "Older, changed", s_older);
        Keep(Path.Combine(_data, "recovery", RecoveryDrafts.WaitingSlotPrefix + newer.Id.ToString("N")), newer.Id, "Newer, changed", s_newer);
        var rig = await Rig.Start(_data, older, newer);
        Assert.IsEmpty(rig.Shell.NoticeStrip.StandingNotices, "A notice came before the offer.");

        rig.Shell.OfferRecoveryDrafts();
        rig.Shell.OfferRecoveryDrafts();
        rig.Session.Store.RaiseLibraryChanged();

        IReadOnlyList<StandingNotice> notices = rig.Shell.NoticeStrip.StandingNotices;
        CollectionAssert.AreEqual(new[] { DraftNotices.KeyOf(newer.Id), DraftNotices.KeyOf(older.Id) }, notices.Select(notice => notice.Key).ToArray());
        Assert.AreEqual(
            "PaperRoute closed before your changes to 'The Newer Study' were saved (" + s_newer.ToLocalTime().ToString("g", System.Globalization.CultureInfo.CurrentCulture) + ").",
            notices[0].Text, "Today's sentence (Form1.RecoveryDraft.vb:121-125), the library's title, and when.");
        Assert.IsTrue(notices.All(notice => notice.Kind == NoticeKind.Info));
        CollectionAssert.AreEqual(new[] { "Open", "Discard" }, notices[0].Actions.Select(action => action.Label).ToArray());
    }

    // D2 5.3: Open asks the navigator for the manuscript page at that
    // manuscript, whose load adopts the draft.
    [TestMethod]
    public async Task OpenAsksThePageToOpenTheManuscript()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        Manuscript other = Papers.Paper("Another Study");
        Keep(_data, paper.Id, "Kept title", s_older);
        var rig = await Rig.Start(_data, other, paper);
        rig.Shell.OfferRecoveryDrafts();

        await ((IAsyncRelayCommand)rig.Shell.NoticeStrip.StandingNotices.Single().Actions[0].Command).ExecuteAsync(null);

        Assert.AreEqual((PageKey.Manuscript, paper.Id), (rig.Shell.Navigator.Current?.Page, rig.Shell.Navigator.Current?.ManuscriptId));
        Assert.AreEqual("Kept title", rig.Page.Copy.Working.Title);
    }

    // D2 5.3: Discard withdraws the notice and puts up its Undo, the file
    // kept; Undo brings the notice back; the window's close deletes a
    // discarded draft, and Undo then finds nothing.
    [TestMethod]
    public async Task TheNoticeIsWithdrawnOnAdoptOrDiscard()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        Keep(_data, paper.Id, "Kept title", s_older);
        var rig = await Rig.Start(_data, paper);
        rig.Shell.OfferRecoveryDrafts();
        string key = DraftNotices.KeyOf(paper.Id);

        rig.Shell.NoticeStrip.StandingNotices.Single().Actions[1].Command.Execute(null);

        StandingNotice discarded = rig.Shell.NoticeStrip.StandingNotices.Single();
        Assert.AreEqual((DraftNotices.DiscardedKeyOf(paper.Id), "Discarded the kept changes to 'A Study of Tests'.", "Undo"),
            (discarded.Key, discarded.Text, discarded.Actions.Single().Label));
        Assert.IsTrue(File.Exists(MainFile), "Discard deleted the file before the close.");
        discarded.Actions.Single().Command.Execute(null);
        Assert.AreEqual(key, rig.Shell.NoticeStrip.StandingNotices.Single().Key, "Undo did not offer the draft again.");

        rig.Shell.NoticeStrip.StandingNotices.Single().Actions[1].Command.Execute(null);
        rig.Shell.DraftsAtWindowClosed();
        Assert.IsFalse(File.Exists(MainFile), "The close kept a discarded draft.");
        Assert.IsFalse(rig.Drafts.Undo(paper.Id));
    }

    // D2 5.3: the error path writes through the shell's one RecoveryDrafts,
    // the one the page deletes from; the problem window is the error path's
    // (ErrorHandlingTests), which writes before it shows.
    [TestMethod]
    public async Task AnInterfaceErrorWritesTheDraftThroughTheShellsDrafts()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Typed before the error";
        ErrorScene scene = InterfaceErrors.SceneOf(rig.Shell, rig.Session, _root);

        Assert.AreSame(rig.Drafts, scene.Drafts);
        Assert.AreSame(page, scene.DraftSource, "The page is no longer its own draft source.");
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error));
        Assert.AreEqual(("Typed before the error", RecoveryReasons.Error), (ReadMain()?.Manuscript.Title, ReadMain()?.Reason));
        page.Discard();
        Assert.IsFalse(File.Exists(MainFile), "The page did not delete the error's draft.");
    }

    // D2 5.3: a window handing over to another copy (a restore, an update)
    // writes no draft, at a shutdown too, and deletes this session's own.
    [TestMethod]
    public async Task AHandOverWritesNoDraft()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Typed before the hand-over";
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error));

        rig.Shell.HandOver();
        Assert.IsTrue(rig.Shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully);
        rig.Shell.DraftsAtWindowClosed();

        Assert.IsFalse(File.Exists(MainFile), "A draft stayed after the hand-over.");
        Assert.IsFalse(rig.Drafts.WriteFrom(rig.Page, RecoveryReasons.Shutdown), "A draft was written after the hand-over.");
        Assert.IsFalse(File.Exists(MainFile));
    }

    // An operating system's shutdown while a restore runs (1.0.x's #116): the
    // close waits for the restore's worker, and the restore's own end, which
    // hands over, is still queued on the thread the close blocks. Nothing of
    // the replaced library reaches the restored one: no draft of the page that
    // was open, and no retry of a failed save.
    [TestMethod]
    public async Task AShutdownDuringARestoreWritesNothingOfTheReplacedLibrary()
    {
        LargeLibraryFixture.WriteExample(_root);
        using var session = new DiskLibrarySession(_data, Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        string zip = Path.Combine(_root, "out.zip");
        Assert.AreEqual(ArchiveOutcomeKind.Done, (await session.BackupAsync(zip, CancellationToken.None)).Kind);
        Manuscript paper = session.Manuscripts.First(item => item.Location == ManuscriptLocation.Pipeline);
        string title = paper.Title;

        var drafts = new RecoveryDrafts(_data);
        var shell = new ShellViewModel(session, new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher()), PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer(), recovery: drafts);
        Assert.IsTrue(await shell.Navigator.GoAsync(PageRequest.ManuscriptAt(paper.Id)), "The manuscript page did not show.");
        var page = (ManuscriptEditorViewModel)shell.Navigator.CurrentPage!;
        page.Sections.OfType<OverviewSection>().Single().TitleText.Text = "Typed before the restore";
        Assert.IsTrue(drafts.WriteFrom(page, RecoveryReasons.Error), "The page gave no draft to write.");
        Directory.CreateDirectory(Path.Combine(_data, "manuscripts.tmp"));
        Assert.AreEqual(SaveOutcomeKind.Failed, (await session.SaveAsync(CancellationToken.None)).Kind);
        Directory.Delete(Path.Combine(_data, "manuscripts.tmp"));

        // The restore starts on a thread whose queue does not run, as the
        // interface thread's does not while the shutdown's close blocks it.
        var thread = new InterfaceThread();
        (Task<ArchiveOutcome<RestoreResult>> restore, bool closed) = thread.Enter(() =>
            (session.RestoreAsync(zip, CancellationToken.None), shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully));

        Assert.IsTrue(closed, "The shutdown's close did not end at once.");
        Assert.IsFalse(restore.IsCompleted, "The restore's own end ran: the test no longer plays a blocked interface thread.");
        Assert.IsTrue(session.LibraryReplaced, "The close did not wait for the restore.");
        Assert.IsTrue(shell.IsHandingOver);
        Assert.IsNull(shell.ShutdownRetry, "The replaced library's failed save was tried again.");
        Assert.IsFalse(File.Exists(MainFile), "A draft of the replaced library's page is in the restored library's folder.");
        Assert.AreEqual(title, new ManuscriptRepository(_data, Path.Combine(_root, "library")).Load().Single(item => item.Id == paper.Id).Title);

        Assert.IsTrue(thread.RunUntil(() => restore.IsCompleted, TimeSpan.FromSeconds(60)), "The restore's own end did not run.");
        Assert.AreEqual(ArchiveOutcomeKind.Done, (await restore).Kind);
        Assert.IsFalse(File.Exists(MainFile), "The restore's end brought the draft back.");
    }

    // D2 5.3: a normal close deletes this session's draft and writes none
    // after it.
    [TestMethod]
    public async Task ANormalCloseDeletesThisSessionsDraft()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        await rig.Open(paper.Id);
        rig.Overview.TitleText.Text = "Typed before the close";
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error));

        rig.Shell.DraftsAtWindowClosed();

        Assert.IsFalse(File.Exists(MainFile));
        Assert.IsTrue(rig.Drafts.HasEnded);
        Assert.IsFalse(rig.ErrorPath().WriteDraft(RecoveryReasons.Error), "A draft was written after the close.");
    }

    // The window over the example library on disk: the start's offer shows
    // the notice in the strip with its two buttons; Open shows the page with
    // the draft's title as unsaved; Save writes it to disk and deletes the
    // draft, and the next start reads nothing to offer.
    [TestMethod]
    public void TheNoticeShowsInTheWindowAndOpenThenSaveRoundTripsOnTheExampleLibrary()
    {
        LargeLibraryFixture.WriteExample(_root);
        using var session = new DiskLibrarySession(_data, Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Manuscript paper = session.Manuscripts.First(item => item.Location == ManuscriptLocation.Pipeline);
        string title = paper.Title + " (kept by a crash)";
        Keep(_data, paper.Id, title, s_older);

        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using PageWindow window = PageWindow.Show(session, null, ThemeVariant.Light);
            found.Add("before the offer " + StripTexts(window.Window).Count(text => text.StartsWith("PaperRoute closed", StringComparison.Ordinal)));
            window.Board.Shell.OfferRecoveryDrafts();
            Dispatcher.UIThread.RunJobs();
            found.Add("notice " + StripTexts(window.Window).Single(text => text.StartsWith("PaperRoute closed", StringComparison.Ordinal)).Contains(paper.Title, StringComparison.Ordinal));
            Button[] buttons = [.. NoticeButtons(window.Window)];
            found.Add("buttons " + string.Join(", ", buttons.Select(button => button.Content)));
            window.Click(buttons[0]);
            Assert.IsTrue(BoardWindow.WaitFor(() => window.Board.Shell.Navigator.Current?.Page == PageKey.Manuscript, PageWindow.Limit), "Open did not show the page.");
            Dispatcher.UIThread.RunJobs();
            found.Add("title box " + (window.TitleBox.Text == title) + ", unsaved " + window.Page.HasUnsavedWork + ", notices " + NoticeButtons(window.Window).Count());
            window.Click(window.Part<Button>("Save"));
            window.WaitForSave();
            found.Add("saved, unsaved " + window.Page.HasUnsavedWork);
            return found.ToArray();
        });

        CollectionAssert.AreEqual(
            new[] { "before the offer 0", "notice True", "buttons Open, Discard", "title box True, unsaved True, notices 0", "saved, unsaved False" },
            seen,
            string.Join(Environment.NewLine, seen));
        Assert.IsFalse(File.Exists(MainFile), "The save left the draft.");
        using var reread = new DiskLibrarySession(_data, Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        reread.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Assert.AreEqual(title, reread.Manuscripts.Single(item => item.Id == paper.Id).Title, "The draft's title is not on disk.");
        var next = new RecoveryDrafts(_data);
        next.ReadAtStart([.. reread.Manuscripts.Select(item => item.Id)]);
        Assert.IsNull(next.PendingDraftFor(paper.Id), "The next start would offer the saved draft again.");
    }

    // The kept-changes notices' buttons, for a screen reader, say what they
    // act on (start-up design D2, the accessibility table): Open and Discard
    // the kept changes to the manuscript's title, and after Discard, Undo
    // discarding them. Every other notice's buttons are named by their labels.
    [TestMethod]
    public void TheKeptChangesButtonsAreNamedWithTheTitle()
    {
        LargeLibraryFixture.WriteExample(_root);
        using var session = new DiskLibrarySession(_data, Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        Manuscript paper = session.Manuscripts.First(item => item.Location == ManuscriptLocation.Pipeline);
        Keep(_data, paper.Id, paper.Title + " (kept)", s_older);

        string[] seen = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            board.Shell.OfferRecoveryDrafts();
            Dispatcher.UIThread.RunJobs();
            found.AddRange(NoticeStripViewTests.Buttons(board.Window).Select(Named));
            board.Click(NoticeStripViewTests.Buttons(board.Window).Single(button => button.Content is DraftNotices.DiscardText));
            Dispatcher.UIThread.RunJobs();
            ((IInteractions)board.Shell).Show(new StandingNotice("save-failed", "Warning: latest changes were not saved.", NoticeKind.Failure,
                [new NoticeAction("Try again", new RelayCommand(() => { }))]));
            Dispatcher.UIThread.RunJobs();
            found.AddRange(NoticeStripViewTests.Buttons(board.Window).Select(Named));
            return found.ToArray();
        });

        CollectionAssert.AreEqual(
            new[]
            {
                "Open: Open the kept changes to '" + paper.Title + "'",
                "Discard: Discard the kept changes to '" + paper.Title + "'",
                "Try again: Try again",
                "Undo: Undo discarding the changes to '" + paper.Title + "'",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // W2 (a), the window's close: after an error kept a draft, an ordinary
    // close asks the page once; Cancel keeps the window and the draft, No
    // closes and deletes it, and the closed window ends the session's drafts.
    [TestMethod]
    public async Task AnOrdinaryCloseAsksAndItsAnswerEndsTheDraft()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        var questions = new ScriptedInteractions();
        page.PageInteractions = questions;
        rig.Overview.TitleText.Text = "Typed before the error";
        Assert.IsTrue(rig.ErrorPath().WriteDraft(RecoveryReasons.Error));

        questions.Answers.Enqueue(SaveChoice.Cancel);
        Assert.IsFalse(await rig.Shell.CloseAsync(CloseKind.Ordinary), "Cancel let the window close.");
        Assert.IsTrue(File.Exists(MainFile), "Cancel deleted the draft.");

        questions.Answers.Enqueue(SaveChoice.No);
        Assert.IsTrue(await rig.Shell.CloseAsync(CloseKind.Ordinary), "No kept the window open.");
        Assert.IsFalse(File.Exists(MainFile), "No left the draft.");
        rig.Shell.DraftsAtWindowClosed();

        Assert.HasCount(2, questions.Questions, "The page was not asked once for each close.");
        Assert.IsTrue(rig.Drafts.HasEnded, "The closed window left the session's drafts going.");
        Assert.IsFalse(rig.Drafts.WriteFrom(rig.Page, RecoveryReasons.Shutdown), "A draft was written after the close.");
    }

    // W2 (b), a SIGTERM: the shell's shutdown close writes the page's draft
    // through the shell's drafts and asks nothing; the app then ends once with
    // 0, and its forced end closes the window with an ordinary close, which
    // asks nothing either and keeps the draft for the next start.
    [TestMethod]
    public async Task ASigtermKeepsTheDraftAndAsksNothing()
    {
        Manuscript paper = Papers.Paper("A Study of Tests");
        var rig = await Rig.Start(_data, paper);
        ManuscriptEditorViewModel page = await rig.Open(paper.Id);
        var questions = new ScriptedInteractions();
        page.PageInteractions = questions;
        rig.Overview.TitleText.Text = "Typed before the signal";
        var ended = new List<int>();
        using var errors = new InterfaceErrors(() => null, ended.Add);

        await errors.CloseAsAShutdownAsync(rig.Shell);
        ValueTask<bool> forced = rig.Shell.CloseAsync(CloseKind.Ordinary);
        rig.Shell.DraftsAtWindowClosed();

        Assert.IsTrue(forced.IsCompleted, "The forced end's close waited.");
        Assert.IsEmpty(questions.Questions, "The SIGTERM's close asked the page.");
        CollectionAssert.AreEqual(new[] { 0 }, ended.ToArray(), "The app did not end once with 0.");
        RecoveryDraft? draft = ReadMain();
        Assert.AreEqual(("Typed before the signal", RecoveryReasons.Shutdown), (draft?.Manuscript.Title, draft?.Reason));
    }

    private static string Named(Button button) => button.Content + ": " + AutomationProperties.GetName(button);

    private static WorkingCopy Loaded(Manuscript original)
    {
        var copy = new WorkingCopy();
        copy.Load(original, new AuthorLibraryData { Journals = [new JournalRecord { Id = s_journal, Name = "Journal of Tests" }] });
        return copy;
    }

    private static RecoveryDraft Draft(WorkingCopy copy) => copy.ToRecoveryDraft(copy.Original!.Id, RecoveryReasons.Error, s_newer);

    // A draft an earlier session kept in the slot whose folder is given.
    private static void Keep(string folder, Guid id, string title, DateTime writtenAtUtc) =>
        new RecoveryDraftStore(folder).Write(TestDraftPage.Draft(id, title, writtenAtUtc, RecoveryReasons.Error));

    private RecoveryDraft? ReadMain() => new RecoveryDraftStore(_data).Read();

    private static IEnumerable<string> StripTexts(Window window) =>
        NoticeStripViewTests.Strip(window).GetVisualDescendants().OfType<TextBlock>().Where(block => block.IsEffectivelyVisible).Select(block => block.Text ?? string.Empty);

    private static IEnumerable<Button> NoticeButtons(Window window) =>
        NoticeStripViewTests.Buttons(window).Where(button => button.Content is DraftNotices.OpenText or DraftNotices.DiscardText);

    // The shell over a library in memory whose page store is the fake store:
    // the manuscript page is the catalog's own, every other page a fake; the
    // app's one RecoveryDrafts over the test's folder. The Board shows first.
    private sealed class Rig
    {
        private Rig(string data, Manuscript[] papers)
        {
            Session = new NewPageSession(papers);
            Drafts = new RecoveryDrafts(data);
            DataFolder = data;
            var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row =>
                row.Key == PageKey.Manuscript || row.Key == PageKey.Board ? row : row with { Make = _ => new FakePage(row.Key) }));
            Board = new BoardViewModel(Session, new ManualDebouncer(), new QueuedUiDispatcher());
            Shell = new ShellViewModel(Session, Board, catalog, new QueuedUiDispatcher(), new ManualDebouncer(), recovery: Drafts);
        }

        public NewPageSession Session { get; }

        public RecoveryDrafts Drafts { get; }

        public string DataFolder { get; }

        public BoardViewModel Board { get; }

        public ShellViewModel Shell { get; }

        public ManuscriptEditorViewModel Page =>
            Shell.Navigator.CurrentPage as ManuscriptEditorViewModel
            ?? throw new AssertFailedException($"The page shown is {Shell.Navigator.CurrentPage?.GetType().Name}, not the manuscript page.");

        public OverviewSection Overview => Page.Sections.OfType<OverviewSection>().Single();

        public static async Task<Rig> Start(string data, params Manuscript[] papers)
        {
            var rig = new Rig(data, papers);
            Assert.IsTrue(await rig.Shell.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The Board did not show.");
            return rig;
        }

        public async Task<ManuscriptEditorViewModel> Open(Guid id)
        {
            Assert.IsTrue(await Shell.Navigator.GoAsync(PageRequest.ManuscriptAt(id)), "The manuscript page did not show.");
            return Page;
        }

        // The error path as the app hooks it, over the shell's scene.
        public ErrorHandling ErrorPath() =>
            new(new RecordingReports(), new RecordingWindows(), new QueuedUiDispatcher(), () => new ErrorScene(Session, Shell.CurrentPage, DataFolder, Shell.Services.Recovery), () => "9.9.9", () => Papers.Today);
    }

    // The typed-word window answered by the test; the save question is never
    // asked on a delete.
    private sealed class DeleteAnswers(bool confirm) : IPageInteractions
    {
        public Task<SaveChoice> AskToSaveAsync(string title, string hint) =>
            throw new AssertFailedException($"The page asked to save '{title}' on a delete.");

        public Task<bool> ConfirmDeleteManuscriptAsync(string title) => Task.FromResult(confirm);
    }
}
