using System.Reflection;
using System.Runtime.InteropServices;
using Avalonia.Controls;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Updates;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.Desktop.Tests.Shell;

// The ways the app ends, on the joined code (wave 2's seams around the
// window). A person's close is SaveAgainTests' (CloseAfterAFailedSaveAsksFirst,
// TheSaveAgainQuestionIsTodays); the operating system's shutdown is
// SaveAgainTests' and LibrarySaveWindowTests'. Here: the ends that come
// through the app's lifetime, whose Shutdown closes the main window in code
// (ApplicationShutdown, programmatic, its refusal ignored), so the window's
// close step runs once more just before the forced exit: the restart after an
// update, the restart after a restore and a SIGTERM. Each must ask nothing
// there, and the person is asked about a failed save at most once. Saves run
// on a real DiskLibrarySession over a temporary copy of the example library;
// a failure comes from a folder in the way of the save's temporary file.
[TestClass]
public sealed class AppEndTests : StorageCheckedTests
{
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(60);

    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialAppEnd-" + Guid.NewGuid().ToString("N"));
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

    // The restart after an update, after a failed save: the page is asked
    // before the download and before the restart; "Save again before
    // closing?" is asked once, and No stands for the second close step; the
    // lifetime's close after the release is handed over asks nothing and
    // writes nothing.
    [TestMethod]
    public void TheUpdatesRestartAsksAboutAFailedSaveOnce()
    {
        using DiskLibrarySession session = OpenExample();
        BlockTheSave();
        var page = new FakePage(PageKey.Library);
        var dialogs = new AnsweringDialogs(1);

        (int asked, int pageAsked, bool closed, string[] steps, int starts) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            var window = new MainWindow { DataContext = shell };
            bool isClosed = false;
            window.Closed += (_, _) => isClosed = true;
            window.Show();
            shell.WindowDialogs = dialogs;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(shell, session).Kind);
            int started = 0;
            session.StateChanged += (_, _) => started += session.IsWorking ? 1 : 0;

            var updates = new FakeUpdates();
            UpdateOfferViewModel offer = shell.OfferUpdatesFrom(updates, () => LifetimeClose(window), WindowsChannel);
            Task check = offer.CheckAsync(interactive: false);
            Assert.IsTrue(BoardWindow.WaitFor(() => check.IsCompleted, s_limit), "The check did not end.");
            Task update = shell.UpdateCommand.ExecuteAsync(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => update.IsCompleted && isClosed, s_limit), "The update did not end the window.");
            Dispatcher.UIThread.RunJobs();
            return (dialogs.Asked.Count, page.LeaveQuestions, isClosed, updates.Steps.ToArray(), started);
        });

        CollectionAssert.AreEqual(new[] { "check", "download", "apply" }, steps);
        Assert.IsTrue(closed, "The window did not close after the release was handed over.");
        Assert.AreEqual(2, pageAsked, "The page is asked before the download and before the restart, and not by the lifetime's close.");
        Assert.AreEqual(1, asked, "\"Save again before closing?\" was asked more than once, or not at all.");
        Assert.AreEqual(0, starts, "The update's end saved the library after No.");
    }

    // An update that ends without its restart (the updater could not start)
    // leaves the window to the person: the next close asks about the failed
    // save again, though No was said for the update.
    [TestMethod]
    public void AnUpdateThatFailsLeavesTheSaveQuestionToTheNextClose()
    {
        using DiskLibrarySession session = OpenExample();
        BlockTheSave();
        var page = new FakePage(PageKey.Library);
        var dialogs = new AnsweringDialogs(1);

        (int afterUpdate, int afterClose, bool closes) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            shell.WindowDialogs = dialogs;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(shell, session).Kind);
            var updates = new FakeUpdates { ApplyFailure = new InvalidOperationException("The updater could not start.") };
            int ended = 0;
            UpdateOfferViewModel offer = shell.OfferUpdatesFrom(updates, () => ended++, WindowsChannel);
            Task check = offer.CheckAsync(interactive: false);
            Assert.IsTrue(BoardWindow.WaitFor(() => check.IsCompleted, s_limit), "The check did not end.");
            Task update = shell.UpdateCommand.ExecuteAsync(null);
            Assert.IsTrue(BoardWindow.WaitFor(() => update.IsCompleted, s_limit), "The update did not end.");
            Assert.AreEqual(0, ended, "The app ended though the release was not handed over.");
            Assert.IsFalse(shell.IsHandingOver, "A failed update left the window handing over.");
            int asked = dialogs.Asked.Count;
            Task<bool> close = shell.CloseAsync(CloseKind.Ordinary).AsTask();
            Assert.IsTrue(BoardWindow.WaitFor(() => close.IsCompleted, s_limit), "The close step did not end.");
            return (asked, dialogs.Asked.Count, close.GetAwaiter().GetResult());
        });

        Assert.AreEqual(1, afterUpdate, "The update asked about the failed save more than once.");
        Assert.AreEqual(2, afterClose, "The close after the failed update did not ask about the failed save.");
        Assert.IsTrue(closes, "No did not close.");
    }

    // The restart after a restore (Form1.ManuscriptPage.vb:1441-1446): once the
    // restore has gone through, what memory holds is the library it replaced,
    // so the window's close asks nothing, here after a restart that could not
    // start its replacement and a move to a page with a save question.
    [TestMethod]
    public async Task ARestoreThatWentThroughClosesWithoutAQuestion()
    {
        using var session = new ArchiveSession(LibraryKind.Own);
        var page = new FakePage(PageKey.Library);
        var dispatcher = new QueuedUiDispatcher();
        var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == page.Key ? row with { Make = _ => page } : row));
        var shell = new ShellViewModel(session, new BoardViewModel(session, new ManualDebouncer(), dispatcher), catalog, dispatcher, new ManualDebouncer())
        {
            WindowDialogs = new PaperRoute.Desktop.Tests.ImportExport.ScriptedDialogs(),
        };
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.ImportExport)));
        var importExport = (ImportExportViewModel)shell.CurrentPage;
        importExport.Restart = new RestoreRestart(new HandOver(new FakeRelauncher { Refuse = "No program." }), [], () => { });
        Assert.IsFalse(shell.IsHandingOver, "The window hands over before a restore.");

        await importExport.RestoreCommand.ExecuteAsync(null);
        dispatcher.RunAll();
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Library)), "The page with a question did not show.");
        ValueTask<bool> close = shell.CloseAsync(CloseKind.Ordinary);

        Assert.IsTrue(shell.IsHandingOver, "The restore that went through did not hand over.");
        Assert.IsTrue(close.IsCompletedSuccessfully && close.Result, "The close after a restore did not go through at once.");
        Assert.AreEqual(0, page.LeaveQuestions, "The close after a restore asked the page.");
    }

    // A SIGTERM after a failed save (ERRORS' signal path): the shell's
    // shutdown close tries the save once and asks nothing; the app's end
    // then closes the window through the lifetime, whose close step asks
    // nothing either, and the window closes once.
    [TestMethod]
    public void ASigtermAfterAFailedSaveAsksNothingAndTriesTheSaveOnce()
    {
        using DiskLibrarySession session = OpenExample();
        BlockTheSave();
        var page = new FakePage(PageKey.Library) { AllowsLeave = false };
        var dialogs = new AnsweringDialogs(0);
        TextWriter standardError = Console.Error;
        using var error = new StringWriter(System.Globalization.CultureInfo.InvariantCulture);

        (bool done, int closes, int asked, int pageAsked, int starts, SaveOutcomeKind? retry, int[] ends) = Headless.Run(() =>
        {
            ShellViewModel shell = ShellShowing(session, page);
            var window = new MainWindow { DataContext = shell };
            int closed = 0;
            window.Closed += (_, _) => closed++;
            window.Show();
            shell.WindowDialogs = dialogs;
            Assert.AreEqual(SaveOutcomeKind.Failed, SaveThroughTheReport(shell, session).Kind);
            int started = 0;
            session.StateChanged += (_, _) => started += session.IsWorking ? 1 : 0;
            var ended = new List<int>();
            using var errors = new InterfaceErrors(() => window, code =>
            {
                ended.Add(code);
                LifetimeClose(window);
            });
            Console.SetError(error);
            Task end;
            try
            {
                end = errors.CloseAsAShutdownAsync(shell);
                Assert.IsTrue(BoardWindow.WaitFor(() => end.IsCompleted, s_limit), "The SIGTERM's close did not end.");
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                Console.SetError(standardError);
            }

            return (end.IsCompletedSuccessfully, closed, dialogs.Asked.Count, page.LeaveQuestions, started, shell.ShutdownRetry, ended.ToArray());
        });

        Assert.IsTrue(done, "The SIGTERM's close failed.");
        Assert.AreEqual(1, closes, "The window did not close once.");
        Assert.AreEqual((0, 0), (asked, pageAsked), "The SIGTERM's end asked a question.");
        Assert.AreEqual(1, starts, "The failed save was not tried exactly once.");
        Assert.AreEqual(SaveOutcomeKind.Failed, retry);
        CollectionAssert.AreEqual(new[] { 0 }, ends, "The app was not ended once, with 0.");
    }

    // The channel of a track on Windows, the row every runner has.
    private static string? WindowsChannel(AppUpdateChannel track) => ReleaseChannels.For(OSPlatform.Windows, Architecture.X64, track);

    // The app lifetime's Shutdown as it reaches the main window: its close in
    // code for the application's end, whose refusal is ignored
    // (ClassicDesktopStyleApplicationLifetime.DoShutdown with force).
    // Avalonia keeps Window.CloseCore to itself, so it is reached by
    // reflection.
    private static void LifetimeClose(Window window)
    {
        MethodInfo close = typeof(Window).GetMethod("CloseCore", BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, [typeof(WindowCloseReason), typeof(bool), typeof(bool)])
            ?? throw new AssertFailedException("Window has no CloseCore(WindowCloseReason, bool, bool).");
        _ = close.Invoke(window, [WindowCloseReason.ApplicationShutdown, true, true]);
    }

    // The example over a temporary copy, loaded.
    private DiskLibrarySession OpenExample()
    {
        LargeLibraryFixture.WriteExample(_root);
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The load was refused.");
        return session;
    }

    // A folder where the save writes its temporary file: the save fails
    // before it replaces manuscripts.json (LibrarySaveTests.BlockTheSave).
    private void BlockTheSave() => Directory.CreateDirectory(Path.Combine(_root, "data", "manuscripts.tmp"));

    // A save through the report, not held, run to its end. Call inside
    // Headless.Run.
    private static SaveOutcome SaveThroughTheReport(ShellViewModel shell, ILibrarySession session)
    {
        Task<SaveOutcome> save = LibrarySaveReport.SaveAndReportAsync(session, shell, CancellationToken.None);
        Assert.IsTrue(BoardWindow.WaitFor(() => save.IsCompleted, s_limit), "The save did not end.");
        Dispatcher.UIThread.RunJobs();
        return save.GetAwaiter().GetResult();
    }

    // The app's shell with the test's page shown, reached through the
    // navigator, as SaveAgainTests shows one.
    private static ShellViewModel ShellShowing(ILibrarySession session, FakePage page)
    {
        ShellViewModel shell = App.CreateShell(
            session,
            new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == page.Key ? row with { Make = _ => page } : row)));
        Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(page.Key)).GetAwaiter().GetResult(), "The navigator did not leave the Board for the test's page.");
        return shell;
    }

    // The window's dialogs, answering every question with one choice and
    // keeping each as asked.
    private sealed class AnsweringDialogs(int answer) : IWindowDialogs
    {
        public List<WindowQuestion> Asked { get; } = [];

        public Task<int> AskAsync(WindowQuestion question)
        {
            Asked.Add(question);
            return Task.FromResult(answer);
        }
    }
}
