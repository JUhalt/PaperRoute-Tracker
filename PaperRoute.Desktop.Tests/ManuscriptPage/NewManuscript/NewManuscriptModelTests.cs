using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;

// #425 (build 10): the manuscript page in its new state, with no window,
// over the shell's own navigator and manuscript page and the store in memory
// (NewPageSession). Today's Add Manuscript dialog (AddManuscriptForm.vb) and
// its add flow (Form1.vb:3627-3700): Add opens an empty page, Save creates
// the record on the Pipeline and says 'Added "<title>".', Discard and No on
// leaving write nothing, the question names "this manuscript", and Back and
// Forward skip a new page that was abandoned.
[TestClass]
public sealed class NewManuscriptModelTests : StorageCheckedTests
{
    private static readonly DateTimeOffset Instant = new(2031, 7, 4, 9, 15, 0, TimeSpan.Zero);

    // Add opens the page empty: no title or journal, Draft, the Pipeline,
    // nothing unsaved, no saved header (the record is not in the library).
    [TestMethod]
    public async Task AddOpensAnEmptyNewPage()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);

        ManuscriptEditorViewModel page = await shell.Add();

        Assert.IsTrue(page.IsNewManuscript, "The page is not in its new state.");
        Assert.IsTrue(page.Copy.IsNew);
        Assert.AreEqual(PageKey.Manuscript, shell.Navigator.Current?.Page);
        Assert.IsTrue(shell.Navigator.Current?.IsNew, "The request is not a new manuscript's.");
        Assert.AreEqual(string.Empty, page.Copy.Working.Title);
        Assert.AreEqual(string.Empty, page.Copy.Working.TargetJournal);
        Assert.AreEqual(PaperStage.Draft, page.Copy.Working.CurrentStage);
        Assert.AreEqual(ManuscriptLocation.Pipeline, page.Copy.Working.Location);
        Assert.IsFalse(page.HasUnsavedWork, "An untouched new page has unsaved work.");
        Assert.IsFalse(page.ShowsSaveBar);
        Assert.IsFalse(page.ShowsHeader, "A record not yet saved shows the saved header.");
        Assert.AreEqual(string.Empty, page.LoadProblem);
        Assert.IsTrue(shell.Overview.IsNewManuscript);
        Assert.IsFalse(shell.Overview.ShowsCurrentStage, "The Current stage row shows on a new page.");
        Assert.HasCount(1, session.Manuscripts, "Opening a new page added a record.");
    }

    // An untouched new page is left with no question and leaves nothing.
    [TestMethod]
    public async Task AnUntouchedNewPageIsLeftWithoutAQuestion()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        await shell.Add();

        await shell.Go(PageKey.Settings);

        Assert.IsEmpty(shell.Questions.Questions, "Leaving an untouched new page asked the save question.");
        Assert.AreEqual(0, session.Store.Writes, "Leaving an untouched new page wrote.");
        Assert.HasCount(1, session.Manuscripts);
    }

    // Save creates the record (AddManuscriptForm.vb:420-475): the title and
    // journal trimmed, the stage chosen, the Pipeline, entered now, one
    // created event at that stage; the store adds it after the last record,
    // and the notice says 'Added "<title>".' (Form1.vb:3668-3690). The page
    // then shows the saved record, no longer new, and a second save is an
    // ordinary one.
    [TestMethod]
    public async Task SaveCreatesTheRecordOnThePipeline()
    {
        using var clock = new FixedClock(Instant);
        Manuscript existing = Papers.Paper("A Study Already Saved");
        var session = new NewPageSession(existing);
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        Guid id = page.Copy.Working.Id;

        shell.Overview.TitleText.Text = "  A Study Begun on the New Page ";
        shell.Overview.NewTargetJournal.Text = " Journal of New Work ";
        Assert.IsTrue(page.ShowsSaveBar, "The bar does not show after a title is typed.");
        Assert.IsTrue(await page.SaveAsync(), "The new manuscript's save did not go through.");

        Assert.HasCount(2, session.Manuscripts, "The save did not add one record.");
        Manuscript created = session.Manuscripts[1];
        Assert.AreEqual(id, created.Id);
        Assert.AreEqual("A Study Begun on the New Page", created.Title);
        Assert.AreEqual("Journal of New Work", created.TargetJournal);
        Assert.AreEqual(PaperStage.Draft, created.CurrentStage);
        Assert.AreEqual(ManuscriptLocation.Pipeline, created.Location);
        Assert.AreEqual(clock.Local, created.StageEnteredDate);
        Assert.HasCount(1, created.History, "A new manuscript has one history event.");
        Assert.AreEqual("Manuscript added to PaperRoute.", created.History[0].Note);
        Assert.AreEqual(PaperStage.Draft, created.History[0].Stage);
        Assert.AreEqual(clock.Local, created.History[0].EventDate);
        Assert.IsNotNull(created.History[0].RecordedAtUtc, "The created event is not stamped as created.");
        Assert.AreEqual("Added \"A Study Begun on the New Page\".", shell.Notices.Notices[^1]);

        Assert.IsFalse(page.IsNewManuscript, "The page is still new after its save.");
        Assert.IsTrue(page.ShowsHeader, "The saved header does not show the new record.");
        Assert.AreEqual("A Study Begun on the New Page", page.HeaderTitle);
        Assert.IsFalse(page.HasUnsavedWork);
        Assert.IsTrue(shell.Overview.ShowsCurrentStage, "The Current stage row is not back after the save.");

        shell.Overview.TitleText.Text = "A Study Renamed After Its First Save";
        Assert.IsTrue(await page.SaveAsync());
        Assert.HasCount(2, session.Manuscripts, "A second save added another record.");
        Assert.HasCount(1, created.History, "A second save added a created event again.");
        Assert.AreEqual("A Study Renamed After Its First Save", created.Title);
        Assert.StartsWith("Saved locally - ", shell.Notices.Notices[^1], "A second save is not an ordinary save.");
    }

    // The notice carries the save's warning after it, as ReportSavedAction does.
    [TestMethod]
    public void TheAddedNoticeCarriesTheSavesWarning()
    {
        Assert.AreEqual("Added \"A Study\".", ManuscriptEditorViewModel.AddedNotice(" A Study ", null));
        Assert.AreEqual("Added \"A Study\". The backup could not be written.", ManuscriptEditorViewModel.AddedNotice("A Study", "The backup could not be written."));
    }

    // A save with no title stops on it, in today's words, and writes nothing
    // (AddManuscriptForm.vb:422-431).
    [TestMethod]
    public async Task SaveWithoutATitleSaysSoAndWritesNothing()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        shell.Overview.NewTargetJournal.Text = "Journal of New Work";

        Assert.IsFalse(await page.SaveAsync(), "A new manuscript with no title was saved.");

        Assert.AreEqual("Please enter a manuscript title.", shell.Overview.TitleProblem);
        Assert.AreEqual(0, session.Store.Saves);
        Assert.IsEmpty(session.Manuscripts);
        Assert.IsTrue(page.IsNewManuscript);
    }

    // The starting stage: Idea or Draft only, Draft first chosen
    // (AddManuscriptForm.vb:120-131). It is the record's own stage, so the
    // save adds the created event at it and no "Stage changed" event.
    [TestMethod]
    public async Task TheStartingStageIsIdeaOrDraftOnly()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        OverviewSection overview = shell.Overview;

        CollectionAssert.AreEqual(new[] { PaperStage.Idea, PaperStage.Draft }, overview.StartingStages.Select(choice => choice.Stage).ToArray());
        CollectionAssert.AreEqual(new[] { "Idea", "Draft" }, overview.StartingStages.Select(choice => choice.Name).ToArray());
        Assert.AreEqual(PaperStage.Draft, overview.SelectedStartingStage?.Stage);

        overview.SelectedStartingStage = new StageChoice(PaperStage.Accepted, "Accepted");
        Assert.AreEqual(PaperStage.Draft, page.Copy.Working.CurrentStage, "A stage other than Idea or Draft was taken.");

        overview.SelectedStartingStage = overview.StartingStages[0];
        Assert.AreEqual(PaperStage.Idea, page.Copy.Working.CurrentStage);
        Assert.IsNull(page.Copy.HeldStage, "The starting stage was held, as a saved record's stage is.");
        overview.TitleText.Text = "An Idea";
        Assert.IsTrue(await page.SaveAsync());

        Manuscript created = session.Manuscripts.Single();
        Assert.AreEqual(PaperStage.Idea, created.CurrentStage);
        Assert.AreEqual(PaperStage.Idea, created.History.Single().Stage);
        Assert.IsFalse(created.History.Any(item => item.Note.StartsWith("Stage changed", StringComparison.Ordinal)), "The save added a stage change.");
    }

    // The first deadline (AddManuscriptForm.vb:313-345, 459-472): off at
    // first, its label and date on only while Remind me is checked, the date
    // two weeks ahead; saved as an ordinary reminder, its title the label or
    // "First deadline", due on the date. Unchecked, nothing is saved.
    [TestMethod]
    public async Task TheFirstDeadlineIsSavedAsAnOrdinaryReminder()
    {
        using var clock = new FixedClock(Instant);
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        OverviewSection overview = shell.Overview;

        Assert.IsFalse(overview.RemindMe);
        Assert.IsFalse(overview.CanEditDeadline, "The label and date are on while Remind me is not checked.");
        Assert.AreEqual(clock.Local.Date.AddDays(14), overview.DeadlineDate);
        Assert.AreEqual(string.Empty, overview.DeadlineText);

        overview.DeadlineText = "Typed while off";
        Assert.IsFalse(page.HasUnsavedWork, "A label typed while Remind me is off is unsaved.");

        overview.RemindMe = true;
        Assert.IsTrue(overview.CanEditDeadline);
        ManuscriptReminder held = page.Copy.Working.Reminders.Single();
        Assert.AreEqual("Typed while off", held.Title);

        overview.DeadlineText = "   ";
        Assert.AreEqual("First deadline", page.Copy.Working.Reminders.Single().Title, "A blank label is not \"First deadline\".");
        overview.DeadlineText = " Send draft to coauthors ";
        overview.DeadlineDate = new DateTime(2026, 10, 10, 15, 30, 0);
        overview.DeadlineDate = null;
        Assert.AreEqual(new DateTime(2026, 10, 10), overview.DeadlineDate, "A cleared date did not take back the one before.");
        overview.TitleText.Text = "A Study With a Deadline";
        Assert.IsTrue(await page.SaveAsync());

        ManuscriptReminder saved = session.Manuscripts.Single().Reminders.Single();
        Assert.AreEqual("Send draft to coauthors", saved.Title);
        Assert.AreEqual(new DateTime(2026, 10, 10), saved.DueDate);
        Assert.IsFalse(saved.IsCompleted);
    }

    [TestMethod]
    public async Task AnUncheckedFirstDeadlineSavesNoReminder()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        OverviewSection overview = shell.Overview;
        overview.RemindMe = true;
        overview.DeadlineText = "Send draft to coauthors";
        overview.RemindMe = false;
        Assert.IsEmpty(page.Copy.Working.Reminders);
        Assert.AreEqual("Send draft to coauthors", overview.DeadlineText, "Unchecking cleared the label, which today's box keeps.");
        overview.TitleText.Text = "A Study With No Deadline";

        Assert.IsTrue(await page.SaveAsync());

        Assert.IsEmpty(session.Manuscripts.Single().Reminders);
    }

    // A first deadline typed as something that is no date stops Save, so the
    // bar asks for the date instead of promising to keep it; a date typed
    // over it, or no reminder, gives the promise back, and Save keeps it.
    [TestMethod]
    public async Task TheBarAsksForADateItCannotRead()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        OverviewSection overview = shell.Overview;
        overview.TitleText.Text = "A Study With a Deadline";
        overview.RemindMe = true;
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.SaveBarHint);

        overview.DeadlineDateTyped.Type("after the holidays");

        Assert.IsTrue(page.ShowsSaveBar);
        Assert.AreEqual(ManuscriptEditorViewModel.RefusedDateHint, page.SaveBarHint, "The bar promises to keep a date Save stops at.");
        Assert.IsFalse(await page.SaveAsync(), "Save kept a date that is none.");
        Assert.AreEqual(0, session.Store.Writes);
        Assert.AreEqual(ManuscriptEditorViewModel.RefusedDateHint, page.SaveBarHint);

        overview.RemindMe = false;
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.SaveBarHint, "With no reminder there is no date to correct.");
        overview.RemindMe = true;
        Assert.AreEqual(ManuscriptEditorViewModel.RefusedDateHint, page.SaveBarHint);

        overview.DeadlineDateTyped.Type("10/12/2026");
        Assert.AreEqual(ManuscriptEditorViewModel.EditedHint, page.SaveBarHint, "The bar still asks for a date that is there.");
        Assert.IsTrue(await page.SaveAsync());
        Assert.AreEqual(1, session.Store.Writes);
    }

    // Discard returns to an empty new page and writes nothing.
    [TestMethod]
    public async Task DiscardLeavesAnEmptyNewPageAndWritesNothing()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        Guid id = page.Copy.Working.Id;
        shell.Overview.TitleText.Text = "A Study to Throw Away";
        shell.Overview.SelectedStartingStage = shell.Overview.StartingStages[0];
        shell.Overview.RemindMe = true;
        shell.Overview.DeadlineText = "Send draft to coauthors";

        Assert.IsTrue(page.DiscardCommand.CanExecute(null));
        page.DiscardCommand.Execute(null);

        Assert.IsTrue(page.IsNewManuscript, "Discard left the new state.");
        Assert.AreEqual(id, page.Copy.Working.Id);
        Assert.AreEqual(string.Empty, page.Copy.Working.Title);
        Assert.AreEqual(string.Empty, shell.Overview.TitleText.Text);
        Assert.AreEqual(PaperStage.Draft, page.Copy.Working.CurrentStage);
        Assert.IsEmpty(page.Copy.Working.Reminders);
        Assert.IsFalse(shell.Overview.RemindMe);
        Assert.AreEqual(string.Empty, shell.Overview.DeadlineText);
        Assert.IsFalse(page.HasUnsavedWork);
        Assert.AreEqual(0, session.Store.Writes, "Discard wrote.");
        Assert.IsEmpty(session.Manuscripts);
        Assert.AreEqual("Unsaved changes discarded.", shell.Notices.Notices[^1]);
    }

    // No on leaving drops the new page and writes nothing; the question names
    // "this manuscript" (Form1.ManuscriptPage.vb:1269) with today's hint.
    [TestMethod]
    public async Task NoOnLeavingWritesNothingAndTheQuestionNamesThisManuscript()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        shell.Overview.TitleText.Text = "A Study Never Saved";
        shell.Questions.Answers.Enqueue(SaveChoice.No);

        await shell.Go(PageKey.Settings);

        Assert.AreEqual(new SaveQuestion("this manuscript", "Choose No to discard them."), shell.Questions.Questions.Single());
        Assert.AreEqual(0, session.Store.Writes, "No on leaving wrote.");
        Assert.HasCount(1, session.Manuscripts);
        Assert.IsFalse(page.IsLoaded, "The new page was kept after No.");
    }

    // Yes on leaving saves the new manuscript first, then leaves.
    [TestMethod]
    public async Task YesOnLeavingCreatesTheRecordAndLeaves()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        await shell.Add();
        shell.Overview.TitleText.Text = "A Study Saved on Leaving";
        shell.Questions.Answers.Enqueue(SaveChoice.Yes);

        await shell.Go(PageKey.Settings);

        Assert.AreEqual(PageKey.Settings, shell.Navigator.Current?.Page);
        Assert.AreEqual("A Study Saved on Leaving", session.Manuscripts.Single().Title);
        Assert.AreEqual("Added \"A Study Saved on Leaving\".", shell.Notices.Notices[^1]);
    }

    // Cancel stays, and with no window to ask in the question answers Cancel
    // (the frame's NoWindow): the page stays with its work, nothing written.
    [TestMethod]
    public async Task CancelFromADialogOfNoWindowKeepsTheNewPage()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        await shell.Board.AddManuscriptCommand.ExecuteAsync(null);
        ManuscriptEditorViewModel page = shell.Page;
        shell.Overview.TitleText.Text = "A Study Kept on the Page";

        Assert.IsFalse(await shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)), "The page was left with a question no window could ask.");

        Assert.AreEqual(PageKey.Manuscript, shell.Navigator.Current?.Page);
        Assert.IsTrue(page.IsNewManuscript);
        Assert.AreEqual("A Study Kept on the Page", page.Copy.Working.Title);
        Assert.AreEqual(0, session.Store.Writes);
    }

    // Back and Forward skip a new page that was abandoned, untouched or after
    // No: the library never held its id.
    [TestMethod]
    public async Task BackAndForwardSkipAnAbandonedNewPage()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        await shell.Add();
        await shell.Go(PageKey.Settings);
        await shell.Add();
        shell.Overview.TitleText.Text = "A Study Never Saved";
        shell.Questions.Answers.Enqueue(SaveChoice.No);
        await shell.Go(PageKey.Library);
        Assert.HasCount(4, shell.Navigator.BackHistory, "The history does not hold the two new pages.");

        Assert.IsTrue(await shell.Navigator.GoBackAsync());
        Assert.AreEqual(PageKey.Settings, shell.Navigator.Current?.Page, "Back showed the abandoned new page.");
        Assert.IsTrue(await shell.Navigator.GoBackAsync());
        Assert.AreEqual(PageKey.Board, shell.Navigator.Current?.Page, "Back showed the abandoned new page.");
        Assert.IsFalse(await shell.Navigator.GoBackAsync(), "Back found somewhere to go before the Board.");

        Assert.IsTrue(await shell.Navigator.GoForwardAsync());
        Assert.AreEqual(PageKey.Settings, shell.Navigator.Current?.Page, "Forward showed the abandoned new page.");
        Assert.IsTrue(await shell.Navigator.GoForwardAsync());
        Assert.AreEqual(PageKey.Library, shell.Navigator.Current?.Page, "Forward showed the abandoned new page.");
        Assert.AreEqual(0, session.Store.Writes);
    }

    // A new page that was saved stays in the history and opens as the saved
    // record, no longer new.
    [TestMethod]
    public async Task BackReturnsToASavedNewManuscriptAsItsRecord()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        shell.Overview.TitleText.Text = "A Study Saved Once";
        Assert.IsTrue(await page.SaveAsync());
        await shell.Go(PageKey.Settings);

        Assert.IsTrue(await shell.Navigator.GoBackAsync());

        Assert.AreEqual(PageKey.Manuscript, shell.Navigator.Current?.Page, "Back skipped the saved manuscript.");
        Assert.IsFalse(shell.Page.IsNewManuscript, "The saved manuscript opened as a new one.");
        Assert.AreEqual("A Study Saved Once", shell.Page.HeaderTitle);
        Assert.AreEqual("A Study Saved Once", shell.Page.Copy.Working.Title);
    }

    // Add follows the read-only rule (LibraryWrites): off on a library that
    // cannot be saved, saying why, and pressing it does nothing.
    [TestMethod]
    public async Task AddIsOffOnAReadOnlyLibraryAndSaysWhy()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        Assert.IsNull(shell.Board.AddManuscriptHelp, "Add says why it is off while it is on.");

        session.Kind = LibraryKind.Snapshot;
        session.Store.CanSave = false;
        Assert.IsFalse(shell.Board.CanAddManuscript);
        Assert.IsFalse(shell.Board.AddManuscriptCommand.CanExecute(null));
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, shell.Board.AddManuscriptHelp);

        // Any kind that cannot be saved says the one read-only line (a
        // person's own library said a look-only line until 1.1.0-preview.1).
        session.Kind = LibraryKind.Own;
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, shell.Board.AddManuscriptHelp);

        await shell.Board.AddManuscriptCommand.ExecuteAsync(null);
        Assert.AreEqual(PageKey.Board, shell.Navigator.Current?.Page, "Add opened a page on a read-only library.");
    }

    // While library work runs Add is off and says so; it is told when the
    // work ends (the Board's WriteStateChanged).
    [TestMethod]
    public async Task AddIsOffWhileLibraryWorkRuns()
    {
        var session = new NewPageSession();
        NewPageShell shell = await NewPageShell.Start(session);
        int told = 0;
        shell.Board.AddManuscriptCommand.CanExecuteChanged += (_, _) => told++;

        session.Store.SetBusy(true);
        Assert.IsFalse(shell.Board.AddManuscriptCommand.CanExecute(null));
        Assert.AreEqual(LibrarySaveReport.SavingText, shell.Board.AddManuscriptHelp);
        await shell.Board.AddManuscriptCommand.ExecuteAsync(null);
        Assert.AreEqual(PageKey.Board, shell.Navigator.Current?.Page, "Add opened a page while library work ran.");

        session.Store.SetBusy(false);
        Assert.IsTrue(shell.Board.AddManuscriptCommand.CanExecute(null));
        Assert.IsGreaterThanOrEqualTo(2, told, "Add was not told when the work began and ended.");
    }

    // A new page asked for on a library that cannot be saved (Add is off
    // there; only a direct request reaches it) shows the read-only line and
    // no fields.
    [TestMethod]
    public void ANewPageOnALibraryThatCannotSaveShowsWhy()
    {
        var store = new FakeManuscriptStore([]) { CanSave = false };
        var frame = new ManuscriptEditorViewModel(store, new Shell.NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), []);

        Assert.IsFalse(frame.OpenNew(Guid.NewGuid()));

        Assert.IsFalse(frame.IsLoaded);
        Assert.IsFalse(frame.IsNewManuscript);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, frame.LoadProblem);
    }

    // As today's Add still works when the author library cannot be read
    // (Form1.vb:3634-3641), the new page opens over an empty one.
    [TestMethod]
    public async Task AnUnreadableAuthorFileStillOpensTheNewPage()
    {
        var session = new NewPageSession();
        session.Store.ReadFailure = new InvalidDataException("The author library file is damaged.");
        NewPageShell shell = await NewPageShell.Start(session);

        ManuscriptEditorViewModel page = await shell.Add();

        Assert.IsTrue(page.IsNewManuscript);
        Assert.AreEqual(string.Empty, page.LoadProblem);
        Assert.IsEmpty(page.Copy.Library.Authors);
    }

    // A new page asked for while library work runs (only a direct Shown can,
    // as the navigator refuses every move then) waits, and opens once the
    // work has ended.
    [TestMethod]
    public async Task ANewPageAskedForWhileLibraryWorkRunsOpensWhenItEnds()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = ManuscriptEditorViewModel.ForShell(shell.Navigator.Services);
        session.Store.SetBusy(true);
        PageRequest request = PageRequest.NewManuscript();

        page.Shown(request);
        Assert.IsFalse(page.IsLoaded, "The new page opened while library work ran.");

        session.Store.SetBusy(false);
        Assert.IsTrue(page.IsNewManuscript, "The new page did not open once the work ended.");
        Assert.AreEqual(request.ManuscriptId, page.Copy.Working.Id);
    }

    // The working copy's new state: StartNew, IsNew, StampNew and Adopt.
    [TestMethod]
    public void TheWorkingCopyStartsNewAndAdoptsTheSavedRecord()
    {
        using var clock = new FixedClock(Instant);
        var copy = new WorkingCopy();
        Assert.IsFalse(copy.IsNew, "A working copy of nothing is new.");
        var id = Guid.NewGuid();

        copy.StartNew(id, new AuthorLibraryData());
        Assert.IsTrue(copy.IsNew);
        Assert.IsNull(copy.Original);
        Assert.AreEqual(id, copy.Working.Id);
        Assert.IsFalse(copy.HasUnsavedChanges());

        copy.Edit(working => working.Title = "A Study");
        SaveAttempt attempt = copy.BuildCandidate(CoreClock.Now);
        Assert.IsTrue(attempt.IsReady);
        WorkingCopy.StampNew(attempt.Candidate, clock.Local);
        Assert.AreEqual(WorkingCopy.AddedNote, attempt.Candidate.History.Single().Note);
        Assert.AreEqual(clock.Local, attempt.Candidate.StageEnteredDate);

        copy.Adopt(new Manuscript { Id = Guid.NewGuid() });
        Assert.IsTrue(copy.IsNew, "Another record was adopted.");
        var stored = new Manuscript { Id = id, Title = "A Study" };
        copy.Adopt(stored);
        Assert.IsFalse(copy.IsNew);
        Assert.AreSame(stored, copy.Original);

        copy.Load(Papers.Paper("Another Study"), new AuthorLibraryData());
        Assert.IsFalse(copy.IsNew, "A loaded record is new.");
        using (copy.Freeze())
        {
            Assert.ThrowsExactly<InvalidOperationException>(() => copy.StartNew(Guid.NewGuid(), new AuthorLibraryData()));
        }
    }

    // A save that fails adds nothing and keeps the new page with its work
    // (D1); the next Save creates the record once, with one created event.
    [TestMethod]
    public async Task AFailedSaveKeepsTheNewPageAndItsWork()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();
        shell.Overview.TitleText.Text = "A Study Saved at the Second Try";
        shell.Overview.RemindMe = true;
        session.Store.Results.Enqueue(ManuscriptSaveResult.Failed("There is not enough space on the disk.", authorLibraryWritten: false));

        Assert.IsFalse(await page.SaveAsync(), "A failed save reported success.");

        Assert.HasCount(1, session.Manuscripts, "A failed save added the record.");
        Assert.IsTrue(page.IsNewManuscript, "A failed save left the new state.");
        Assert.IsTrue(page.HasUnsavedWork, "A failed save dropped the new page's work.");
        Assert.IsTrue(page.ShowsSaveBar);
        Assert.AreEqual("A Study Saved at the Second Try", page.Copy.Working.Title);
        Assert.HasCount(1, page.Copy.Working.Reminders, "A failed save dropped the first deadline.");
        Assert.IsEmpty(page.Copy.Working.History, "A failed save left the created event in the working copy.");
        Assert.AreEqual(LibrarySaveReport.CouldNotSave("There is not enough space on the disk."), shell.Notices.Notices[^1]);

        Assert.IsTrue(await page.SaveAsync(), "The second save did not go through.");

        Assert.HasCount(2, session.Manuscripts);
        Manuscript created = session.Manuscripts[1];
        Assert.AreEqual("A Study Saved at the Second Try", created.Title);
        Assert.HasCount(1, created.History, "The retry added the created event twice.");
        Assert.HasCount(1, created.Reminders);
        Assert.IsFalse(page.IsNewManuscript);
    }

    // The library changing elsewhere while a new page shows, untouched or
    // with work, leaves it new: a record the library does not hold yet is
    // not a missing one.
    [TestMethod]
    public async Task ALibraryChangeKeepsTheNewPage()
    {
        var session = new NewPageSession(Papers.Paper("A Study Already Saved"));
        NewPageShell shell = await NewPageShell.Start(session);
        ManuscriptEditorViewModel page = await shell.Add();

        session.Store.RaiseLibraryChanged();
        Assert.IsTrue(page.IsNewManuscript, "A library change turned an untouched new page into a missing record.");
        Assert.AreEqual(string.Empty, page.LoadProblem);

        shell.Overview.TitleText.Text = "A Study Still Being Typed";
        session.Store.RaiseLibraryChanged();
        Assert.IsTrue(page.IsNewManuscript);
        Assert.AreEqual("A Study Still Being Typed", page.Copy.Working.Title);
    }

    // A request for a new manuscript is fresh each time, and a new page's
    // request is the same place only as itself.
    [TestMethod]
    public void EachNewManuscriptRequestHasAFreshId()
    {
        PageRequest first = PageRequest.NewManuscript();
        PageRequest second = PageRequest.NewManuscript();

        Assert.AreEqual(PageKey.Manuscript, first.Page);
        Assert.IsTrue(first.IsNew);
        Assert.AreNotEqual(Guid.Empty, first.ManuscriptId);
        Assert.AreNotEqual(first.ManuscriptId, second.ManuscriptId);
        Assert.IsFalse(first.SamePlace(second));
        Assert.IsFalse(new PageRequest(PageKey.Manuscript, first.ManuscriptId).IsNew);
    }
}
