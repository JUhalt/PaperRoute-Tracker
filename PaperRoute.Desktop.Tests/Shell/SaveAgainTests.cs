using System.Diagnostics;
using System.Globalization;
using System.Reflection;
using System.Text.Json;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.Desktop.Tests.Release;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.Shell;

// The end of the library save (library save window design SV3d and SV3e;
// build issue #422): a shutdown ends the save it waited for and tries a
// failed save once more without asking (Form1.ManuscriptPage.vb:1424-1436,
// Form1.LibraryWork.vb:180-202), and a close after a failed save asks "Save
// again before closing?" in the window's owned question window
// (ConfirmCloseUnsavedLibrary, Form1.ManuscriptPage.vb:1382-1410). Saves run
// on a real DiskLibrarySession over a temporary copy of the example library;
// a failure comes from a folder in the way of the save's temporary file, and
// a save caught while it runs is held on its worker (LibrarySaveTests.HeldWork).
// The person's answers come from ScriptedDialogs, or from keys pressed in the
// real question window. Nothing waits a fixed time.
[TestClass]
public sealed class SaveAgainTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(60);

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    private string LibraryFile => Path.Combine(_root, "data", "manuscripts.json");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialSaveAgain-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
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
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // Today's question (Form1.ManuscriptPage.vb:1393-1402): its words,
    // caption, buttons in order and default Yes, with Esc and a close as
    // Cancel. Shown in the window's real owned question window over the
    // example after a failed save, in Light and Dark, with Yes taking the
    // keyboard; N answers No, and the window closes with nothing saved.
    [TestMethod]
    public void TheSaveAgainQuestionIsTodays()
    {
        Assert.AreEqual("Unsaved Changes", SaveAgainQuestion.Caption);
        Assert.AreEqual(
            "Your latest changes have not been saved." + Environment.NewLine + Environment.NewLine + "Save again before closing? Choose No to close without saving.",
            SaveAgainQuestion.Text);
        WindowQuestion question = SaveAgainQuestion.Question;
        Assert.AreEqual((SaveAgainQuestion.Caption, SaveAgainQuestion.Text, 0, 2), (question.Caption, question.Text, question.DefaultChoice, question.CancelChoice));
        CollectionAssert.AreEqual(new[] { "_Yes", "_No", "_Cancel" }, question.Choices.ToArray());
        CollectionAssert.AreEqual(
            new[] { SaveChoice.Yes, SaveChoice.No, SaveChoice.Cancel, SaveChoice.Cancel, SaveChoice.Cancel },
            new[] { 0, 1, 2, 3, -1 }.Select(SaveAgainQuestion.ChoiceOf).ToArray());

        using DiskLibrarySession session = OpenExample();
        BlockTheSave();
        string unsaved = Hash(LibraryFile);

        (string title, string name, string text, string[] buttons, string focused, string[] pictures, bool closed, int starts) = Headless.Run(() =>
        {
            BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            bool isClosed = false;
            board.Window.Closed += (_, _) => isClosed = true;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(board.Shell, session).Kind);
            int started = 0;
            session.StateChanged += (_, _) => started += session.IsWorking ? 1 : 0;

            board.Window.Close();
            Window asked = WaitForQuestion(board.Window);
            string shownText = asked.GetVisualDescendants().OfType<TextBlock>().Select(block => block.Text ?? string.Empty).FirstOrDefault(shown => shown.Length > 0) ?? string.Empty;
            string[] shownButtons = [.. asked.GetVisualDescendants().OfType<Button>().Select(button => $"{button.Content} {AutomationProperties.GetName(button)}{(button.IsDefault ? " default" : string.Empty)}{(button.IsCancel ? " cancel" : string.Empty)}")];
            string keyboard = PageWindow.Id(FocusWalk.Focused(asked) as Control);
            var saved = new List<string>();
            try
            {
                foreach (ThemeCase theme in new[] { ThemeCase.Light, ThemeCase.Dark })
                {
                    theme.Apply(Application.Current!);
                    Easing.WaitUntilSteady(asked);
                    saved.Add(Pictures.Save(asked, "save-again-question-" + theme.Name.ToLowerInvariant(), TestContext));
                }
            }
            finally
            {
                ThemeCase.Light.Apply(Application.Current!);
            }

            PageWindow.KeyDown(asked, Key.N);
            BoardWindow.WaitFor(() => isClosed, s_limit);
            return (asked.Title ?? string.Empty, AutomationProperties.GetName(asked) ?? string.Empty, shownText, shownButtons, keyboard, saved.ToArray(), isClosed, started);
        });

        Assert.AreEqual(("Unsaved Changes", "Unsaved Changes"), (title, name), "The question window's caption.");
        Assert.AreEqual(SaveAgainQuestion.Text, text, "The question window's text.");
        CollectionAssert.AreEqual(new[] { "_Yes Yes default", "_No No", "_Cancel Cancel cancel" }, buttons);
        Assert.AreEqual("Question.Yes", focused, "Yes, the default, does not have the keyboard.");
        Assert.IsTrue(closed, "No did not close the window.");
        Assert.AreEqual(0, starts, "No saved the library.");
        Assert.AreEqual(unsaved, Hash(LibraryFile), "No wrote the library file.");
        foreach (string picture in pictures)
        {
            Assert.IsTrue(File.Exists(picture), $"No picture at {picture}.");
        }
    }

    // A close after a failed save asks first (design W-13), after the page
    // shown has been asked and running work has ended. Yes saves again
    // through the report, with its line, and closes only if that save went
    // through; No closes with nothing written; Cancel, and no window to ask
    // in, stay. A save started while the question shows is waited for, and
    // one that went through leaves nothing to save again. A shutdown while
    // the question shows tries the save once itself, and the close that
    // asked then starts nothing. With no failed save, and on a library that
    // cannot be saved, nothing is asked.
    [TestMethod]
    [DataRow("No", DisplayName = "No closes without saving")]
    [DataRow("Cancel", DisplayName = "Cancel stays")]
    [DataRow("Yes", DisplayName = "Yes saves again and closes")]
    [DataRow("YesFailsAgain", DisplayName = "Yes with a second failure stays")]
    [DataRow("NoWindow", DisplayName = "With no window to ask in, the close stays")]
    [DataRow("PageFirst", DisplayName = "The page with unsaved work is asked first")]
    [DataRow("PageStays", DisplayName = "A page that stays asks nothing more")]
    [DataRow("SaveDuringTheQuestion", DisplayName = "A save started during the question is waited for")]
    [DataRow("ShutdownDuringTheQuestion", DisplayName = "A shutdown while the question shows")]
    [DataRow("NoFailure", DisplayName = "No failed save asks nothing")]
    [DataRow("ReadOnly", DisplayName = "A library that cannot be saved asks nothing")]
    public void CloseAfterAFailedSaveAsksFirst(string row)
    {
        if (row == "ReadOnly")
        {
            var memory = new MemorySession([Papers.Paper("A Study of Tests")], Papers.Today) { IsReadOnly = true };
            (bool readOnlyClose, int readOnlyAsked) = Headless.Run(() =>
            {
                ShellViewModel shell = App.CreateShell(memory);
                var dialogs = new ScriptedDialogs();
                shell.WindowDialogs = dialogs;
                return (Close(shell), dialogs.Asked.Count);
            });
            Assert.IsTrue(readOnlyClose, "The close of a library that cannot be saved was refused.");
            Assert.AreEqual(0, readOnlyAsked, "A library that cannot be saved asked to save again.");
            return;
        }

        using DiskLibrarySession session = OpenExample();
        string blocker = BlockTheSave();
        const string Edited = "Saved again before closing";
        session.Manuscripts[0].Title = Edited;
        var page = new FakePage(PageKey.Library);
        var dialogs = new ScriptedDialogs();
        var order = new List<string>();
        page.HeldAnswer = row == "PageFirst" || row == "PageStays" ? new TaskCompletionSource<bool>() : null;

        (bool closed, int asked, int starts, bool failedAfter, string line, string[] notices, SaveOutcomeKind? retry) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            shell.WindowDialogs = row == "NoWindow" ? null : dialogs;
            if (row != "NoFailure")
            {
                Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(shell, session).Kind);
            }
            else
            {
                Directory.Delete(blocker);
            }

            int started = 0;
            session.StateChanged += (_, _) => started += session.IsWorking ? 1 : 0;
            var answer = new TaskCompletionSource<int>();
            dialogs.Answer = question =>
            {
                order.Add($"asked after {page.LeaveQuestions} page question(s)");
                return answer.Task;
            };

            Task<bool> close = shell.CloseAsync(CloseKind.Ordinary).AsTask();
            Dispatcher.UIThread.RunJobs();
            if (page.HeldAnswer is { } held)
            {
                order.Add("page asked");
                held.SetResult(row == "PageFirst");
                Dispatcher.UIThread.RunJobs();
            }

            switch (row)
            {
                case "No":
                case "PageFirst":
                    answer.SetResult(1);
                    break;
                case "Cancel":
                    answer.SetResult(2);
                    break;
                case "Yes":
                    Directory.Delete(blocker);
                    answer.SetResult(0);
                    break;
                case "YesFailsAgain":
                    answer.SetResult(0);
                    break;
                case "SaveDuringTheQuestion":
                    using (var during = new HeldWork(session))
                    {
                        Directory.Delete(blocker);
                        Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, shell, CancellationToken.None);
                        during.WaitUntilHeld();
                        answer.SetResult(0);
                        Dispatcher.UIThread.RunJobs();
                        Assert.IsFalse(close.IsCompleted, "The close went on while the save started during the question ran.");
                        during.Release();
                        Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, s_limit), "The save started during the question did not end.");
                    }

                    break;
                case "ShutdownDuringTheQuestion":
                    Assert.IsTrue(shell.CloseAsync(CloseKind.Shutdown).IsCompletedSuccessfully, "The shutdown's close did not finish at once.");

                    // The question's window closes with the main window;
                    // even a Yes given after the shutdown starts nothing.
                    answer.SetResult(0);
                    break;
                default:
                    break;
            }

            Assert.IsTrue(BoardWindow.WaitFor(() => close.IsCompleted, s_limit), "The close step did not end.");
            Dispatcher.UIThread.RunJobs();
            return (close.GetAwaiter().GetResult(), dialogs.Asked.Count, started, session.SaveFailed, shell.Notice,
                shell.NoticeStrip.StandingNotices.Select(notice => notice.Key).ToArray(), shell.ShutdownRetry);
        });

        string savedTitle;
        using (DiskLibrarySession again = ReadBack())
        {
            savedTitle = again.Manuscripts[0].Title;
        }

        switch (row)
        {
            case "No":
                Assert.AreEqual((true, 1, 0, true), (closed, asked, starts, failedAfter), "No: closes, asked once, nothing saved.");
                Assert.AreNotEqual(Edited, savedTitle, "No wrote the library.");
                break;
            case "Cancel":
                Assert.AreEqual((false, 1, 0, true), (closed, asked, starts, failedAfter), "Cancel: stays, asked once, nothing saved.");
                CollectionAssert.Contains(notices, LibrarySaveReport.FailedNoticeKey, "The standing warning went after Cancel.");
                break;
            case "Yes":
                Assert.AreEqual((true, 1, 1, false), (closed, asked, starts, failedAfter), "Yes: closes after one save that went through.");
                StringAssert.StartsWith(line, "Saved locally - ", "Yes's save showed no line of its own.");
                CollectionAssert.DoesNotContain(notices, LibrarySaveReport.FailedNoticeKey, "The standing warning stayed after the good save.");
                Assert.AreEqual(Edited, savedTitle, "The file read back does not hold what Yes saved.");
                break;
            case "YesFailsAgain":
                Assert.AreEqual((false, 1, 1, true), (closed, asked, starts, failedAfter), "Yes with a second failure: stays after one save.");
                StringAssert.StartsWith(line, "PaperRoute could not save your data: ", "The second failure showed no line.");
                break;
            case "NoWindow":
                Assert.AreEqual((false, 0, 0, true), (closed, asked, starts, failedAfter), "With no window the question answers Cancel, so the close stays.");
                break;
            case "PageFirst":
                CollectionAssert.AreEqual(new[] { "page asked", "asked after 1 page question(s)" }, order, "The page was not asked first.");
                Assert.AreEqual((true, 1), (closed, asked));
                break;
            case "PageStays":
                CollectionAssert.AreEqual(new[] { "page asked" }, order, "A page that stays did not keep the window, or the question was asked anyway.");
                Assert.AreEqual((false, 0), (closed, asked));
                break;
            case "SaveDuringTheQuestion":
                Assert.AreEqual((true, 1, 1, false), (closed, asked, starts, failedAfter), "Yes after a save that went through during the question saves nothing more and closes.");
                Assert.AreEqual(Edited, savedTitle);
                break;
            case "ShutdownDuringTheQuestion":
                Assert.AreEqual((false, 1, 1, true), (closed, asked, starts, failedAfter), "After a shutdown the pending close starts nothing: only the shutdown's one retry ran.");
                Assert.AreEqual(SaveOutcomeKind.Failed, retry, "The shutdown did not try the failed save once.");
                break;
            case "NoFailure":
                Assert.AreEqual((true, 0, 0, false), (closed, asked, starts, failedAfter), "With no failed save the close asks nothing.");
                break;
            default:
                Assert.Fail("No such row: " + row);
                break;
        }
    }

    // A shutdown after a failed save tries it once more, on the blocked
    // thread, asking nothing and showing no question window (design W-12;
    // Form1.ManuscriptPage.vb:1433-1435): through the real window's
    // platform close, which says on standard error what the retry ended in.
    // The retry writes the library as memory holds it, or fails once more
    // and leaves the file as it was.
    [TestMethod]
    [DataRow(true, DisplayName = "The retry goes through")]
    [DataRow(false, DisplayName = "The retry fails again")]
    public void AShutdownRetriesAFailedSaveOnceWithoutAsking(bool goesThrough)
    {
        using DiskLibrarySession session = OpenExample();
        string blocker = BlockTheSave();
        const string Retried = "Saved by the shutdown's retry";
        session.Manuscripts[0].Title = Retried;
        string unsaved = Hash(LibraryFile);
        TextWriter standardError = Console.Error;
        using var error = new StringWriter(CultureInfo.InvariantCulture);

        (bool refused, bool closed, int asked, int owned, int starts, bool failedAfter, SaveOutcomeKind? ended, SaveOutcomeKind? retry) = Headless.Run(() =>
        {
            BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            var dialogs = new ScriptedDialogs();
            board.Shell.WindowDialogs = dialogs;
            bool isClosed = false;
            board.Window.Closed += (_, _) => isClosed = true;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(board.Shell, session).Kind);
            if (goesThrough)
            {
                Directory.Delete(blocker);
            }

            int started = 0;
            session.StateChanged += (_, _) => started += session.IsWorking ? 1 : 0;
            int ownedAtClose = 0;
            board.Window.Closing += (_, _) => ownedAtClose = board.Window.OwnedWindows.Count;
            Console.SetError(error);
            bool cancelled;
            try
            {
                cancelled = PlatformClose(board.Window, WindowCloseReason.OSShutdown);
            }
            finally
            {
                Console.SetError(standardError);
            }

            return (cancelled, isClosed, dialogs.Asked.Count, ownedAtClose, started, session.SaveFailed, board.Shell.ShutdownEndedSave, board.Shell.ShutdownRetry);
        });

        SaveOutcomeKind expected = goesThrough ? SaveOutcomeKind.Saved : SaveOutcomeKind.Failed;
        Assert.IsFalse(refused, "The shutdown's close was refused.");
        Assert.IsTrue(closed, "The window did not close at the shutdown.");
        Assert.AreEqual((0, 0), (asked, owned), "The shutdown asked a question.");
        Assert.AreEqual(1, starts, "The shutdown did not try the failed save exactly once.");
        Assert.IsNull(ended, "The shutdown ended a save, though none ran.");
        Assert.AreEqual(expected, retry, "What the shutdown's retry ended in.");
        Assert.AreEqual(!goesThrough, failedAfter, "SaveFailed after the retry.");
        Assert.AreEqual(MainWindow.ShutdownLine(WindowCloseReason.OSShutdown, endedSave: null, expected), error.ToString().Trim(), "The shutdown's line on standard error.");
        using DiskLibrarySession again = ReadBack();
        if (goesThrough)
        {
            Assert.AreEqual(Retried, again.Manuscripts[0].Title, "The file read back does not hold the retry's write.");
        }
        else
        {
            Assert.AreEqual(unsaved, Hash(LibraryFile), "A retry that failed changed the library file.");
        }
    }

    // A save that fails while the shutdown waits for it (design W-12,
    // section 6): the shutdown ends it from its worker, so SaveFailed is
    // known on the blocked thread, and tries it once more there. The whole
    // shutdown runs on the blocked interface thread; the held worker is
    // released from a thread of the test's own. The save's own end, run
    // afterwards, changes nothing.
    [TestMethod]
    public void ASaveThatFailsDuringTheShutdownIsTriedOnce()
    {
        using DiskLibrarySession session = OpenExample();
        BlockTheSave();
        TextWriter standardError = Console.Error;
        using var error = new StringWriter(CultureInfo.InvariantCulture);

        (bool refused, bool closed, bool sawBlocked, int asked, int starts, SaveOutcomeKind? ended, SaveOutcomeKind? retry, SaveOutcomeKind saveResult, bool failedAfter, bool workingAfter) = Headless.Run(() =>
        {
            BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            var dialogs = new ScriptedDialogs();
            board.Shell.WindowDialogs = dialogs;
            bool isClosed = false;
            board.Window.Closed += (_, _) => isClosed = true;
            int started = 0;
            session.StateChanged += (_, _) => started += session.IsWorking ? 1 : 0;
            using var held = new HeldWork(session);
            Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, board.Shell, CancellationToken.None);
            held.WaitUntilHeld();

            using var calling = new ManualResetEventSlim();
            bool blocked = false;
            Thread releaser = ReleaseOnceBlocked(held, Thread.CurrentThread, calling, seen => blocked = seen);
            Console.SetError(error);
            bool cancelled;
            try
            {
                calling.Set();
                cancelled = PlatformClose(board.Window, WindowCloseReason.OSShutdown);
            }
            finally
            {
                Console.SetError(standardError);
            }

            Assert.IsTrue(releaser.Join(TimeSpan.FromSeconds(30)), "The releasing thread did not end.");
            Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, s_limit), "The save's own end did not run afterwards.");
            return (cancelled, isClosed, blocked, dialogs.Asked.Count, started, board.Shell.ShutdownEndedSave, board.Shell.ShutdownRetry,
                save.GetAwaiter().GetResult().Kind, session.SaveFailed, session.IsWorking);
        });

        Assert.IsFalse(refused, "The shutdown's close was refused.");
        Assert.IsTrue(closed, "The window did not close at the shutdown.");
        Assert.IsTrue(sawBlocked, "The interface thread never blocked for the save.");
        Assert.AreEqual(0, asked, "The shutdown asked a question.");
        Assert.AreEqual(SaveOutcomeKind.Failed, ended, "The save failing during the wait was not ended there.");
        Assert.AreEqual(SaveOutcomeKind.Failed, retry, "The failed save was not tried once more.");
        Assert.AreEqual(2, starts, "The save and exactly one retry: " + starts);
        Assert.AreEqual(SaveOutcomeKind.Failed, saveResult, "The save's task does not give what its worker ended in.");
        Assert.IsTrue(failedAfter, "SaveFailed after two failures.");
        Assert.IsFalse(workingAfter, "The save's own end left work running.");
        Assert.AreEqual(MainWindow.ShutdownLine(WindowCloseReason.OSShutdown, SaveOutcomeKind.Failed, SaveOutcomeKind.Failed), error.ToString().Trim());
    }

    // The shutdown's retry needs nothing from the blocked thread (design
    // W-12 and section 6, R7): after an earlier failed save, a save held
    // across the close fails once released, the shutdown ends it, and its
    // retry starts and is ended while the interface thread stays blocked in
    // the close. The retry's worker is held as well, and a thread of the
    // test's own lets it go only once it has seen the interface thread
    // blocked again, waiting for that retry, and has taken the folder out of
    // the save's way: the retry then goes through, and the file read back
    // holds it.
    [TestMethod]
    public void AShutdownRetryNeedsNothingFromTheBlockedThread()
    {
        using DiskLibrarySession session = OpenExample();
        string blocker = BlockTheSave();
        const string Retried = "Saved by the retry on the blocked thread";
        TextWriter standardError = Console.Error;
        using var error = new StringWriter(CultureInfo.InvariantCulture);

        // Left undisposed, as HeldWork leaves its own: a worker still held
        // when the test fails must find its gate open, not disposed.
        var firstHeld = new ManualResetEventSlim();
        var firstGate = new ManualResetEventSlim();
        var retryHeld = new ManualResetEventSlim();
        var retryGate = new ManualResetEventSlim();
        int entries = 0;

        (bool refused, bool closed, bool blockedForTheSave, bool blockedForTheRetry, int workers, int asked, SaveOutcomeKind? ended, SaveOutcomeKind? retry, bool failedAfter, bool workingAfter) = Headless.Run(() =>
        {
            BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            var dialogs = new ScriptedDialogs();
            board.Shell.WindowDialogs = dialogs;
            bool isClosed = false;
            board.Window.Closed += (_, _) => isClosed = true;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(board.Shell, session).Kind);
            session.Manuscripts[0].Title = Retried;

            session.WorkerStarting = () =>
            {
                switch (Interlocked.Increment(ref entries))
                {
                    case 1:
                        firstHeld.Set();
                        firstGate.Wait(s_limit);
                        break;
                    case 2:
                        retryHeld.Set();
                        retryGate.Wait(s_limit);
                        break;
                    default:
                        break;
                }
            };

            try
            {
                Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, board.Shell, CancellationToken.None);
                Assert.IsTrue(firstHeld.Wait(TimeSpan.FromSeconds(30)), "The save did not reach its worker.");

                Thread ui = Thread.CurrentThread;
                using var calling = new ManualResetEventSlim();
                bool sawBlockedForTheSave = false;
                bool sawBlockedForTheRetry = false;
                var releaser = new Thread(() =>
                {
                    calling.Wait();
                    sawBlockedForTheSave = WaitUntilBlocked(ui);
                    firstGate.Set();
                    if (retryHeld.Wait(TimeSpan.FromSeconds(30)))
                    {
                        sawBlockedForTheRetry = WaitUntilBlocked(ui);
                        Directory.Delete(blocker);
                    }

                    retryGate.Set();
                })
                { IsBackground = true, Name = "Save again test releaser" };
                releaser.Start();

                Console.SetError(error);
                bool cancelled;
                try
                {
                    calling.Set();
                    cancelled = PlatformClose(board.Window, WindowCloseReason.OSShutdown);
                }
                finally
                {
                    Console.SetError(standardError);
                }

                Assert.IsTrue(releaser.Join(TimeSpan.FromSeconds(60)), "The releasing thread did not end.");
                Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, s_limit), "The save's own end did not run afterwards.");
                return (cancelled, isClosed, sawBlockedForTheSave, sawBlockedForTheRetry, Volatile.Read(ref entries), dialogs.Asked.Count,
                    board.Shell.ShutdownEndedSave, board.Shell.ShutdownRetry, session.SaveFailed, session.IsWorking);
            }
            finally
            {
                firstGate.Set();
                retryGate.Set();
                session.WorkerStarting = null;
            }
        });

        Assert.IsFalse(refused, "The shutdown's close was refused.");
        Assert.IsTrue(closed, "The window did not close at the shutdown.");
        Assert.IsTrue(blockedForTheSave, "The interface thread never blocked for the save.");
        Assert.IsTrue(blockedForTheRetry, "The interface thread was not blocked while the retry's worker was held.");
        Assert.AreEqual((2, 0), (workers, asked), "The save and one retry, with no question.");
        Assert.AreEqual(SaveOutcomeKind.Failed, ended, "The save failing during the wait was not ended there.");
        Assert.AreEqual(SaveOutcomeKind.Saved, retry, "The retry on the blocked thread did not go through.");
        Assert.IsFalse(failedAfter, "The retry that went through did not clear SaveFailed.");
        Assert.IsFalse(workingAfter, "The ends run afterwards left work running.");
        Assert.AreEqual(MainWindow.ShutdownLine(WindowCloseReason.OSShutdown, SaveOutcomeKind.Failed, SaveOutcomeKind.Saved), error.ToString().Trim());
        using DiskLibrarySession again = ReadBack();
        Assert.AreEqual(Retried, again.Manuscripts[0].Title, "The file read back does not hold the retry's write.");
    }

    // A page save the shutdown waited for, after an earlier failed library
    // save, is not ended there (design W-12 (c); section 6): it keeps its
    // hold, so the retry is refused and starts no worker, and the page save's
    // own end runs afterwards. The file read back holds the page's record
    // when that save went through, and the record as it was when it failed;
    // never an older record over a newer one.
    [TestMethod]
    [DataRow(true, DisplayName = "The page save goes through during the wait")]
    [DataRow(false, DisplayName = "The page save fails during the wait")]
    public void AShutdownDoesNotRetryOverAPageSaveItWaitedFor(bool goesThrough)
    {
        using DiskLibrarySession session = OpenExample();
        string blocker = BlockTheSave();
        string original = session.Manuscripts[0].Title;
        const string ByThePage = "Saved by the page before the shutdown";

        (int starts, SaveOutcomeKind? ended, SaveOutcomeKind? retry, ManuscriptSaveOutcome page, bool failedAfter, bool workingAfter) = Headless.Run(() =>
        {
            BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            board.Shell.WindowDialogs = new ScriptedDialogs();
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(board.Shell, session).Kind);
            if (goesThrough)
            {
                Directory.Delete(blocker);
            }

            Manuscript candidate = JsonSerializer.Deserialize<Manuscript>(JsonSerializer.Serialize(session.Manuscripts[0]))
                ?? throw new AssertFailedException("The record did not copy.");
            candidate.Title = ByThePage;
            int started = 0;
            session.StateChanged += (_, _) => started += session.IsWorking ? 1 : 0;
            using var held = new HeldWork(session);
            Task<ManuscriptSaveResult> pageSave = session.SaveManuscriptAsync(candidate, new LibraryChanges(), CancellationToken.None);
            held.WaitUntilHeld();

            using var calling = new ManualResetEventSlim();
            Thread releaser = ReleaseOnceBlocked(held, Thread.CurrentThread, calling, _ => { });
            calling.Set();
            Assert.IsFalse(PlatformClose(board.Window, WindowCloseReason.OSShutdown), "The shutdown's close was refused.");
            Assert.IsTrue(releaser.Join(TimeSpan.FromSeconds(30)), "The releasing thread did not end.");
            Assert.IsTrue(BoardWindow.WaitFor(() => pageSave.IsCompleted, s_limit), "The page save's own end did not run afterwards.");
            return (started, board.Shell.ShutdownEndedSave, board.Shell.ShutdownRetry, pageSave.GetAwaiter().GetResult().Outcome, session.SaveFailed, session.IsWorking);
        });

        Assert.AreEqual(1, starts, "A retry started over the page save.");
        Assert.IsNull(ended, "The shutdown ended the page save.");
        Assert.AreEqual(SaveOutcomeKind.Refused, retry, "The retry ran over the page save.");
        Assert.AreEqual(goesThrough ? ManuscriptSaveOutcome.Saved : ManuscriptSaveOutcome.Failed, page);
        Assert.AreEqual(!goesThrough, failedAfter, "SaveFailed after the page save's own end.");
        Assert.IsFalse(workingAfter);
        using DiskLibrarySession again = ReadBack();
        Assert.AreEqual(goesThrough ? ByThePage : original, again.Manuscripts[0].Title, "The file read back.");
    }

    // A page save that goes through after a failed library save clears
    // SaveFailed, so the standing warning goes and a close asks nothing
    // (design W-11, section 9 item 4; today's SaveManuscripts clears the
    // flag for every good save, Form1.vb:1623).
    [TestMethod]
    public void AGoodPageSaveWithdrawsTheStandingWarning()
    {
        using DiskLibrarySession session = OpenExample();
        string blocker = BlockTheSave();

        (string[] afterFailure, ManuscriptSaveOutcome page, string[] afterPage, bool failedAfter, bool closed) = Headless.Run(() =>
        {
            ShellViewModel shell = App.CreateShell(session);
            var dialogs = new ScriptedDialogs();
            shell.WindowDialogs = dialogs;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(shell, session).Kind);
            string[] shownAfterFailure = [.. shell.NoticeStrip.StandingNotices.Select(notice => notice.Key)];

            Directory.Delete(blocker);
            Manuscript candidate = JsonSerializer.Deserialize<Manuscript>(JsonSerializer.Serialize(session.Manuscripts[0]))
                ?? throw new AssertFailedException("The record did not copy.");
            candidate.Title = "Saved by the page";
            Task<ManuscriptSaveResult> pageSave = session.SaveManuscriptAsync(candidate, new LibraryChanges(), CancellationToken.None);
            Assert.IsTrue(BoardWindow.WaitFor(() => pageSave.IsCompleted, s_limit), "The page save did not end.");
            Dispatcher.UIThread.RunJobs();
            string[] shownAfterPage = [.. shell.NoticeStrip.StandingNotices.Select(notice => notice.Key)];
            bool closes = Close(shell);
            Assert.IsEmpty(dialogs.Asked, "A close after the good page save asked to save again.");
            return (shownAfterFailure, pageSave.GetAwaiter().GetResult().Outcome, shownAfterPage, session.SaveFailed, closes);
        });

        CollectionAssert.Contains(afterFailure, LibrarySaveReport.FailedNoticeKey, "No standing warning after the failed library save.");
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, page);
        Assert.IsFalse(failedAfter, "The good page save did not clear SaveFailed.");
        CollectionAssert.DoesNotContain(afterPage, LibrarySaveReport.FailedNoticeKey, "The good page save did not withdraw the standing warning.");
        Assert.IsTrue(closed, "The close after the good page save was refused.");
    }

    // The manuscript page's own save says today's lines (Form1.vb:1625-1656;
    // the save-in-the-window review's point 4): "Saved locally - h:mm tt"
    // with the save's warning, and the failure box's words with the message
    // as one line (map row 26).
    [TestMethod]
    public async Task ThePageSaveSaysTodaysLines()
    {
        using var clock = new FixedClock(new DateTimeOffset(2031, 7, 4, 9, 15, 0, TimeSpan.Zero));
        Manuscript paper = Papers.Paper("A Study of Lines");
        var store = new FakeManuscriptStore([paper]);
        var notices = new NoticeLog();
        var frame = new ManuscriptEditorViewModel(store, notices, new ScriptedInteractions(), new ManualDebouncer(), []);
        Assert.IsTrue(frame.Open(paper.Id));
        var title = new TypedText(frame.Copy, TypedField.Title);

        title.Text = "First";
        store.Results.Enqueue(ManuscriptSaveResult.SavedWith("A file in use kept its folder."));
        Assert.IsTrue(await frame.SaveAsync());
        title.Text = "Second";
        store.Results.Enqueue(ManuscriptSaveResult.Failed("The disk is full.", authorLibraryWritten: false));
        Assert.IsFalse(await frame.SaveAsync());

        CollectionAssert.AreEqual(
            new[]
            {
                "Saved locally - " + clock.Local.ToString("h:mm tt", CultureInfo.CurrentCulture) + ". A file in use kept its folder.",
                "PaperRoute could not save your data: The disk is full.",
            },
            notices.Notices);
    }

    // Every library save of the app goes through LibrarySaveReport, so each
    // shows its line (design W-10; the save-in-the-window review's point 5):
    // a call of the session's SaveAsync (the one with a token) appears only
    // in the report, in the session itself (the page's retry of the library
    // save) and in the shell's shutdown retry; FinishWorkForShutdown only in
    // the session and the shell's close step. A source scan of the app's own
    // code; comments and string literals are skipped.
    [TestMethod]
    public void EveryLibrarySaveGoesThroughTheReport()
    {
        var saveAllowed = new Dictionary<string, string>(StringComparer.Ordinal)
        {
            ["PaperRoute.ViewModels/Shell/LibrarySaveReport.cs"] = "the one helper every writer calls",
            ["PaperRoute.ViewModels/Session/ILibrarySession.cs"] = "the member itself",
            ["PaperRoute.ViewModels/Session/DiskLibrarySession.cs"] = "the member, and the page's retry of the library save through it",
            ["PaperRoute.ViewModels/ShellViewModel.cs"] = "the shutdown's one retry, which shows nothing",
        };
        string[] finishAllowed =
        [
            "PaperRoute.ViewModels/Session/ILibrarySession.cs",
            "PaperRoute.ViewModels/Session/DiskLibrarySession.cs",
            "PaperRoute.ViewModels/ShellViewModel.cs",
        ];
        // The journal library's save (#431, JOURNALS) is a library save too.
        var save = new Regex(@"\b(?:SaveAsync|SaveAuthorLibraryAsync)\s*\(\s*[^\s)]", RegexOptions.CultureInvariant);
        var finish = new Regex(@"\bFinishWorkForShutdown\s*\(", RegexOptions.CultureInvariant);
        string root = ReleaseMatrix.RepositoryRoot();
        var found = new List<string>();
        int read = 0;
        foreach (string project in new[] { "PaperRoute.ViewModels", "PaperRoute.Desktop" })
        {
            foreach (string file in Directory.EnumerateFiles(Path.Combine(root, project), "*.cs", SearchOption.AllDirectories))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                if (relative.Contains("/bin/", StringComparison.Ordinal) || relative.Contains("/obj/", StringComparison.Ordinal))
                {
                    continue;
                }

                read++;
                string text = Regex.Replace(
                    Regex.Replace(File.ReadAllText(file), "\"(?:\\\\.|[^\"\\\\])*\"", "\"\"", RegexOptions.CultureInvariant),
                    "//[^\n]*",
                    string.Empty,
                    RegexOptions.CultureInvariant);
                if (!saveAllowed.ContainsKey(relative))
                {
                    found.AddRange(save.Matches(text).Select(match => $"{relative}: the session's SaveAsync called outside LibrarySaveReport"));
                }

                if (!finishAllowed.Contains(relative))
                {
                    found.AddRange(finish.Matches(text).Select(match => $"{relative}: FinishWorkForShutdown called outside the shell's close step"));
                }
            }
        }

        Assert.IsGreaterThan(50, read, "The scan read too few of the app's files.");
        foreach (string file in saveAllowed.Keys)
        {
            Assert.IsTrue(File.Exists(Path.Combine(root, file)), $"An allowed file no longer exists: {file}.");
        }

        Assert.IsEmpty(found, "A library save that shows no line, or a shutdown's end outside the close step:\n" + string.Join("\n", found));
    }

    // The example over a temporary copy, loaded.
    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The load was refused.");
        return session;
    }

    // A new session over the same folders, loaded: what the disk holds.
    private DiskLibrarySession ReadBack()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The read back was refused.");
        return session;
    }

    // A folder where the save writes its temporary file: the save fails
    // before it replaces manuscripts.json (LibrarySaveTests.BlockTheSave).
    private string BlockTheSave()
    {
        string blocker = Path.Combine(_root, "data", "manuscripts.tmp");
        Directory.CreateDirectory(blocker);
        return blocker;
    }

    // A save through the report, not held, run to its end. Call inside
    // Headless.Run.
    private static SaveOutcome SaveThroughTheReport(ShellViewModel shell, ILibrarySession session)
    {
        Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, shell, CancellationToken.None);
        Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, s_limit), "The save did not end.");
        Dispatcher.UIThread.RunJobs();
        return save.GetAwaiter().GetResult();
    }

    // The shell's ordinary close step, run to its end. Call inside
    // Headless.Run.
    private static bool Close(ShellViewModel shell)
    {
        Task<bool> close = shell.CloseAsync(CloseKind.Ordinary).AsTask();
        Assert.IsTrue(BoardWindow.WaitFor(() => close.IsCompleted, s_limit), "The close step did not end.");
        return close.GetAwaiter().GetResult();
    }

    // The question window the main window owns, once it shows.
    private static Window WaitForQuestion(Window owner)
    {
        Assert.IsTrue(BoardWindow.WaitFor(() => owner.OwnedWindows.Any(owned => owned.IsVisible), s_limit), "No question showed.");
        return owner.OwnedWindows.First(owned => owned.IsVisible);
    }

    // The platform's close request as a session end reaches the window (not
    // programmatic): Window.HandleClosing, which Avalonia keeps to itself,
    // reached by reflection, as LibrarySaveWindowTests does. True when the
    // close was refused.
    private static bool PlatformClose(Window window, WindowCloseReason reason)
    {
        MethodInfo handler = typeof(Window).GetMethod("HandleClosing", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(WindowCloseReason)])
            ?? throw new AssertFailedException("Window has no HandleClosing(WindowCloseReason).");
        return handler.Invoke(window, [reason]) is true;
    }

    // A thread of the test's own that releases the held work once the
    // interface thread is blocked after calling is set, and says whether it
    // saw it blocked.
    private static Thread ReleaseOnceBlocked(HeldWork held, Thread ui, ManualResetEventSlim calling, Action<bool> seen)
    {
        using var started = new ManualResetEventSlim();
        var releaser = new Thread(() =>
        {
            started.Set();
            calling.Wait();
            var limit = Stopwatch.StartNew();
            while ((ui.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0 && limit.Elapsed < TimeSpan.FromSeconds(30))
            {
                Thread.Yield();
            }

            seen((ui.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0);
            held.Release();
        })
        { IsBackground = true, Name = "Save again test releaser" };
        releaser.Start();
        Assert.IsTrue(started.Wait(TimeSpan.FromSeconds(30)), "The releasing thread did not start.");
        return releaser;
    }

    // Waits, from another thread, until the interface thread is blocked;
    // false if it was not within the limit.
    private static bool WaitUntilBlocked(Thread ui)
    {
        var limit = Stopwatch.StartNew();
        while ((ui.ThreadState & System.Threading.ThreadState.WaitSleepJoin) == 0 && limit.Elapsed < TimeSpan.FromSeconds(30))
        {
            Thread.Yield();
        }

        return (ui.ThreadState & System.Threading.ThreadState.WaitSleepJoin) != 0;
    }

    // The app's shell with the test's page shown, reached through the
    // navigator, as LibrarySaveWindowTests shows one.
    private static ShellViewModel ShellShowing(ILibrarySession session, FakePage page)
    {
        ShellViewModel shell = App.CreateShell(
            session,
            new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == page.Key ? row with { Make = _ => page } : row)));
        Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(page.Key)).GetAwaiter().GetResult(), "The navigator did not leave the Board for the test's page.");
        return shell;
    }

    // The window's dialogs answered by the test: each question is kept as
    // asked and answered by Answer (Cancel unless a test says otherwise).
    private sealed class ScriptedDialogs : IWindowDialogs
    {
        public List<WindowQuestion> Asked { get; } = [];

        public Func<WindowQuestion, Task<int>> Answer { get; set; } = question => Task.FromResult(question.CancelChoice);

        public Task<int> AskAsync(WindowQuestion question)
        {
            Asked.Add(question);
            return Answer(question);
        }
    }
}
