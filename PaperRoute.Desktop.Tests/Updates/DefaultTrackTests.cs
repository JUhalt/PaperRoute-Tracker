using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Updates;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Updates;
using Velopack;

namespace PaperRoute.Desktop.Tests.Updates;

// The update channel of a person who never chose one follows the build
// (release plan decision 3): a Preview or release-candidate build asks for
// Preview, so Preview 1 is offered Preview 2; a release asks for Stable, as
// before. A channel saved is kept, whatever the build. Each session reads a
// settings folder of the test's own, with the build's version set
// (DiskLibrarySession.AppVersion); the channel shows in Settings > General >
// Update channel, and the update offer hands it to Velopack, over an update
// source held in memory (RecordingSource), never GitHub.
[TestClass]
public sealed class DefaultTrackTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(_root);
    }

    // The gate is process-wide: the offer's checks leave it as a new
    // library's settings have it.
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

    // A version with a prerelease label gives Preview; a release, a release
    // with build metadata, and a version that cannot be read give Stable.
    [TestMethod]
    public void ThePrereleaseLabelDecidesTheDefault()
    {
        foreach ((string version, AppUpdateChannel track) in new[]
                 {
                     ("1.1.0-preview.1", AppUpdateChannel.Preview),
                     ("1.1.0-preview.2", AppUpdateChannel.Preview),
                     ("1.1.0-rc.1", AppUpdateChannel.Preview),
                     ("v1.2.0-beta+abc", AppUpdateChannel.Preview),
                     ("1.1.0", AppUpdateChannel.Stable),
                     ("1.1.0+abc", AppUpdateChannel.Stable),
                     ("1.1", AppUpdateChannel.Stable),
                     ("unknown", AppUpdateChannel.Stable),
                     (string.Empty, AppUpdateChannel.Stable),
                 })
        {
            Assert.AreEqual(track, ReleaseChannels.DefaultTrackFor(version), $"\"{version}\"");
        }
    }

    // A new profile, with no settings saved: a Preview or release-candidate
    // build starts on Preview, a release on Stable, and Settings > General >
    // Update channel shows it.
    [TestMethod]
    public void ANewProfileStartsOnTheTrackOfItsBuild()
    {
        foreach ((string version, AppUpdateChannel track) in new[]
                 {
                     ("1.1.0-preview.2", AppUpdateChannel.Preview),
                     ("1.1.0-rc.1", AppUpdateChannel.Preview),
                     ("1.1.0", AppUpdateChannel.Stable),
                 })
        {
            string folder = Folder(version);
            using DiskLibrarySession session = Open(folder, version);

            Assert.AreEqual(track, session.Settings.UpdateChannel, $"{version}: the session's channel.");
            Assert.AreEqual(track, SettingsPage(session).UpdateChannel, $"{version}: Settings' Update channel.");
            Assert.IsFalse(File.Exists(Path.Combine(folder, "settings.json")), $"{version}: the load wrote the settings.");
        }
    }

    // A channel saved is kept, whatever the build: Stable saved in a Preview
    // build, and Preview saved in a release. A new profile's channel, once
    // saved, is kept by a later build too.
    [TestMethod]
    public void ASavedChannelIsKeptWhateverTheBuild()
    {
        string stable = Folder("stable");
        new AppSettingsService(stable).Save(new AppSettings { UpdateChannel = AppUpdateChannel.Stable });
        using (DiskLibrarySession session = Open(stable, "1.1.0-preview.2"))
        {
            Assert.AreEqual(AppUpdateChannel.Stable, session.Settings.UpdateChannel, "A Preview build changed the Stable channel saved.");
            Assert.AreEqual(AppUpdateChannel.Stable, SettingsPage(session).UpdateChannel);
        }

        string preview = Folder("preview");
        new AppSettingsService(preview).Save(new AppSettings { UpdateChannel = AppUpdateChannel.Preview });
        using (DiskLibrarySession session = Open(preview, "1.1.0"))
        {
            Assert.AreEqual(AppUpdateChannel.Preview, session.Settings.UpdateChannel, "A release changed the Preview channel saved.");
        }

        // Only the previous copy left (the core reads it): still saved.
        string backupOnly = Folder("backup");
        new AppSettingsService(backupOnly).Save(new AppSettings { UpdateChannel = AppUpdateChannel.Stable });
        File.Move(Path.Combine(backupOnly, "settings.json"), Path.Combine(backupOnly, "settings.bak"));
        using (DiskLibrarySession session = Open(backupOnly, "1.1.0-rc.1"))
        {
            Assert.AreEqual(AppUpdateChannel.Stable, session.Settings.UpdateChannel, "The channel in the previous copy was not kept.");
        }

        string fresh = Folder("fresh");
        using (DiskLibrarySession session = Open(fresh, "1.1.0-preview.2"))
        {
            Assert.IsTrue(session.SaveSettingsAsync().GetAwaiter().GetResult(), "The settings were not saved.");
        }

        using DiskLibrarySession later = Open(fresh, "1.1.0");
        Assert.AreEqual(AppUpdateChannel.Preview, later.Settings.UpdateChannel, "The channel saved by the Preview was not kept.");
    }

    // The channel the update offer hands to Velopack follows: a new profile
    // of a Preview build asks for this system's Preview channel, of a release
    // for its Stable channel, and a channel saved wins.
    [TestMethod]
    public void TheChannelAskedOfVelopackFollowsTheDefault()
    {
        string savedStable = Folder("saved");
        new AppSettingsService(savedStable).Save(new AppSettings { UpdateChannel = AppUpdateChannel.Stable });
        foreach ((string name, string folder, string version, AppUpdateChannel track) in new[]
                 {
                     ("a new Preview", Folder("preview"), "1.1.0-preview.2", AppUpdateChannel.Preview),
                     ("a new release", Folder("release"), "1.1.0", AppUpdateChannel.Stable),
                     ("Stable saved, a Preview", savedStable, "1.1.0-preview.2", AppUpdateChannel.Stable),
                 })
        {
            using DiskLibrarySession session = Open(folder, version);
            using var updates = new UpdateTestRoot();
            var source = new RecordingSource().With(UpdateTestRoot.PackageId, "1.0.0", VelopackAssetType.Full);
            var dispatcher = new QueuedUiDispatcher();
            var shell = new ShellViewModel(session, new BoardViewModel(session, new ManualDebouncer(), dispatcher), PageCatalog.Standard, dispatcher, new ManualDebouncer());
            UpdateOfferViewModel offer = shell.OfferUpdatesFrom(
                new GitHubSourceUpdates(asked => new VelopackUpdates(source, asked, updates.InstalledAt("1.1.0"))),
                () => { },
                ReleaseChannels.ForThisProcess);

            Assert.IsTrue(offer.CheckAsync(interactive: true).Wait(TimeSpan.FromSeconds(10)), $"{name}: the check did not finish.");

            CollectionAssert.AreEqual(new[] { ReleaseChannels.ForThisProcess(track) }, source.Channels, $"{name}: the channel asked of Velopack.");
            StringAssert.EndsWith(offer.CheckResult, "Channel: " + UpdateOfferViewModel.ChannelDisplayName(track), $"{name}: the check's line.");
        }
    }

    private string Folder(string name)
    {
        string folder = Path.Combine(_root, name);
        Directory.CreateDirectory(folder);
        return folder;
    }

    // A session over the folder's settings, as a build of the version given.
    private static DiskLibrarySession Open(string folder, string version)
    {
        var session = new DiskLibrarySession(Path.Combine(folder, "data"), Path.Combine(folder, "library"), folder, LibraryKind.Example, Papers.Today)
        {
            AppVersion = version,
        };
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    // Settings as the shell shows it over the session.
    private static SettingsPageViewModel SettingsPage(ILibrarySession session)
    {
        var dispatcher = new QueuedUiDispatcher();
        var shell = new ShellViewModel(session, new BoardViewModel(session, new ManualDebouncer(), dispatcher), PageCatalog.Standard, dispatcher, new ManualDebouncer());
        Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult(), "Settings did not open.");
        return (SettingsPageViewModel)shell.CurrentPage;
    }
}
