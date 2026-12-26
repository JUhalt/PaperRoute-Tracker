using System.Runtime.InteropServices;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Settings;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Updates;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Updates;
using Velopack;

namespace PaperRoute.Desktop.Tests.Updates;

// The update offer (#435, build 20, UPDATENOTICE): today's UpdateService with
// UpdatePromptForm and UpdateProgressForm, made a notice in the strip. The
// offer is driven through a fake updater (FakeUpdates), so no test reaches
// the network; the GitHub updater is built for each track and driven over
// U1's update source held in memory (RecordingSource), never GitHub. The
// window's close step is the shell's own, over a page whose leave guard
// stands for the save question. The views are shown headlessly over the
// example library in a temporary folder of the test's own.
[TestClass]
public sealed class UpdateNoticeTests : StorageCheckedTests
{
    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialUpdateNotice-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    // The gate is process-wide: a test that turned the update check off
    // leaves it as a new library's settings have it.
    [TestCleanup]
    public void ResetTheGateAndDeleteRoot()
    {
        _ = new OnlineGate(new MemorySession([], Papers.Today));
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

    // ---- The offer ----

    // A newer release on the person's channel: the notice with today's title
    // and version lines, and What's new, Download & Restart and Later; the
    // check asked for the channel saved; Download & Restart can run.
    [TestMethod]
    public void ANewerReleaseIsOfferedWithItsThreeButtons()
    {
        var harness = new OfferHarness();
        harness.Session.Settings.UpdateChannel = AppUpdateChannel.Preview;

        Run(harness.Offer.CheckAsync(interactive: false));

        StandingNotice notice = harness.Notice() ?? throw new AssertFailedException("No update notice is shown.");
        Assert.AreEqual("A new PaperRoute update is ready. Current: 1.1.0 → Available: 1.2.0. Update channel: Preview.", notice.Text);
        Assert.AreEqual(NoticeKind.Info, notice.Kind);
        CollectionAssert.AreEqual(new[] { "What's new", "Download & Restart", "Later" }, notice.Actions.Select(action => action.Label).ToArray());
        Assert.AreSame(harness.Shell.UpdateCommand, notice.Actions[1].Command, "Download & Restart runs the shell's UpdateCommand, the save question's site.");
        CollectionAssert.AreEqual(new[] { AppUpdateChannel.Preview }, harness.Updates.Checks);
        Assert.IsTrue(harness.Shell.UpdateCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, harness.Offer.CheckResult, "The automatic check writes no result line.");
    }

    // Later withdraws the notice, and Download & Restart can no longer run.
    [TestMethod]
    public void LaterWithdrawsTheOffer()
    {
        var harness = new OfferHarness();
        Run(harness.Offer.CheckAsync(interactive: true));
        StandingNotice notice = harness.Notice() ?? throw new AssertFailedException("No update notice is shown.");

        notice.Actions.Single(action => action.Label == "Later").Command.Execute(null);

        Assert.IsNull(harness.Notice(), "Later left the notice in the strip.");
        Assert.IsNull(harness.Offer.Offered);
        Assert.IsFalse(harness.Shell.UpdateCommand.CanExecute(null));
        Assert.IsEmpty(harness.Updates.Steps.Where(step => step != "check"), "Later downloaded something.");
    }

    // The save question's site "The update offer" (PageGuardSites): Download
    // & Restart runs the window's close step first, which asks the page
    // shown; a refusal downloads nothing and keeps the offer. Accepted, the
    // page is asked before the download and again before the restart, and
    // only then is the release applied and the app ended.
    [TestMethod]
    public void TheUpdateOfferAsksAboutUnsavedChanges()
    {
        var harness = new OfferHarness();
        harness.ShowThePage();
        Run(harness.Offer.CheckAsync(interactive: false));
        harness.Page.AllowsLeave = false;

        Run(harness.Shell.UpdateCommand.ExecuteAsync(null));

        Assert.AreEqual(1, harness.Page.LeaveQuestions, "The page was not asked before the update.");
        CollectionAssert.AreEqual(new[] { "check" }, harness.Updates.Steps, "A refused close step still downloaded.");
        Assert.AreEqual(0, harness.ShutDowns);
        Assert.IsNotNull(harness.Offer.Offered, "A refused close step withdrew the offer.");
        CollectionAssert.AreEqual(new[] { "What's new", "Download & Restart", "Later" }, harness.Notice()!.Actions.Select(action => action.Label).ToArray());

        harness.Page.AllowsLeave = true;
        harness.Updates.WhenDownloading = () => harness.Updates.Steps.Add($"asked {harness.Page.LeaveQuestions}");
        Run(harness.Shell.UpdateCommand.ExecuteAsync(null));

        CollectionAssert.AreEqual(new[] { "check", "download", "asked 2", "apply" }, harness.Updates.Steps);
        Assert.AreEqual(3, harness.Page.LeaveQuestions, "The page was not asked again before the restart.");
        Assert.AreEqual(1, harness.ShutDowns, "The app did not end after the release was handed over.");
    }

    // A close step refused before the restart keeps the downloaded offer, so
    // it can be taken later; nothing is applied.
    [TestMethod]
    public void ARefusalBeforeTheRestartKeepsTheOffer()
    {
        var harness = new OfferHarness();
        harness.ShowThePage();
        Run(harness.Offer.CheckAsync(interactive: false));
        harness.Updates.WhenDownloading = () => harness.Page.AllowsLeave = false;

        Run(harness.Shell.UpdateCommand.ExecuteAsync(null));

        CollectionAssert.AreEqual(new[] { "check", "download" }, harness.Updates.Steps);
        Assert.AreEqual(0, harness.ShutDowns);
        Assert.IsNotNull(harness.Notice()?.Actions.SingleOrDefault(action => action.Label == "Download & Restart"), "The offer did not come back.");
    }

    // Library work that runs is waited for before the close step is run
    // (today's WaitForLibraryWorkAsync), so the step is not refused for it.
    [TestMethod]
    public void DownloadAndRestartWaitsForLibraryWork()
    {
        var harness = new OfferHarness();
        harness.ShowThePage();
        Run(harness.Offer.CheckAsync(interactive: false));
        harness.Session.IsWorking = true;

        Task update = harness.Shell.UpdateCommand.ExecuteAsync(null);

        Assert.AreEqual(0, harness.Page.LeaveQuestions, "The page was asked while library work ran.");
        Assert.IsFalse(update.IsCompleted);
        harness.Session.IsWorking = false;
        harness.Session.RaiseChanged();
        Assert.IsTrue(update.Wait(TimeSpan.FromSeconds(10)), "The update did not go on once the work ended.");
        Assert.AreEqual(2, harness.Page.LeaveQuestions);
        Assert.AreEqual(1, harness.ShutDowns);
    }

    // The progress in the notice, in today's words (UpdateProgressForm): the
    // preparing line, the download's whole percents as they come, then the
    // restart's line; the buttons are gone while it runs.
    [TestMethod]
    public void TheProgressShowsInTheNotice()
    {
        var harness = new OfferHarness();
        Run(harness.Offer.CheckAsync(interactive: false));
        var held = new TaskCompletionSource();
        harness.Updates.HeldDownload = held;
        var texts = new List<string>();
        var nextSteps = new List<string>();
        ((System.Collections.Specialized.INotifyCollectionChanged)harness.Shell.NoticeStrip.StandingNotices).CollectionChanged += (_, _) =>
        {
            if (harness.Notice() is { } shown)
            {
                texts.Add(shown.Text);
                if (shown.IsNextStep)
                {
                    nextSteps.Add(shown.Text[^4..].Trim());
                }
            }
        };

        Task update = harness.Offer.DownloadAndRestartAsync();
        Assert.IsFalse(harness.Shell.UpdateCommand.CanExecute(null), "Download & Restart can run again while an update runs.");
        Assert.IsFalse(harness.Offer.CheckForUpdatesCommand.CanExecute(null), "A check can run while an update runs.");
        Assert.IsEmpty(harness.Notice()!.Actions, "The progress notice has buttons.");
        harness.Updates.Progress!(12);
        harness.Updates.Progress!(45);
        harness.Updates.Progress!(45);
        harness.Updates.Progress!(140);
        harness.Dispatcher.RunAll();
        held.SetResult();
        Assert.IsTrue(update.Wait(TimeSpan.FromSeconds(10)));
        harness.Updates.Progress!(50);
        harness.Dispatcher.RunAll();

        CollectionAssert.AreEqual(
            new[]
            {
                "Installing PaperRoute 1.2.0: Preparing update...",
                "Installing PaperRoute 1.2.0: Downloading update... 0%",
                "Installing PaperRoute 1.2.0: Downloading update... 12%",
                "Installing PaperRoute 1.2.0: Downloading update... 45%",
                "Installing PaperRoute 1.2.0: Downloading update... 100%",
                "Installing PaperRoute 1.2.0: Installing update and restarting PaperRoute... 100%",
            },
            texts.Distinct().ToArray(),
            "The notices shown: " + string.Join(" | ", texts));
        CollectionAssert.AreEqual(new[] { "12%", "45%", "100%" }, nextSteps.Distinct().ToArray(), "A screen reader hears each step, not each percent (#442).");
        Assert.AreEqual(1, harness.ShutDowns);
    }

    // A check that was running when Download & Restart was taken, from
    // Settings while the offer showed, changes nothing shown when it ends:
    // the progress notice stays, neither withdrawn nor turned back into the
    // offer, and the update goes on to the restart.
    [TestMethod]
    public void ACheckEndingDuringAnUpdateLeavesItsNotice()
    {
        foreach (bool foundNothing in new[] { true, false })
        {
            var harness = new OfferHarness();
            Run(harness.Offer.CheckAsync(interactive: false));
            var check = new TaskCompletionSource<UpdateRelease?>();
            harness.Updates.HeldCheck = check;
            Task asked = harness.Offer.CheckAsync(interactive: true);
            var download = new TaskCompletionSource();
            harness.Updates.HeldDownload = download;
            Task update = harness.Offer.DownloadAndRestartAsync();

            check.SetResult(foundNothing ? null : new UpdateRelease("1.3.0", string.Empty));
            Run(asked);

            StandingNotice shown = harness.Notice() ?? throw new AssertFailedException($"Found nothing {foundNothing}: the check withdrew the progress notice.");
            Assert.AreEqual("Installing PaperRoute 1.2.0: Downloading update... 0%", shown.Text, $"Found nothing {foundNothing}.");
            Assert.IsEmpty(shown.Actions, $"Found nothing {foundNothing}: the offer's buttons came back while the update runs.");
            Assert.AreEqual(string.Empty, harness.Offer.CheckResult, $"Found nothing {foundNothing}.");

            download.SetResult();
            Run(update);
            Assert.AreEqual(1, harness.ShutDowns, $"Found nothing {foundNothing}: the update did not reach the restart.");
        }
    }

    // Once accepted, a failure is always shown, in today's words with the
    // step's own, in a Failure notice that Dismiss withdraws; a check that
    // fails says so only when the person asked for it.
    [TestMethod]
    public void AFailureIsShownInTodaysWords()
    {
        var harness = new OfferHarness();
        Run(harness.Offer.CheckAsync(interactive: false));
        harness.Updates.DownloadFailure = new UpdateStepException("PaperRoute couldn't reach GitHub. Check your internet connection and try again.");

        Run(harness.Offer.DownloadAndRestartAsync());

        StandingNotice failure = harness.Notice() ?? throw new AssertFailedException("The failure is not shown.");
        Assert.AreEqual("PaperRoute could not finish the update. PaperRoute couldn't reach GitHub. Check your internet connection and try again.", failure.Text);
        Assert.AreEqual(NoticeKind.Failure, failure.Kind);
        Assert.AreEqual(0, harness.ShutDowns);
        Assert.IsFalse(harness.Shell.UpdateCommand.CanExecute(null));
        failure.Actions.Single(action => action.Label == "Dismiss").Command.Execute(null);
        Assert.IsNull(harness.Notice());

        var silent = new OfferHarness();
        silent.Updates.CheckFailure = new UpdateStepException("GitHub did not answer.");
        Run(silent.Offer.CheckAsync(interactive: false));
        Assert.IsNull(silent.Notice(), "An automatic check that failed showed a notice.");
        Assert.AreEqual(string.Empty, silent.Offer.CheckResult);

        Run(silent.Offer.CheckAsync(interactive: true));
        Assert.AreEqual("PaperRoute could not complete the update check." + Environment.NewLine + Environment.NewLine + "GitHub did not answer.", silent.Offer.CheckResult);

        var applying = new OfferHarness();
        Run(applying.Offer.CheckAsync(interactive: false));
        applying.Updates.ApplyFailure = new InvalidOperationException("The updater could not start.");
        Run(applying.Offer.DownloadAndRestartAsync());
        Assert.AreEqual("PaperRoute could not finish the update. The updater could not start.", applying.Notice()?.Text);
        Assert.AreEqual(0, applying.ShutDowns, "The app ended though the release was not handed over.");
    }

    // No version older than this copy's, nor the same, is offered; a check
    // asked for says the copy is up to date, in today's words, and an offer
    // an earlier check showed goes.
    [TestMethod]
    public void NoOlderVersionIsOffered()
    {
        foreach (string version in new[] { "1.0.9", "1.1.0", "1.1.0-preview.3", "1.1" })
        {
            var harness = new OfferHarness();
            harness.Updates.Release = new UpdateRelease(version, string.Empty);
            Run(harness.Offer.CheckAsync(interactive: true));

            Assert.IsNull(harness.Notice(), $"{version} was offered to a copy at 1.1.0.");
            Assert.AreEqual("You're up to date." + Environment.NewLine + Environment.NewLine + "Current version: 1.1.0" + Environment.NewLine + "Channel: Stable",
                harness.Offer.CheckResult);
        }

        var later = new OfferHarness();
        Run(later.Offer.CheckAsync(interactive: false));
        Assert.IsNotNull(later.Notice());
        later.Updates.Release = null;
        Run(later.Offer.CheckAsync(interactive: false));
        Assert.IsNull(later.Notice(), "An offer stayed after a check found nothing newer.");

        Assert.IsTrue(ReleaseVersions.IsNewer("1.1.0", "1.1.0-preview.3"), "A release is newer than its prereleases.");
        Assert.IsTrue(ReleaseVersions.IsNewer("1.1.0-preview.10", "1.1.0-preview.9"), "Prerelease numbers compare as numbers.");
        Assert.IsTrue(ReleaseVersions.IsNewer("1.1.0-rc.1", "1.1.0-preview.9"));
        Assert.IsTrue(ReleaseVersions.IsNewer("1.2.0+abc", "1.1.9"), "Build metadata is ignored.");
        Assert.IsTrue(ReleaseVersions.IsNewer("1.0.0", "unknown"), "A developer build's version is older than any.");
        Assert.IsFalse(ReleaseVersions.IsNewer("1.2.0", "1.2.0+other"));
        Assert.IsFalse(ReleaseVersions.IsNewer("not a version", "1.0.0"));
        Assert.IsFalse(ReleaseVersions.IsNewer("1.1.0-preview.2", "1.1.0-preview.10"));
    }

    // A system with no row of ReleaseChannels (Linux on arm64) is offered
    // nothing and the updater is not asked; a check asked for says so.
    [TestMethod]
    public void NoOfferWhereReleaseChannelsHasNoRow()
    {
        var harness = new OfferHarness(channelOf: track => ReleaseChannels.For(OSPlatform.Linux, Architecture.Arm64, track));

        Run(harness.Offer.CheckAsync(interactive: false));
        Run(harness.Offer.CheckAtStartAsync());
        Assert.IsNull(harness.Notice());
        Assert.IsEmpty(harness.Updates.Checks, "The updater was asked on a system no release is built for.");

        Run(harness.Offer.CheckAsync(interactive: true));
        Assert.AreEqual("Updates aren't offered for this system.", harness.Offer.CheckResult);
        Assert.IsEmpty(harness.Updates.Checks);

        var linux = new OfferHarness(channelOf: track => ReleaseChannels.For(OSPlatform.Linux, Architecture.X64, track));
        Run(linux.Offer.CheckAsync(interactive: false));
        Assert.IsNotNull(linux.Notice(), "A system with a row was offered nothing.");
    }

    // Today's rules for the check after start (Form1.vb:232-239): only with
    // "Check for updates when PaperRoute starts" on, never in the example's
    // window; and silent about a copy no release installed and about the
    // update check being refused by the gate, which a check asked for says.
    [TestMethod]
    public void TheCheckAtStartKeepsTodaysRules()
    {
        var off = new OfferHarness();
        off.Session.Settings.CheckForUpdatesAutomatically = false;
        Run(off.Offer.CheckAtStartAsync());
        Assert.IsEmpty(off.Updates.Checks, "The setting is off, and the check ran.");

        var example = new OfferHarness(LibraryKind.Example);
        Run(example.Offer.CheckAtStartAsync());
        Assert.IsEmpty(example.Updates.Checks, "The example's window checked for updates.");
        Run(example.Offer.CheckAsync(interactive: true));
        Assert.IsNotNull(example.Notice(), "Check for Updates did not work in the example's window.");

        var own = new OfferHarness();
        Run(own.Offer.CheckAtStartAsync());
        Assert.IsNotNull(own.Notice(), "The check at start offered nothing.");

        var developer = new OfferHarness();
        developer.Updates.IsInstalled = false;
        Run(developer.Offer.CheckAtStartAsync());
        Assert.IsNull(developer.Notice());
        Assert.AreEqual(string.Empty, developer.Offer.CheckResult);
        Assert.IsEmpty(developer.Updates.Checks);
        Run(developer.Offer.CheckAsync(interactive: true));
        Assert.AreEqual(UpdateOfferViewModel.NotInstalledText, developer.Offer.CheckResult);
        StringAssert.StartsWith(developer.Offer.CheckResult, "Update checking is available in installed PaperRoute builds.");

        var offline = new OfferHarness();
        offline.Session.Settings.OnlineServices.WorkOffline = true;
        offline.Session.RaiseChanged();
        Run(offline.Offer.CheckAtStartAsync());
        Assert.IsNull(offline.Notice());
        Assert.IsEmpty(offline.Updates.Checks, "The updater was asked while Work offline is on.");
        Run(offline.Offer.CheckAsync(interactive: true));
        string? blocked = new OnlineGate(offline.Session).BlockedMessage(UpdateRequests.ServiceId);
        Assert.IsFalse(string.IsNullOrWhiteSpace(blocked), "Work offline does not refuse the update check.");
        Assert.AreEqual(blocked, offline.Offer.CheckResult);
        Assert.IsEmpty(offline.Updates.Checks);
    }

    // A copy no release installed names what a person on that system can
    // take: today's words on Windows, the AppImage on Linux, the zip on a Mac.
    [TestMethod]
    public void ACopyNotInstalledNamesTheSystemsOwnDownload()
    {
        string start = "Update checking is available in installed PaperRoute builds." + Environment.NewLine + Environment.NewLine;
        string windows = UpdateOfferViewModel.NotInstalledTextFor(OSPlatform.Windows);
        string linux = UpdateOfferViewModel.NotInstalledTextFor(OSPlatform.Linux);
        string mac = UpdateOfferViewModel.NotInstalledTextFor(OSPlatform.OSX);

        Assert.AreEqual(start + "This copy appears to be running from Visual Studio or as a developer build. " +
            "Install PaperRoute using the Setup program from a GitHub release to test automatic updates.", windows);
        Assert.AreEqual(start + "This copy appears not to be running from PaperRoute's AppImage. " +
            "Download the file ending in .AppImage from a GitHub release, make it executable, and open it to get automatic updates.", linux);
        Assert.AreEqual(start + "This copy appears not to be the PaperRoute Tracker app from a release. " +
            "Download the zip for your Mac from a GitHub release, move PaperRoute Tracker to Applications, and open it there to get automatic updates.", mac);
        Assert.AreEqual(OperatingSystem.IsWindows() ? windows : OperatingSystem.IsMacOS() ? mac : linux, UpdateOfferViewModel.NotInstalledText);
    }

    // Nothing in the offer writes the library: on a library that cannot be
    // saved, a snapshot (a person's own library until 1.1.0-preview.1), the
    // offer, Download & Restart and the restart work as on any other.
    [TestMethod]
    public void TheOfferWorksOnAReadOnlyLibrary()
    {
        var harness = new OfferHarness(LibraryKind.Snapshot, readOnly: true);
        Assert.IsTrue(harness.Session.IsReadOnly);
        Assert.IsFalse(LibraryWrites.MayWrite(harness.Session));

        Run(harness.Offer.CheckAsync(interactive: false));
        Run(harness.Shell.UpdateCommand.ExecuteAsync(null));

        CollectionAssert.AreEqual(new[] { "check", "download", "apply" }, harness.Updates.Steps);
        Assert.AreEqual(1, harness.ShutDowns);
    }

    // What's new shows the notes in the window's question window, with
    // Download & Restart (Enter) and Close (Esc). With no window it answers
    // Close: the offer stays and nothing downloads. Download & Restart there
    // runs the shell's UpdateCommand, the close step first.
    [TestMethod]
    public void WhatsNewShowsTheNotesAndCanStartTheUpdate()
    {
        var harness = new OfferHarness();
        harness.Updates.Release = new UpdateRelease("1.2.0", "## Fixed\n- The **Board** opens faster.\n");
        Run(harness.Offer.CheckAsync(interactive: false));
        StandingNotice notice = harness.Notice()!;

        Run(((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)notice.Actions[0].Command).ExecuteAsync(null));
        Assert.IsNotNull(harness.Notice(), "What's new with no window withdrew the offer.");
        CollectionAssert.AreEqual(new[] { "check" }, harness.Updates.Steps);

        var dialogs = new AnsweringDialogs(0);
        harness.Shell.WindowDialogs = dialogs;
        harness.ShowThePage();
        Run(((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)notice.Actions[0].Command).ExecuteAsync(null));

        WindowQuestion asked = dialogs.Asked.Single();
        Assert.AreEqual("PaperRoute Update Available", asked.Caption);
        CollectionAssert.AreEqual(new[] { "_Download & Restart", "_Close" }, asked.Choices.ToArray());
        Assert.AreEqual((0, 1), (asked.DefaultChoice, asked.CancelChoice));
        StringAssert.Contains(asked.Text, "A new PaperRoute update is ready");
        StringAssert.Contains(asked.Text, "Current: 1.1.0 → Available: 1.2.0");
        StringAssert.Contains(asked.Text, "Update channel: Stable");
        StringAssert.Contains(asked.Text, "What's new");
        StringAssert.Contains(asked.Text, "• The Board opens faster.");
        Assert.AreEqual(2, harness.Page.LeaveQuestions, "Download & Restart from What's new skipped the close step.");
        Assert.AreEqual(1, harness.ShutDowns);

        Assert.AreEqual("No release notes were included with this update.", UpdateOfferViewModel.NotesText(string.Empty));
        string many = string.Join("\n", Enumerable.Range(1, 40).Select(line => "- Change " + line));
        string[] shown = UpdateOfferViewModel.NotesText(many).Split(Environment.NewLine);
        Assert.HasCount(UpdateOfferViewModel.NotesLineLimit + 1, shown);
        Assert.AreEqual("...", shown[^1]);
    }

    // ---- The GitHub updater ----

    // The GitHub source of each track: today's repository, no token,
    // prereleases only for Preview, Velopack's downloader behind the gate; and
    // the channel each track's updates ask for is ReleaseChannels' row for
    // this process. Built only: nothing here asks GitHub.
    [TestMethod]
    public void TheGitHubSourceIsBuiltForEachTrack()
    {
        using var root = new UpdateTestRoot();
        foreach (AppUpdateChannel track in new[] { AppUpdateChannel.Stable, AppUpdateChannel.Preview })
        {
            Velopack.Sources.GithubSource source = GitHubSourceUpdates.Source(track);
            Assert.AreEqual(new Uri("https://github.com/JUhalt/PaperRoute-Tracker"), source.RepoUri);
            Assert.AreEqual(track == AppUpdateChannel.Preview, source.Prerelease, $"The {track} track's prereleases.");
            Assert.IsInstanceOfType<GatedDownloader>(source.Downloader);

            var updates = new VelopackUpdates(source, track, root.InstalledAt("1.1.0"));
            Assert.AreEqual(ReleaseChannels.ForThisProcess(track), updates.Channel);
            Assert.IsFalse(updates.Options.AllowVersionDowngrade);
        }
    }

    // The GitHub updater over an update source held in memory: this copy's
    // version, a newer release found with its notes and downloaded, nothing
    // older offered, and a check refused by the gate before the source is
    // asked, in the gate's words.
    [TestMethod]
    public void TheGitHubUpdaterChecksAndDownloadsThroughVelopack()
    {
        using var root = new UpdateTestRoot();
        var source = new RecordingSource().With(UpdateTestRoot.PackageId, "1.2.0", VelopackAssetType.Full);
        var updater = new GitHubSourceUpdates(track => new VelopackUpdates(source, track, root.InstalledAt("1.1.0")));

        Assert.IsTrue(updater.IsInstalled);
        Assert.AreEqual("1.1.0", updater.CurrentVersion);
        UpdateRelease? found = updater.CheckAsync(AppUpdateChannel.Stable).GetAwaiter().GetResult();
        Assert.AreEqual("1.2.0", found?.Version);
        updater.DownloadAsync(found!, _ => { }).GetAwaiter().GetResult();
        Assert.IsTrue(source.Downloads.Any(name => name.Contains("1.2.0", StringComparison.Ordinal)), "The release was not downloaded.");

        var older = new GitHubSourceUpdates(track => new VelopackUpdates(new RecordingSource().With(UpdateTestRoot.PackageId, "1.0.0", VelopackAssetType.Full), track, root.InstalledAt("1.1.0")));
        Assert.IsNull(older.CheckAsync(AppUpdateChannel.Stable).GetAwaiter().GetResult(), "An older release was offered.");

        var refusedSource = new RecordingSource().With(UpdateTestRoot.PackageId, "1.2.0", VelopackAssetType.Full);
        var refused = new GitHubSourceUpdates(track => new VelopackUpdates(refusedSource, track, root.InstalledAt("1.1.0")));
        var session = new MemorySession([], Papers.Today);
        session.Settings.OnlineServices.WorkOffline = true;
        var gate = new OnlineGate(session);
        UpdateStepException error = Assert.ThrowsExactly<UpdateStepException>(() => refused.CheckAsync(AppUpdateChannel.Stable).GetAwaiter().GetResult());
        Assert.IsFalse(string.IsNullOrWhiteSpace(error.Words));
        Assert.IsEmpty(refusedSource.Channels, "The source was asked while Work offline is on.");
        Assert.IsTrue(gate.IsWorkingOffline);

        var notInstalled = new GitHubSourceUpdates(_ => throw new InvalidOperationException("No locator."));
        Assert.IsFalse(notInstalled.IsInstalled);
        Assert.AreEqual(VelopackUpdates.AssemblyVersion, notInstalled.CurrentVersion);
    }

    // ---- The views ----

    // The offer in the window's notice strip over the example library, in
    // Light and Dark: the notice named by its text, its three buttons named
    // by their labels; Later takes them away.
    [TestMethod]
    public void TheWindowShowsTheOfferInItsNoticeStrip()
    {
        LargeLibraryFixture.WriteExample(_root);
        foreach (ThemeVariant variant in new[] { ThemeVariant.Light, ThemeVariant.Dark })
        {
            using DiskLibrarySession session = OpenSession();
            (string[] labels, string name, int afterLater) = Headless.Run(() =>
            {
                using BoardWindow board = BoardWindow.Show(session, variant);
                var updates = new FakeUpdates();
                UpdateOfferViewModel offer = board.Shell.OfferUpdatesFrom(updates, () => { });
                Task check = offer.CheckAsync(interactive: true);
                Dispatcher.UIThread.RunJobs();
                Assert.IsTrue(check.IsCompleted);

                IReadOnlyList<Button> buttons = NoticeStripViewTests.Buttons(board.Window);
                string[] shown = [.. buttons.Select(button => AutomationProperties.GetName(button) ?? string.Empty)];
                Border notice = NoticeStripViewTests.Strip(board.Window).GetVisualDescendants().OfType<Border>()
                    .Single(border => AutomationProperties.GetAutomationId(border) == "Notice." + UpdateOfferViewModel.NoticeKey);
                string noticeName = AutomationProperties.GetName(notice) ?? string.Empty;
                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "update-notice-" + (variant == ThemeVariant.Dark ? "dark" : "light"), TestContext);

                board.Click(buttons.Single(button => AutomationProperties.GetName(button) == "Later"));
                Dispatcher.UIThread.RunJobs();
                return (shown, noticeName, NoticeStripViewTests.Buttons(board.Window).Count);
            });

            CollectionAssert.AreEqual(new[] { "What's new", "Download & Restart", "Later" }, labels, $"{variant}: the notice's buttons.");
            // The example's folder holds no settings: the channel is this build's own.
            string channel = UpdateOfferViewModel.ChannelDisplayName(ReleaseChannels.DefaultTrackFor(AboutSectionViewModel.ProgramVersion()));
            Assert.AreEqual(UpdateOfferViewModel.OfferText("1.1.0", "1.2.0", channel), name, $"{variant}: the notice's name.");
            Assert.AreEqual(0, afterLater, $"{variant}: Later left buttons in the strip.");
        }
    }

    // While the update downloads and installs the window is held, as today's
    // was disabled (UpdateService.vb:240-263; target map row 356): a letter
    // typed in the search, the window's page key, a move asked of the
    // navigator and a close do nothing. A download that fails shows today's
    // failure and gives the window back.
    [TestMethod]
    public void TheWindowIsHeldWhileTheUpdateInstalls()
    {
        LargeLibraryFixture.WriteExample(_root);
        using DiskLibrarySession session = OpenSession();

        (string during, string failure, string after) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light);
            TextBox search = board.Find<TextBox>("SearchBox");
            Assert.IsTrue(search.Focus(NavigationMethod.Tab), "The search box took no keyboard.");
            var held = new TaskCompletionSource();
            var updates = new FakeUpdates { HeldDownload = held };
            UpdateOfferViewModel offer = board.Shell.OfferUpdatesFrom(updates, () => { });
            Run(offer.CheckAsync(interactive: false));
            Task update = board.Shell.UpdateCommand.ExecuteAsync(null);
            Dispatcher.UIThread.RunJobs();

            Keyboard.Type(board.Window, "q");
            board.Press(Key.D2, RawInputModifiers.Control);
            Task<bool> move = board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Library));
            ValueTask<bool> close = board.Shell.CloseAsync(CloseKind.Ordinary);
            Dispatcher.UIThread.RunJobs();
            string shownDuring = $"held {board.Shell.IsWindowHeld}; search '{board.Board.SearchText}'; shown {board.Shell.CurrentPage.Title}; moved {move.IsCompleted && move.Result}; " +
                $"closes {close.IsCompleted && close.Result}";

            held.SetException(new UpdateStepException("PaperRoute couldn't reach GitHub. Check your internet connection and try again."));
            Assert.IsTrue(BoardWindow.WaitFor(() => update.IsCompleted, TimeSpan.FromSeconds(10)), "The update did not end after its download failed.");
            Dispatcher.UIThread.RunJobs();
            string shownFailure = board.Shell.NoticeStrip.StandingNotices.SingleOrDefault(notice => notice.Key == UpdateOfferViewModel.NoticeKey)?.Text ?? "(none)";

            Keyboard.Type(board.Window, "q");
            Dispatcher.UIThread.RunJobs();
            return (shownDuring, shownFailure, $"held {board.Shell.IsWindowHeld}; search '{board.Board.SearchText}'");
        });

        Assert.AreEqual("held True; search ''; shown Board; moved False; closes False", during);
        Assert.AreEqual("PaperRoute could not finish the update. PaperRoute couldn't reach GitHub. Check your internet connection and try again.", failure);
        Assert.AreEqual("held False; search 'q'", after, "The failed update did not give the window back.");
    }

    // Settings > General > Updates: Check for Updates is on, a click checks
    // and the line under it says what the check found.
    [TestMethod]
    public void SettingsChecksForUpdatesAndSaysWhatItFound()
    {
        LargeLibraryFixture.WriteExample(_root);
        using DiskLibrarySession session = OpenSession();

        (bool enabled, string id, string line, int checks) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, 1280, 840);
            var updates = new FakeUpdates { Release = null };
            board.Shell.OfferUpdatesFrom(updates, () => { });
            board.Shell.RailCommands[1].Command.Execute(null);
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = board.Window.GetVisualDescendants().OfType<SettingsPageView>().Single(page => page.IsEffectivelyVisible);
            Button button = view.FindControl<Button>("CheckForUpdatesButton") ?? throw new AssertFailedException("Settings has no Check for Updates button.");
            bool on = button.IsEffectivelyEnabled;
            board.Click(button);
            Dispatcher.UIThread.RunJobs();
            TextBlock result = view.FindControl<TextBlock>("UpdateCheckResult") ?? throw new AssertFailedException("Settings has no update check line.");
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-check-for-updates-light", TestContext);
            return (on, AutomationProperties.GetAutomationId(button) ?? string.Empty, result.IsEffectivelyVisible ? result.Text ?? string.Empty : "(hidden)", updates.Checks.Count);
        });

        Assert.IsTrue(enabled, "Check for Updates is off.");
        Assert.AreEqual("Settings.CheckForUpdates", id);
        Assert.AreEqual(1, checks);
        StringAssert.StartsWith(line, "You're up to date.");
    }

    // The button's model: on over a read-only library (it writes nothing),
    // off with its hint in a window given no updater, and its line follows
    // the offer's.
    [TestMethod]
    public void CheckForUpdatesStaysOnOverAReadOnlyLibrary()
    {
        // A person's own library that cannot be saved: the one state whose
        // Settings fields are not editable (SettingsPageViewModel.IsEditable),
        // as before 1.1.0-preview.1 lifted the guard, which would bring it back.
        var harness = new OfferHarness(LibraryKind.Own, readOnly: true);
        Assert.IsTrue(harness.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
        var page = (SettingsPageViewModel)harness.Shell.CurrentPage;

        Assert.IsFalse(page.IsEditable, "The own library's settings should not be editable here.");
        Assert.IsTrue(page.CheckForUpdatesCommand.CanExecute(null), "Check for Updates follows IsEditable.");
        Assert.IsNull(page.CheckForUpdatesHint);
        Assert.AreSame(harness.Offer, page.UpdateOffer);
        Run(page.CheckForUpdatesCommand.ExecuteAsync(null));
        Assert.IsNotNull(harness.Notice());
        StringAssert.StartsWith(page.UpdateOffer!.CheckResult, "A new PaperRoute update is ready.");

        var session = new MemorySession([], Papers.Today);
        var bare = new ShellViewModel(session, new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher()), PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(bare.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
        var none = (SettingsPageViewModel)bare.CurrentPage;
        Assert.IsNull(none.UpdateOffer);
        Assert.IsFalse(none.CheckForUpdatesCommand.CanExecute(null));
        Assert.AreEqual(SettingsPageViewModel.CheckForUpdatesUnavailable, none.CheckForUpdatesHint);
    }

    private static void Run(Task task) =>
        Assert.IsTrue(task.Wait(TimeSpan.FromSeconds(10)), "The step did not finish.");

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // A shell over a library held in memory, a person's own unless a test
    // names another kind, whose Library page is a fake page that stands for
    // a page with a save question, with the update offer over a fake updater.
    private sealed class OfferHarness
    {
        public OfferHarness(LibraryKind kind = LibraryKind.Own, bool readOnly = true, Func<AppUpdateChannel, string?>? channelOf = null)
        {
            Session = new MemorySession([], Papers.Today) { Kind = kind, IsReadOnly = readOnly };
            var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row => row.Key == PageKey.Library ? row with { Make = _ => Page } : row));
            Shell = new ShellViewModel(Session, new BoardViewModel(Session, new ManualDebouncer(), Dispatcher), catalog, Dispatcher, new ManualDebouncer());
            Offer = Shell.OfferUpdatesFrom(Updates, () => ShutDowns++, channelOf ?? (track => ReleaseChannels.For(OSPlatform.Windows, Architecture.X64, track)));
        }

        public MemorySession Session { get; }

        public QueuedUiDispatcher Dispatcher { get; } = new();

        public FakePage Page { get; } = new(PageKey.Library);

        public FakeUpdates Updates { get; } = new();

        public ShellViewModel Shell { get; }

        public UpdateOfferViewModel Offer { get; }

        public int ShutDowns { get; private set; }

        // The update notice the strip shows, or null.
        public StandingNotice? Notice() =>
            Shell.NoticeStrip.StandingNotices.SingleOrDefault(notice => notice.Key == UpdateOfferViewModel.NoticeKey);

        // Shows the fake page, so the close step asks it.
        public void ShowThePage() =>
            Assert.IsTrue(Shell.Navigator.GoAsync(new PageRequest(PageKey.Library)).GetAwaiter().GetResult(), "The fake page was not shown.");
    }

    // The window's dialogs, answering every question with one choice.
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

// An updater held in memory: this copy at 1.1.0, a release 1.2.0 found, and
// every step recorded in order. A test can make a step fail, hold the
// download, or act while it runs.
internal sealed class FakeUpdates : IAppUpdates
{
    public bool IsInstalled { get; set; } = true;

    public string CurrentVersion { get; set; } = "1.1.0";

    public UpdateRelease? Release { get; set; } = new("1.2.0", "## Fixed\n- The Board opens faster.");

    public Exception? CheckFailure { get; set; }

    public Exception? DownloadFailure { get; set; }

    public Exception? ApplyFailure { get; set; }

    public TaskCompletionSource? HeldDownload { get; set; }

    public Action? WhenDownloading { get; set; }

    public List<AppUpdateChannel> Checks { get; } = [];

    public List<string> Steps { get; } = [];

    // The progress callback of the last download.
    public Action<int>? Progress { get; private set; }

    // A check held until the test answers it.
    public TaskCompletionSource<UpdateRelease?>? HeldCheck { get; set; }

    public Task<UpdateRelease?> CheckAsync(AppUpdateChannel track)
    {
        Checks.Add(track);
        Steps.Add("check");
        if (HeldCheck is { } held)
        {
            return held.Task;
        }

        return CheckFailure is { } failure ? Task.FromException<UpdateRelease?>(failure) : Task.FromResult(Release);
    }

    public Task DownloadAsync(UpdateRelease release, Action<int> progress)
    {
        Steps.Add("download");
        Progress = progress;
        WhenDownloading?.Invoke();
        if (DownloadFailure is { } failure)
        {
            return Task.FromException(failure);
        }

        return HeldDownload?.Task ?? Task.CompletedTask;
    }

    public void ApplyAndRestart(UpdateRelease release)
    {
        Steps.Add("apply");
        if (ApplyFailure is { } failure)
        {
            throw failure;
        }
    }
}

// The update notice as the target map's surface Window/Main/UpdateNotice: the
// window's notice strip over the example, the offer shown by a check of a
// fake updater.
internal static class UpdateNoticeSurfaces
{
    public static Control Strip(ILibrarySession session)
    {
        ShellViewModel shell = App.CreateShell(session);
        UpdateOfferViewModel offer = shell.OfferUpdatesFrom(new FakeUpdates(), () => { }, track => ReleaseChannels.For(OSPlatform.Windows, Architecture.X64, track));
        Task check = offer.CheckAsync(interactive: false);
        if (!check.IsCompleted || shell.NoticeStrip.StandingNotices.All(notice => notice.Key != UpdateOfferViewModel.NoticeKey))
        {
            throw new InvalidOperationException("The update notice did not show.");
        }

        return new NoticeStripView { DataContext = shell.NoticeStrip };
    }
}
