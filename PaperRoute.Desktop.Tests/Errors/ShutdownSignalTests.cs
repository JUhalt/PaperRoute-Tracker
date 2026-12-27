using System.Diagnostics;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Errors;

// SIGTERM on Linux and macOS closes PaperRoute as a shutdown (start-up design
// 2.3; build 6 E1). The signal test runs on Linux and on both Mac runners;
// Windows sends programs no SIGTERM, so there it checks that nothing is
// registered and returns (CI refuses a skipped test). The close itself, the
// shell's shutdown close, the draft and the end, is tested headless.
[TestClass]
public sealed class ShutdownSignalTests : StorageCheckedTests
{
    // A bound on a wait that only a failure reaches.
    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    // A real SIGTERM, sent to this process by kill, reaches the app's close
    // through start-up's registration, and the default ending is held: the
    // test host is still running to see it.
    [TestMethod]
    public void ASigtermClosesAsAShutdown()
    {
        if (!ShutdownSignals.ListensHere)
        {
            Assert.IsTrue(OperatingSystem.IsWindows(), "Only Windows has no SIGTERM to listen for.");
            return;
        }

        ShutdownSignals.ListenForThisProcess();
        using var closed = new ManualResetEventSlim();
        using (ShutdownSignals.CloseWith(() =>
        {
            closed.Set();
            return true;
        }))
        {
            using Process kill = Process.Start(new ProcessStartInfo("kill", ["-TERM", Environment.ProcessId.ToString(System.Globalization.CultureInfo.InvariantCulture)]) { UseShellExecute = false })
                ?? throw new AssertFailedException("kill did not start.");
            Assert.IsTrue(kill.WaitForExit(s_limit), "kill ended.");
            Assert.AreEqual(0, kill.ExitCode, "kill sent the signal.");
            Assert.IsTrue(closed.Wait(s_limit), "The SIGTERM reached the app's close.");
        }
    }

    // The close a SIGTERM runs: the shell's shutdown close, which asks
    // nothing; the page's draft with the shutdown's reason; the app's end
    // with 0. No report, no window.
    [TestMethod]
    public void TheSigtermCloseAsksNothingWritesTheDraftAndEnds()
    {
        string root = Path.Combine(Path.GetTempPath(), "PaperRoute-SigtermTest-" + Guid.NewGuid().ToString("N"));
        string data = Path.Combine(root, "data");
        Directory.CreateDirectory(data);
        try
        {
            var page = new UnsavedTestPage(Guid.NewGuid(), "Paper X");
            var reports = new RecordingReports();
            var ended = new List<int>();
            (bool done, int owned) = Headless.Run(() =>
            {
                using var session = new MemorySession([], Papers.Today) { IsReadOnly = false };
                BoardWindow board = BoardWindow.Show(session);
                using var errors = new InterfaceErrors(() => board.Window, ended.Add);
                var drafts = new RecoveryDrafts(data);
                errors.HookOn(reports, () => new ErrorScene(session, page, data, drafts));
                Task close = errors.CloseAsAShutdownAsync(board.Shell);
                bool finished = BoardWindow.WaitFor(() => close.IsCompleted, s_limit);
                int windows = board.Window.OwnedWindows.Count;
                board.Window.Close();
                return (finished && close.IsCompletedSuccessfully, windows);
            });

            Assert.IsTrue(done, "The close ended.");
            Assert.AreEqual(0, owned, "Nothing was asked.");
            CollectionAssert.AreEqual(new[] { 0 }, ended.ToArray(), "The app ended with 0, once.");
            CollectionAssert.AreEqual(new[] { RecoveryReasons.Shutdown }, page.Reasons.ToArray(), "The page's draft, with the shutdown's reason.");
            Assert.IsEmpty(reports.Written, "A shutdown is no error.");
            Assert.IsTrue(File.Exists(Path.Combine(data, "recovery", "manuscript-page-draft.json")), "The draft is where today's app writes it.");
            Assert.AreEqual("PaperRoute closed for the system's session end (SIGTERM).", ShutdownSignals.ClosedLine);
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
            }
            catch (IOException)
            {
                // Left in the temporary folder.
            }
        }
    }

    // What a SIGTERM finds decides the ending: with no window to close (none
    // given, or one that answers false before the main window shows) or a
    // close that throws, the process ends as before; a close taken on holds
    // the ending. Asked without a signal, which would end the test host.
    [TestMethod]
    public void WhatASigtermFindsDecidesTheEnding()
    {
        Assert.IsFalse(ShutdownSignals.TakesTheClose(), "Nothing to close.");
        using (ShutdownSignals.CloseWith(() => false))
        {
            Assert.IsFalse(ShutdownSignals.TakesTheClose(), "No main window yet.");
        }

        using (ShutdownSignals.CloseWith(() => throw new InvalidOperationException("broken")))
        {
            Assert.IsFalse(ShutdownSignals.TakesTheClose(), "A close that throws.");
        }

        IDisposable taken = ShutdownSignals.CloseWith(() => true);
        Assert.IsTrue(ShutdownSignals.TakesTheClose());
        taken.Dispose();
        Assert.IsFalse(ShutdownSignals.TakesTheClose(), "Let go: the window has closed.");
        Assert.AreEqual(TimeSpan.FromSeconds(5), ShutdownSignals.Limit);
        Assert.AreEqual(143, ShutdownSignals.ExitCodeAfterLimit);
    }
}
