using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Errors;

// The order of an unexpected error on the interface thread (start-up design
// 3.2 rows 35 to 40, 5.4; build 6 E1), over stand-ins: the report ("main
// window"), the page's recovery draft, then one window, posted; a second
// error while it shows is reported and its draft written, and opens none;
// the fallbacks; Close through the main window's close, once library work
// has ended. The drafts are written by the real RecoveryDrafts into a folder
// of the test's own, where today's app writes them
// (data/recovery/manuscript-page-draft.json).
[TestClass]
public sealed class ErrorHandlingTests : StorageCheckedTests
{
    private static readonly Guid s_paper = new("6f9619ff-8b86-d011-b42d-00c04fc964ff");

    private string _root = string.Empty;
    private string _data = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-ErrorsTest-" + Guid.NewGuid().ToString("N"));
        _data = Path.Combine(_root, "data");
        Directory.CreateDirectory(_data);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left in the temporary folder.
        }
    }

    // Done (#421): the window opens once, and the report and the draft are written.
    [TestMethod]
    public void TheWindowOpensOnceAndTheReportAndDraftAreWritten()
    {
        var path = new ErrorPath(new ErrorScene(new ErrorTestSession(), new UnsavedTestPage(s_paper, "Paper X"), _data, new RecoveryDrafts(_data)));
        var failure = new InvalidOperationException("The probe broke.");

        path.Handling.Handle(failure);

        Assert.HasCount(1, path.Reports.Written, "One report.");
        Assert.AreSame(failure, path.Reports.Written[0].Failure);
        Assert.AreEqual("main window", path.Reports.Written[0].Where, "Today's place.");
        Assert.AreEqual(RecoveryReasons.Error, ReadDraft()?.Reason, "The draft was written where today's app writes it, with today's reason.");
        Assert.IsEmpty(path.Windows.Shown, "The window is posted, never shown inside the handler.");
        Assert.IsTrue(path.Handling.IsShowing);

        Assert.AreEqual(1, path.Dispatcher.RunAll());
        Assert.HasCount(1, path.Windows.Shown, "One window.");
        Assert.AreEqual(1, path.Handling.WindowsOpened);
        UnexpectedErrorViewModel model = path.Windows.Shown[0];
        Assert.AreEqual("The probe broke.", model.Message);
        Assert.AreEqual(UnexpectedErrorViewModel.UnsavedText, model.UnsavedLine);
        Assert.IsTrue(model.CanKeepWorking);
        Assert.AreEqual(path.Reports.LogFolder, model.LogFolder);
        Assert.AreEqual("9.9.9", model.VersionText);
    }

    [TestMethod]
    public void ASecondErrorWhileTheWindowShowsReportsOnly()
    {
        var page = new UnsavedTestPage(s_paper, "Paper X");
        var path = new ErrorPath(new ErrorScene(new ErrorTestSession(), page, _data, new RecoveryDrafts(_data)));
        path.Handling.Handle(new InvalidOperationException("first"));
        path.Dispatcher.RunAll();

        path.Handling.Handle(new InvalidOperationException("second"));
        Assert.AreEqual(0, path.Dispatcher.Count, "No second window is posted.");
        Assert.HasCount(2, path.Reports.Written, "The second error is reported.");
        CollectionAssert.AreEqual(new[] { RecoveryReasons.Error, RecoveryReasons.Error }, page.Reasons.ToArray(), "Its draft is written too.");
        Assert.HasCount(1, path.Windows.Shown);

        path.Windows.Answer(ErrorChoice.KeepWorking);
        Assert.IsTrue(path.Handling.Shown!.IsCompleted);
        Assert.IsFalse(path.Handling.IsShowing, "Answered: a later error may show the window again.");
        path.Handling.Handle(new InvalidOperationException("third"));
        path.Dispatcher.RunAll();
        Assert.HasCount(2, path.Windows.Shown, "The next error after the answer opens its window.");
        Assert.AreEqual(0, path.Windows.Closes, "Keep Working closes nothing.");
    }

    [TestMethod]
    public void AnErrorWithNoUnsavedWorkWritesNoDraft()
    {
        var page = new UnsavedTestPage(s_paper, "Paper X") { HasUnsavedWork = false };
        var path = new ErrorPath(new ErrorScene(new ErrorTestSession(), page, _data, new RecoveryDrafts(_data)));

        path.Handling.Handle(new InvalidOperationException("probe"));
        path.Dispatcher.RunAll();

        Assert.IsNull(ReadDraft(), "No draft without unsaved work.");
        Assert.AreEqual(UnexpectedErrorViewModel.NothingUnsavedText, path.Windows.Shown[0].UnsavedLine);
        Assert.IsFalse(path.Windows.Shown[0].HasUnsavedChanges);
    }

    [TestMethod]
    public void ADraftThatCannotBeWrittenDoesNotHideTheWindow()
    {
        var page = new UnsavedTestPage(s_paper, "Paper X") { DraftThrows = new IOException("The disk is full.") };
        var path = new ErrorPath(new ErrorScene(new ErrorTestSession(), page, _data, new RecoveryDrafts(_data)));

        path.Handling.Handle(new InvalidOperationException("probe"));
        path.Dispatcher.RunAll();

        Assert.IsNull(ReadDraft());
        Assert.HasCount(1, path.Windows.Shown, "The window shows all the same.");
        Assert.AreEqual(UnexpectedErrorViewModel.UnsavedText, path.Windows.Shown[0].UnsavedLine, "The edits are still unsaved, and the window says so.");

        // Nor does a report that cannot be written.
        var broken = new ErrorPath(new ErrorScene(new ErrorTestSession(), new UnsavedTestPage(s_paper, "Paper X"), _data, new RecoveryDrafts(_data)));
        broken.Reports.Throws = true;
        broken.Handling.Handle(new InvalidOperationException("probe"));
        broken.Dispatcher.RunAll();
        Assert.HasCount(1, broken.Windows.Shown);
    }

    // A person's own library stays read-only until its guard is lifted, and
    // a snapshot is never written: no draft goes into their folders.
    [TestMethod]
    [DataRow(LibraryKind.Own, DisplayName = "a person's own library")]
    [DataRow(LibraryKind.Snapshot, DisplayName = "a snapshot")]
    public void NoDraftGoesIntoALibraryThisBuildMayNotSave(LibraryKind kind)
    {
        var page = new UnsavedTestPage(s_paper, "Paper X");
        var path = new ErrorPath(new ErrorScene(new ErrorTestSession { Kind = kind, IsReadOnly = true }, page, _data, new RecoveryDrafts(_data)));

        path.Handling.Handle(new InvalidOperationException("probe"));
        path.Dispatcher.RunAll();

        Assert.IsEmpty(page.Reasons, "The page was not even asked for a draft.");
        Assert.IsFalse(Directory.Exists(Path.Combine(_data, "recovery")), "Nothing was written into the library's folder.");
        Assert.AreEqual(UnexpectedErrorViewModel.UnsavedText, path.Windows.Shown[0].UnsavedLine, "The window still says that something is unsaved.");
    }

    // Today's test: a library save that failed since the last good one counts as unsaved.
    [TestMethod]
    public void ASaveThatFailedCountsAsUnsaved()
    {
        var path = new ErrorPath(new ErrorScene(new ErrorTestSession { SaveFailed = true }, null, _data, new RecoveryDrafts(_data)));

        path.Handling.Handle(new InvalidOperationException("probe"));
        path.Dispatcher.RunAll();

        Assert.IsTrue(path.Windows.Shown[0].HasUnsavedChanges);
        Assert.IsNull(ReadDraft(), "No page, no draft.");
    }

    [TestMethod]
    public void KeepWorkingReturnsAndCloseGoesThroughTheClosePath()
    {
        var keep = new ErrorPath(new ErrorScene(new ErrorTestSession(), null, _data, new RecoveryDrafts(_data)));
        keep.Handling.Handle(new InvalidOperationException("probe"));
        keep.Dispatcher.RunAll();
        keep.Windows.Answer(ErrorChoice.KeepWorking);
        Assert.AreEqual(0, keep.Windows.Closes, "Keep Working goes back to the window.");
        Assert.AreEqual(0, keep.Windows.Ends);

        var close = new ErrorPath(new ErrorScene(new ErrorTestSession(), null, _data, new RecoveryDrafts(_data)));
        close.Handling.Handle(new InvalidOperationException("probe"));
        close.Dispatcher.RunAll();
        close.Windows.Answer(ErrorChoice.ClosePaperRoute);
        Assert.AreEqual(1, close.Windows.Closes, "Close PaperRoute closes the main window through its close step.");
        Assert.AreEqual(0, close.Windows.Ends, "The app is not ended past the close step's questions.");
    }

    // Today's CloseOnceLibraryWorkHasEnded (#132): a close is refused while
    // library work runs, so Close waits for the work's end.
    [TestMethod]
    public void CloseWaitsUntilLibraryWorkHasEnded()
    {
        var session = new ErrorTestSession { IsWorking = true };
        var path = new ErrorPath(new ErrorScene(session, null, _data, new RecoveryDrafts(_data)));
        path.Handling.Handle(new InvalidOperationException("probe"));
        path.Dispatcher.RunAll();
        path.Windows.Answer(ErrorChoice.ClosePaperRoute);
        Assert.AreEqual(0, path.Windows.Closes, "No close while the library works.");

        session.IsWorking = false;
        Assert.IsTrue(SpinWait.SpinUntil(() => path.Windows.Closes == 1, TimeSpan.FromSeconds(10)), "The close came once the work ended.");
    }

    [TestMethod]
    public void WhenTheErrorWindowCannotShowTheQuestionDoes()
    {
        var failure = new InvalidOperationException("The probe broke.");
        foreach ((ErrorChoice answer, int closes) in new[] { (ErrorChoice.KeepWorking, 0), (ErrorChoice.ClosePaperRoute, 1) })
        {
            var path = new ErrorPath(new ErrorScene(new ErrorTestSession(), new UnsavedTestPage(s_paper, "Paper X"), _data, new RecoveryDrafts(_data)));
            path.Windows.ShowThrows = new InvalidOperationException("The window could not be made.");
            path.Windows.AskAnswer = answer;

            path.Handling.Handle(failure);
            path.Dispatcher.RunAll();

            Assert.HasCount(1, path.Windows.Asked, "The plain question was asked once.");
            Assert.AreEqual(
                "PaperRoute ran into a problem." + Environment.NewLine + Environment.NewLine + "The probe broke." + Environment.NewLine + Environment.NewLine +
                "There are unsaved changes. Keep working? Choose No to close PaperRoute.",
                path.Windows.Asked[0], "Today's question (Form1.ManuscriptPage.vb:1358-1365).");
            Assert.AreEqual(closes, path.Windows.Closes, $"{answer}: the close step ran {closes} times.");
            Assert.HasCount(2, path.Reports.Written, "The window's own fault is reported too.");
            Assert.IsFalse(path.Handling.IsShowing);
        }

        Assert.AreEqual(
            "PaperRoute ran into a problem." + Environment.NewLine + Environment.NewLine + "An unexpected error occurred." + Environment.NewLine + Environment.NewLine +
            "Keep working? Choose No to close PaperRoute.",
            ErrorHandling.FallbackQuestion(new InvalidOperationException(" "), unsavedChanges: false));
    }

    // With no main window there is nothing to keep working in: the window
    // offers only Close, and the app ends (today's system box, then the exit).
    [TestMethod]
    public void WithNoMainWindowOnlyCloseIsOfferedAndTheAppEnds()
    {
        var path = new ErrorPath(ErrorScene.None);
        path.Windows.HasMainWindow = false;
        path.Handling.Handle(new InvalidOperationException("The probe broke."));
        path.Dispatcher.RunAll();

        UnexpectedErrorViewModel model = path.Windows.Shown[0];
        Assert.IsFalse(model.CanKeepWorking);
        Assert.AreEqual("PaperRoute ran into a problem and has to close.", model.Heading, "Today's no-window sentence.");
        Assert.AreEqual("Close", model.CloseButtonText);
        path.Windows.Answer(ErrorChoice.ClosePaperRoute);
        Assert.AreEqual(1, path.Windows.Ends);
        Assert.AreEqual(0, path.Windows.Closes);

        var failing = new ErrorPath(ErrorScene.None);
        failing.Windows.HasMainWindow = false;
        failing.Windows.ShowThrows = new InvalidOperationException("The window could not be made.");
        failing.Handling.Handle(new InvalidOperationException("The probe broke."));
        failing.Dispatcher.RunAll();
        Assert.HasCount(1, failing.Windows.Told);
        Assert.AreEqual("PaperRoute ran into a problem and has to close." + Environment.NewLine + Environment.NewLine + "The probe broke.", failing.Windows.Told[0],
            "Today's system box (ApplicationEvents.vb:71-74).");
        Assert.IsEmpty(failing.Windows.Asked);
        Assert.AreEqual(1, failing.Windows.Ends);
    }

    // The manuscript page is its own draft source (#424's R1, build 9,
    // DRAFTS): today's RecoveryCopy, the title trimmed.
    [TestMethod]
    public void TheManuscriptPagesEditsAreTheDraft()
    {
        var paper = new Manuscript { Title = "A Study of Tests", CurrentStage = PaperStage.Draft, StageEnteredDate = Papers.Today };
        var store = new FakeManuscriptStore([paper], new AuthorLibraryData());
        var frame = new ManuscriptEditorViewModel(store, new NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), [new StandInSection("Overview")]);
        Assert.IsTrue(frame.Open(paper.Id));
        var scene = new ErrorScene(new ErrorTestSession(), frame, _data, new RecoveryDrafts(_data));
        Assert.IsNull(scene.DraftSource!.DraftForRecovery(RecoveryReasons.Error), "Nothing unsaved, no draft.");

        Assert.IsTrue(frame.Copy.Edit(working => working.Title = "  A Better Title  "));
        var path = new ErrorPath(scene);
        path.Handling.Handle(new InvalidOperationException("probe"));

        RecoveryDraft? draft = ReadDraft(paper.Id);
        Assert.IsNotNull(draft, "The page's edits were kept.");
        Assert.AreEqual(paper.Id, draft.ManuscriptId);
        Assert.AreEqual("A Better Title", draft.Manuscript.Title, "The title as today's RecoveryCopy keeps it, trimmed.");
        Assert.AreEqual(RecoveryReasons.Error, draft.Reason);
        Assert.IsNull(draft.UnsavedLibrary, "The page added nothing to the author library.");
        Assert.AreEqual("A Study of Tests", paper.Title, "The library's record is untouched.");
        Assert.AreEqual(0, store.Writes, "Nothing was saved.");
    }

    // The SIGTERM path's draft: the shutdown's reason.
    [TestMethod]
    public void AShutdownDraftHasTheShutdownsReason()
    {
        var path = new ErrorPath(new ErrorScene(new ErrorTestSession(), new UnsavedTestPage(s_paper, "Paper X"), _data, new RecoveryDrafts(_data)));
        Assert.IsTrue(path.Handling.WriteDraft(RecoveryReasons.Shutdown));
        Assert.AreEqual(RecoveryReasons.Shutdown, ReadDraft()?.Reason);
        Assert.IsEmpty(path.Reports.Written, "A shutdown is no error.");
        Assert.AreEqual(0, path.Dispatcher.Count, "Nothing is shown.");
    }

    // The draft in the library's main slot, as the next start reads it.
    private RecoveryDraft? ReadDraft(Guid? id = null)
    {
        var drafts = new RecoveryDrafts(_data);
        drafts.ReadAtStart([id ?? s_paper]);
        return drafts.PendingDraftFor(id ?? s_paper);
    }

    // The error path over stand-ins and a fixed scene.
    private sealed class ErrorPath
    {
        public ErrorPath(ErrorScene scene)
        {
            Handling = new ErrorHandling(Reports, Windows, Dispatcher, () => scene, () => "9.9.9", () => new DateTime(2026, 12, 11, 9, 30, 0));
        }

        public RecordingReports Reports { get; } = new();

        public RecordingWindows Windows { get; } = new();

        public QueuedUiDispatcher Dispatcher { get; } = new();

        public ErrorHandling Handling { get; }
    }
}
