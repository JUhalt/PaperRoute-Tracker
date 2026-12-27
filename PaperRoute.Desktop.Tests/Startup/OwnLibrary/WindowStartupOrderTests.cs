using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Startup.OwnLibrary;

// Start-up's whole order (start-up design 2.4, build 6 W1a): steps 0 to 7
// from StartupSequence, the app's steps 8 to 13 from WindowStartup inside
// step 7, then the end, read from the calls a recording stand-in got. A
// plain start and the example differ only in the last slots: the example
// window neither reminds nor checks for updates (Form1.vb:232-241).
[TestClass]
public sealed class WindowStartupOrderTests
{
    private static readonly string[] s_beforeTheApp =
        ["openssl", "options", "platform", "session", "data-root", "error-reports", "single-instance", "avalonia"];

    private static readonly string[] s_windowSteps =
        ["ui-errors", "storage", "come-forward", "main-window", "recovery-offer", "settings-warning"];

    private static readonly string[] s_theEnd = ["release-hold", "end-session"];

    [TestMethod]
    [DataRow("", DisplayName = "a plain start")]
    [DataRow("--example", DisplayName = "--example")]
    public void TheStartupOrderIsTodays(string commandLine)
    {
        bool example = commandLine.Length > 0;
        var steps = new RecordingStart(example);

        int exit = StartupSequence.Run(commandLine.Length == 0 ? [] : [commandLine], steps);

        string[] slots = example ? [] : ["reminder", "update-check"];
        CollectionAssert.AreEqual(
            new string[][] { s_beforeTheApp, s_windowSteps, slots, s_theEnd }.SelectMany(part => part).ToArray(),
            steps.Calls.ToArray(),
            "Start-up must keep today's order (Program.vb:31-138; Form1.vb:161-243): the storage step before the library is read, " +
            "the come-forward listener before the window, the window before the after-render slots, and for the example no reminder or update check. " +
            $"Calls: {string.Join(", ", steps.Calls)}");
        Assert.AreEqual(0, exit, "The exit code is the app's.");
    }

    // A storage failure closed without a recovery ends start-up at step 9:
    // no listener, no window, exit code 0 (Program.vb:110-115).
    [TestMethod]
    public void AStorageFailureClosedEndsStartupBeforeAnyWindow()
    {
        var steps = new RecordingStart(example: false) { StoragePasses = false };

        StartupSequence.Run([], steps);

        CollectionAssert.AreEqual(
            new string[][] { s_beforeTheApp, ["ui-errors", "storage", "end-startup 0"], s_theEnd }.SelectMany(part => part).ToArray(),
            steps.Calls.ToArray(),
            $"Calls: {string.Join(", ", steps.Calls)}");
    }

    // A library that cannot be read, its failure closed without a recovery,
    // ends start-up at step 12 with no window shown (Form1.vb:1412-1453,
    // EndFailedStartup).
    [TestMethod]
    public void ALibraryFailureClosedEndsStartupWithNoWindow()
    {
        var steps = new RecordingStart(example: false) { WindowShows = false };

        StartupSequence.Run([], steps);

        CollectionAssert.AreEqual(
            new string[][] { s_beforeTheApp, ["ui-errors", "storage", "come-forward", "main-window", "end-startup 0"], s_theEnd }.SelectMany(part => part).ToArray(),
            steps.Calls.ToArray(),
            $"Calls: {string.Join(", ", steps.Calls)}");
    }

    // Every step of start-up as one recording stand-in: StartupSequence's
    // steps, and at step 7 the app's window steps run through WindowStartup
    // to their end. Nothing here touches storage, the system or a window.
    private sealed class RecordingStart(bool example) : IStartupSteps, IWindowStartupSteps
    {
        private readonly List<string> _calls = [];

        public IReadOnlyList<string> Calls => _calls;

        public bool StoragePasses { get; init; } = true;

        public bool WindowShows { get; init; } = true;

        public bool LacksOpenSsl() => Record("openssl", false);

        public StartupMode? ReadOptions(IReadOnlyList<string> args) => Record("options", (StartupMode?)StartupMode.Person);

        public void RegisterPlatform() => Record("platform");

        public void BeginSession() => Record("session");

        public string FindDataRoot() => Record("data-root", FakeStartupSteps.FakeDataRoot);

        public void HookErrorReports() => Record("error-reports");

        public IDisposable? TryHold(string dataRoot) => Record<IDisposable?>("single-instance", new Release(this));

        public bool AskToComeForward(string dataRoot, TimeSpan limit) => Record("ask-to-come-forward", true);

        public int RunApp()
        {
            Record("avalonia");
            Task<bool> run = WindowStartup.RunAsync(this, example);
            Assert.IsTrue(run.IsCompleted, "The recording steps answer at once, so the window steps end inside step 7.");
            return 0;
        }

        public void EndSession() => Record("end-session");

        public void NoWindowMessage(string text) => Record("no-window-message");

        public void HookInterfaceErrors() => Record("ui-errors");

        public Task<StorageReady?> PrepareStorageAsync() =>
            Task.FromResult(Record("storage", StoragePasses ? new StorageReady() : null));

        public void ListenForComeForward() => Record("come-forward");

        public Task<bool> ShowMainWindowAsync(StorageReady ready) => Task.FromResult(Record("main-window", WindowShows));

        public void OfferRecoveryDrafts() => Record("recovery-offer");

        public void WarnOfUnreadSettings() => Record("settings-warning");

        public void ShowReminder() => Record("reminder");

        public void CheckForUpdates() => Record("update-check");

        public void EndStartup(int exitCode) => Record("end-startup " + exitCode);

        private void Record(string name) => _calls.Add(name);

        private T Record<T>(string name, T answer)
        {
            _calls.Add(name);
            return answer;
        }

        private sealed class Release(RecordingStart steps) : IDisposable
        {
            public void Dispose() => steps.Record("release-hold");
        }
    }
}
