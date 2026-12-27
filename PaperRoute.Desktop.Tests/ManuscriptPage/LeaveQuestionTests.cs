using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Build 9's F1b (the design's tests F-10 to F-18, F-21, F-22, F-28 and F-29):
// the save question on leaving, as Form1.ManuscriptPage.vb:1251-1301 asks
// it, through the frame's guard, with no window. The person's answers are
// scripted (ScriptedInteractions); the store is the one in memory. Where a
// test leaves through the shell's navigator, the manuscript page is a
// stand-in that hands the navigator's leave guard (IPage.CanLeaveAsync) to
// the frame, as the page's view will (V1a).
[TestClass]
public sealed class LeaveQuestionTests : StorageCheckedTests
{
    private const string Edited = "A Second Study of Tests";
    private const string DiskFull = "PaperRoute could not save the library. There is not enough space on the disk.";

    // F-10
    [TestMethod]
    public async Task TheQuestionIsNotAskedWithNothingUnsavedEvenAfterAFailedLibrarySave()
    {
        Page page = Page.Open(Paper());
        page.Store.LastLibrarySaveFailed = true;
        Assert.IsTrue(page.Frame.ShowsSaveBar, "The bar does not show after a failed library save.");

        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "A page with nothing unsaved refused to be left.");
        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Backup));

        Assert.IsEmpty(page.Questions.Questions, "The question was asked with nothing unsaved.");
        Assert.AreEqual(0, page.Store.Writes);
    }

    // F-11
    [TestMethod]
    public async Task TheQuestionNamesTheSavedTitleOrThisManuscript()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
        Assert.AreEqual("A Study of Tests", page.Questions.Questions.Single().Title, "The question did not name the saved title.");

        // The library no longer holds the record (removed elsewhere).
        await page.Store.DeleteManuscriptAsync(page.Saved.Id, CancellationToken.None);
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);
        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
        Assert.AreEqual("this manuscript", page.Questions.Questions[^1].Title);
    }

    // F-12
    [TestMethod]
    public async Task TheQuestionsTextCaptionButtonsAndDefaultAreTodays()
    {
        Assert.AreEqual("Unsaved Changes", LeaveQuestion.Caption);
        Assert.AreEqual(
            "Save your changes to 'A Study of Tests'?" + Environment.NewLine + Environment.NewLine + "Choose No to discard them.",
            LeaveQuestion.Text("A Study of Tests", LeaveKind.Leave.Hint()));
        CollectionAssert.AreEqual(new[] { SaveChoice.Yes, SaveChoice.No, SaveChoice.Cancel }, LeaveQuestion.Choices.ToArray());
        Assert.AreEqual(SaveChoice.Yes, LeaveQuestion.DefaultChoice);

        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);
        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave));
        Assert.AreEqual(new SaveQuestion("A Study of Tests", "Choose No to discard them."), page.Questions.Questions.Single());
    }

    // F-13
    [TestMethod]
    public async Task YesSavesAndGoesOn()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Questions.Answers.Enqueue(SaveChoice.Yes);

        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "Yes with a save that went through stayed.");

        Assert.AreEqual(1, page.Store.Saves);
        Assert.AreEqual(Edited, page.Saved.Title, "Yes did not save the edit.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    [TestMethod]
    public async Task YesWithAFailedSaveStays()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Store.Results.Enqueue(ManuscriptSaveResult.Failed(DiskFull, authorLibraryWritten: false));
        page.Questions.Answers.Enqueue(SaveChoice.Yes);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "Yes with a failed save went on.");

        AssertStayedWithTheEdit(page);
        Assert.AreEqual("A Study of Tests", page.Saved.Title, "A failed save reached the session's record.");
        CollectionAssert.AreEqual(new[] { LibrarySaveReport.CouldNotSave(DiskFull) }, page.Notices.Notices);
    }

    [TestMethod]
    public async Task YesWithABlankTitleStays()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = "   ";
        page.Questions.Answers.Enqueue(SaveChoice.Yes);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "Yes with a blank title went on.");

        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(ManuscriptEditorViewModel.TitleRequired, page.Frame.Problems.Single().Message);
        Assert.IsTrue(page.Frame.HasUnsavedWork);
    }

    [TestMethod]
    public async Task YesWithAStageThatNeedsAStepStays()
    {
        Page page = Page.Open(Paper());
        page.Frame.Copy.HoldStage(PaperStage.Revision);
        page.Questions.Answers.Enqueue(SaveChoice.Yes);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "Yes with a stage that needs a step went on.");

        Assert.AreEqual(0, page.Store.Writes);
        Assert.AreEqual(PaperStage.Revision, page.Frame.Copy.HeldStage, "The held stage was dropped.");
        Assert.AreEqual("PaperRoute did not find a revision editorial decision, so the current stage was not changed.", page.Frame.StageMessage);
    }

    [TestMethod]
    public async Task YesWhileLibraryWorkRunsStays()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Store.SetBusy(true);
        page.Questions.Answers.Enqueue(SaveChoice.Yes);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "Yes while library work runs went on.");

        AssertStayedWithTheEdit(page);
        Assert.IsEmpty(page.Notices.Notices, "A refused save said something.");
    }

    [TestMethod]
    public async Task YesWithAnIncompleteNewRowStays()
    {
        var section = new StandInSection();
        Page page = Page.Open(Paper(), section);
        section.IncompleteRow = true;
        page.Questions.Answers.Enqueue(SaveChoice.Yes);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "Yes with an incomplete new row went on.");

        Assert.AreEqual(0, page.Store.Writes);
        Assert.IsTrue(section.HasPendingInput(), "The incomplete row was dropped.");
        Assert.AreEqual(StandInSection.IncompleteRowField, page.Frame.Problems.Single().Field);
    }

    // F-14
    [TestMethod]
    public async Task NoGoesOnAndDropsTheWorkingCopyAndPendingInput()
    {
        var section = new StandInSection();
        Page page = Page.Open(Paper(), section);
        page.Title.Text = Edited;
        section.TypedTag = "meth";
        page.Questions.Answers.Enqueue(SaveChoice.No);

        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "No stayed.");

        Assert.AreEqual(0, page.Store.Writes, "No wrote.");
        Assert.AreEqual("A Study of Tests", page.Saved.Title);
        Assert.IsFalse(section.HasPendingInput(), "No kept the pending input.");
        Assert.IsFalse(page.Frame.HasUnsavedWork, "No kept the unsaved work.");
        Assert.IsFalse(page.Frame.IsLoaded, "The page still shows the record dropped.");
        Assert.IsFalse(page.Frame.ShowsSaveBar);
        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "A page left after No asked again.");
        Assert.HasCount(1, page.Questions.Questions);

        // Opened again, the record is read afresh: the edits are gone.
        Assert.IsTrue(page.Frame.Open(page.Saved.Id));
        Assert.AreEqual("A Study of Tests", page.Frame.Copy.Working.Title, "The dropped edit came back.");
        Assert.IsFalse(page.Frame.HasUnsavedWork);
    }

    // F-15
    [TestMethod]
    public async Task CancelStays()
    {
        var section = new StandInSection();
        Page page = Page.Open(Paper(), section);
        page.Title.Text = Edited;
        section.TypedTag = "meth";
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "Cancel went on.");

        AssertStayedWithTheEdit(page);
        Assert.AreEqual("meth", section.TypedTag, "Cancel dropped the pending input.");
    }

    // F-16
    [TestMethod]
    public async Task TheBackupKindCarriesItsHint()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Backup));

        Assert.AreEqual("Choose No to back up the last saved version.", page.Questions.Questions.Single().Hint);
    }

    // A backup's No goes on to back up the last saved version, and the page
    // is not left, so it stays as it was, the unsaved edit and pending input
    // included (Form1.vb:4134-4136, Form1.ManuscriptPage.vb:1287-1288).
    [TestMethod]
    public async Task BackupNoGoesOnAndKeepsTheEdits()
    {
        var section = new StandInSection();
        Page page = Page.Open(Paper(), section);
        page.Title.Text = Edited;
        section.TypedTag = "meth";
        page.Questions.Answers.Enqueue(SaveChoice.No);

        Assert.IsTrue(await page.Frame.ConfirmLeaveAsync(LeaveKind.Backup), "No to a backup stayed.");

        Assert.AreEqual(0, page.Store.Writes, "No to a backup wrote.");
        Assert.AreEqual("A Study of Tests", page.Saved.Title);
        AssertStayedWithTheEdit(page);
        Assert.AreEqual("meth", section.TypedTag, "No to a backup dropped the pending input.");
    }

    // F-17 (D1, the maintainer's answer to question 2): after a failed save
    // the edits are still unsaved here, so leaving asks. It replaces today's
    // TheFailedSaveHintShowsOnTheNextManuscriptToo, where the failed edits
    // count as saved and the page is left unasked.
    [TestMethod]
    public async Task AfterAFailedSaveLeavingAsks()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Store.Results.Enqueue(ManuscriptSaveResult.Failed(DiskFull, authorLibraryWritten: false));
        Assert.IsFalse(await page.Frame.SaveAsync());
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "The page was left unasked after a failed save.");

        Assert.HasCount(1, page.Questions.Questions);
        AssertStayedWithTheEdit(page);
    }

    // F-18
    [TestMethod]
    public async Task ASecondLeaveWhileTheQuestionShowsIsRefused()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        var answer = new TaskCompletionSource<SaveChoice>();
        page.Questions.Held = answer;

        Task<bool> first = page.Frame.ConfirmLeaveAsync(LeaveKind.Leave);
        Assert.IsFalse(first.IsCompleted, "The first leave did not wait for its answer.");

        Task<bool> second = page.Frame.ConfirmLeaveAsync(LeaveKind.Leave);
        Assert.IsTrue(second.IsCompleted, "A second leave waited while the question showed.");
        Assert.IsFalse(await second, "A second leave while the question showed went on.");
        Assert.HasCount(1, page.Questions.Questions, "A second question was asked while the first showed.");

        answer.SetResult(SaveChoice.No);
        Assert.IsTrue(await first, "The first leave's No did not go on.");
    }

    // While the page's own save writes, the shell refuses to leave (2.5,
    // session step 1), and the guard stays too, asking nothing; Abandon
    // leaves the frozen copy alone.
    [TestMethod]
    public async Task ALeaveWhileASaveWritesStaysAndAsksNothing()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        page.Store.HoldNextSave = true;
        Task<bool> save = page.Frame.SaveAsync();

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "The page was left while its save wrote.");
        page.Frame.Abandon();

        Assert.IsEmpty(page.Questions.Questions, "The question was asked while the save wrote.");
        Assert.IsTrue(page.Frame.IsLoaded, "Abandon dropped the record while its save wrote.");
        page.Store.Release();
        Assert.IsTrue(await save);
        Assert.AreEqual(Edited, page.Saved.Title);
    }

    // A save started while the question shows (Ctrl+S reaches the page,
    // whose owner a headless window does not disable) is still writing when
    // the answer comes: No stays, because the page is not left while its
    // save writes (2.5, step 1).
    [TestMethod]
    public async Task NoWhileASaveStartedDuringTheQuestionWritesStays()
    {
        Page page = Page.Open(Paper());
        page.Title.Text = Edited;
        var answer = new TaskCompletionSource<SaveChoice>();
        page.Questions.Held = answer;
        Task<bool> leave = page.Frame.ConfirmLeaveAsync(LeaveKind.Leave);
        page.Store.HoldNextSave = true;
        Task<bool> save = page.Frame.SaveAsync();

        answer.SetResult(SaveChoice.No);

        Assert.IsFalse(await leave, "No went on while a save wrote.");
        Assert.IsTrue(page.Frame.IsLoaded, "No dropped the record while its save wrote.");
        page.Store.Release();
        Assert.IsTrue(await save);
        Assert.AreEqual(Edited, page.Saved.Title);
        Assert.IsTrue(page.Frame.IsLoaded);
    }

    // F-21 (Form1.ManuscriptPage.vb:106-119): the navigator shows the same
    // manuscript at another section with no leave guard, and the frame keeps
    // the record it holds.
    [TestMethod]
    public async Task OpeningTheSameManuscriptAtAWaypointKeepsUnsavedChanges()
    {
        var section = new StandInSection();
        Navigation shell = Navigation.Over(section, Paper());
        Guid id = shell.Page.Saved.Id;
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, id)));
        shell.Page.Title.Text = Edited;
        section.TypedTag = "meth";
        int token = shell.Page.Frame.Copy.Token;

        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, id, "Route")));
        Assert.IsTrue(shell.Page.Frame.Open(id));

        Assert.AreEqual("Route", shell.Navigator.Current!.Section);
        Assert.IsEmpty(shell.Page.Questions.Questions, "The same manuscript asked the question.");
        Assert.AreEqual(token, shell.Page.Frame.Copy.Token, "The record was read again.");
        Assert.AreEqual(Edited, shell.Page.Frame.Copy.Working.Title, "The unsaved edit was lost.");
        Assert.AreEqual("meth", section.TypedTag, "The pending input was lost.");
        Assert.IsTrue(shell.Page.Frame.ShowsSaveBar);
    }

    // The call-site table's row for another manuscript: the navigator asks
    // the page shown, and the frame asks the question; Cancel keeps the
    // manuscript and its edits, No opens the other one.
    [TestMethod]
    public async Task OpeningAnotherManuscriptAsks()
    {
        Manuscript other = Paper();
        other.Title = "Another Study of Tests";
        Navigation shell = Navigation.Over(new StandInSection(), Paper(), other);
        Guid id = shell.Page.Saved.Id;
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, id)));
        shell.Page.Title.Text = Edited;
        shell.Page.Questions.Answers.Enqueue(SaveChoice.Cancel);

        Assert.IsFalse(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, other.Id)), "Another manuscript opened after Cancel.");
        Assert.AreEqual(id, shell.Navigator.Current!.ManuscriptId);
        Assert.AreEqual(Edited, shell.Page.Frame.Copy.Working.Title, "Cancel lost the edit.");

        shell.Page.Questions.Answers.Enqueue(SaveChoice.No);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, other.Id)), "No did not open the other manuscript.");
        Assert.AreEqual(other.Id, shell.Navigator.Current!.ManuscriptId);
        Assert.AreEqual("Another Study of Tests", shell.Page.Frame.Copy.Working.Title, "The frame does not show the other manuscript.");
        Assert.IsFalse(shell.Page.Frame.HasUnsavedWork, "The dropped edit followed to the other manuscript.");
        Assert.AreEqual(new SaveQuestion("A Study of Tests", "Choose No to discard them."), shell.Page.Questions.Questions[^1]);
        Assert.AreEqual(0, shell.Page.Store.Writes);
    }

    // F-22: a section that missed telling the frame about its pending input
    // leaves the bar behind, but the guard reads the sections again.
    [TestMethod]
    public async Task TheGuardRecomputesUnsavedWhenAsked()
    {
        var section = new StandInSection { Quiet = true };
        Page page = Page.Open(Paper(), section);
        section.TypedTag = "meth";
        Assert.IsFalse(page.Frame.ShowsSaveBar, "The test's section told the frame after all.");

        Assert.IsTrue(page.Frame.HasUnsavedWork, "The guard took the bar's state.");
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);
        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "A missed bar refresh skipped the question.");
        Assert.HasCount(1, page.Questions.Questions);
    }

    // F-28 (critique M4)
    [TestMethod]
    public async Task AHalfTypedTagMakesLeavingAsk()
    {
        var section = new StandInSection();
        Page page = Page.Open(Paper(), section);
        section.TypedTag = "meth";
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "A half-typed tag was left unasked.");

        Assert.HasCount(1, page.Questions.Questions);
        Assert.AreEqual("meth", section.TypedTag);
    }

    // F-29
    [TestMethod]
    public async Task AHalfFilledLinkRowMakesLeavingAsk()
    {
        var section = new StandInSection();
        Page page = Page.Open(Paper(), section);
        section.IncompleteRow = true;
        page.Questions.Answers.Enqueue(SaveChoice.Cancel);

        Assert.IsFalse(await page.Frame.ConfirmLeaveAsync(LeaveKind.Leave), "A half-filled link row was left unasked.");

        Assert.HasCount(1, page.Questions.Questions);
        Assert.IsTrue(section.IncompleteRow);
    }

    [TestMethod]
    public void PendingInputShowsTheBar()
    {
        var section = new StandInSection();
        Page page = Page.Open(Paper(), section);

        section.TypedTag = "meth";
        Assert.IsTrue(page.Frame.ShowsSaveBar, "A half-typed tag does not show the bar.");
        section.TypedTag = string.Empty;
        Assert.IsFalse(page.Frame.ShowsSaveBar, "The bar stayed after the typed tag was removed.");
        section.IncompleteRow = true;
        Assert.IsTrue(page.Frame.ShowsSaveBar, "A half-filled row does not show the bar.");
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.Frame.SaveBarHint);
    }

    // The question's outcomes that keep the edit: nothing written, the edit
    // and the bar still there.
    private static void AssertStayedWithTheEdit(Page page)
    {
        Assert.AreEqual(Edited, page.Frame.Copy.Working.Title, "The edit was lost.");
        Assert.IsTrue(page.Frame.HasUnsavedWork);
        Assert.IsTrue(page.Frame.ShowsSaveBar);
        Assert.IsTrue(page.Frame.IsLoaded);
    }

    private static Manuscript Paper() => new()
    {
        Title = "A Study of Tests",
        CurrentStage = PaperStage.Draft,
        StageEnteredDate = new DateTime(2026, 3, 2),
        TargetJournal = "Journal of Tests",
    };

    // A frame over the store in memory, the session's first record, a title
    // box over the working copy, and the person's scripted answers.
    private sealed class Page
    {
        private Page(FakeManuscriptStore store, StandInSection[] sections)
        {
            Store = store;
            Saved = store.Manuscripts[0];
            Frame = new ManuscriptEditorViewModel(store, Notices, Questions, new ManualDebouncer(), sections);
            Title = new TypedText(Frame.Copy, TypedField.Title);
        }

        public FakeManuscriptStore Store { get; }

        // The session's own record, which only a save that succeeded changes.
        public Manuscript Saved { get; }

        public NoticeLog Notices { get; } = new();

        public ScriptedInteractions Questions { get; } = new();

        public ManuscriptEditorViewModel Frame { get; }

        public TypedText Title { get; }

        public static Page Open(Manuscript saved, params StandInSection[] sections)
        {
            Page page = Over(sections, saved);
            Assert.IsTrue(page.Frame.Open(saved.Id), "The page did not open its record.");
            return page;
        }

        public static Page Over(StandInSection[] sections, params Manuscript[] manuscripts) =>
            new(new FakeManuscriptStore(manuscripts), sections);
    }

    // The shell's navigator over the catalog's pages, with the manuscript page
    // a stand-in that hands the navigator's calls to the frame: Shown opens
    // the manuscript asked for, and the leave guard is the frame's question.
    // Every other page is a fake that never refuses.
    private sealed class Navigation
    {
        private Navigation(Page page, Manuscript[] manuscripts)
        {
            Page = page;
            var manuscriptPage = new GuardedManuscriptPage(page.Frame);
            var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row =>
                row with { Make = _ => row.Key == PageKey.Manuscript ? manuscriptPage : new FakePage(row.Key) }));
            Navigator = new Navigator(catalog, new MemorySession(manuscripts, Papers.Today), new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        }

        public Page Page { get; }

        public Navigator Navigator { get; }

        public static Navigation Over(StandInSection section, params Manuscript[] manuscripts) =>
            new(Page.Over([section], manuscripts), manuscripts);
    }

    private sealed class GuardedManuscriptPage(ManuscriptEditorViewModel frame) : IPage
    {
        public string Title => "Manuscript";

        public void Shown(PageRequest request) => frame.Open(request.ManuscriptId);

        public ValueTask<bool> CanLeaveAsync() => new(frame.ConfirmLeaveAsync(LeaveKind.Leave));
    }
}
