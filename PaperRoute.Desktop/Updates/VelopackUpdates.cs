using System.Reflection;
using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.Updates;
using Velopack;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;

namespace PaperRoute.Desktop.Updates;

// The one class that builds Velopack's UpdateManager (release design 2.7;
// build 22, U1; OnlyVelopackUpdatesBuildsAnUpdateManager). It asks for the
// channel of this process and the track (ReleaseChannels.ForThisProcess, the
// table the release matrix is tied to), never lets an update go back to an
// older version (AllowVersionDowngrade false, as UpdateService.CreateManager
// does today), and keeps which packages it downloaded, so a caller can tell a
// delta update from a full one. In U1 its only source is a folder (FromFolder,
// Velopack's SimpleFileSource), which reaches no network; #435 builds the
// GitHub source behind the Online services gate and the update notice over
// this class.
public sealed class VelopackUpdates
{
    private readonly UpdateManager _manager;
    private readonly IVelopackLocator _locator;
    private readonly DownloadRecordingSource _source;

    // The source given, for this track, with the locator given, or the
    // process's own (VelopackLocator.Current, which VelopackApp.Build().Run()
    // in Main has set up).
    public VelopackUpdates(IUpdateSource source, AppUpdateChannel track, IVelopackLocator? locator = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        Track = track;
        Channel = ReleaseChannels.ForThisProcess(track);
        Options = OptionsFor(Channel);
        _locator = locator ?? VelopackLocator.Current;
        _source = new DownloadRecordingSource(source);
        _manager = new UpdateManager(_source, Options, _locator);
    }

    // Updates from a folder that holds a feed (releases.<channel>.json) and
    // its packages.
    public static VelopackUpdates FromFolder(string folder, AppUpdateChannel track) =>
        new(new SimpleFileSource(new DirectoryInfo(folder)), track);

    // The options every UpdateManager gets: the channel named, and no
    // downgrade.
    public static UpdateOptions OptionsFor(string? channel) => new() { ExplicitChannel = channel, AllowVersionDowngrade = false };

    public AppUpdateChannel Track { get; }

    // The channel of this process and the track, or null on a system no
    // release builds for (no update is offered there).
    public string? Channel { get; }

    public UpdateOptions Options { get; }

    // True when Velopack installed this copy (a package it can update).
    public bool IsInstalled => _manager.IsInstalled;

    // The version Velopack reads from the installed package's manifest
    // (UpdateManager.CurrentVersion), or null when not installed. This is the
    // version an update changes; the program's own assembly version may be
    // the same in two packages (AssemblyVersion).
    public string? CurrentVersion => _manager.CurrentVersion?.ToString();

    // The package id Velopack read, or null.
    public string? AppId => _manager.AppId;

    // Where Velopack found this copy: the AppImage file on Linux, the .app
    // bundle on macOS, the install folder on Windows; null when not installed
    // (the locator is not asked then).
    public string? StartedFrom => IsInstalled ? _locator.RootAppDir : null;

    // The program's own informational version, without "+commit".
    public static string AssemblyVersion
    {
        get
        {
            string? version = typeof(VelopackUpdates).Assembly.GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion;
            if (string.IsNullOrWhiteSpace(version))
            {
                return "unknown";
            }

            int plus = version.IndexOf('+', StringComparison.Ordinal);
            return plus < 0 ? version : version[..plus];
        }
    }

    // The packages downloaded from the source so far, in order.
    public IReadOnlyList<VelopackAsset> Downloaded => _source.Downloaded;

    // A newer version of this channel in the source, or null when there is
    // none. Throws when this system has no channel: Velopack would otherwise
    // ask for its own default channel.
    public Task<UpdateInfo?> CheckAsync()
    {
        if (Channel is null)
        {
            throw new InvalidOperationException("No release is built for this system and processor, so no channel can be asked for an update.");
        }

        return OwnUpdateAsync();

        // A release of another app is no update of this one. On Windows a
        // Preview or candidate is a separate app beside Stable, and both read
        // one saved channel: with Stable chosen, its feed names the other
        // app's package, which Velopack would put into this app's folder.
        async Task<UpdateInfo?> OwnUpdateAsync()
        {
            UpdateInfo? found = await _manager.CheckForUpdatesAsync().ConfigureAwait(false);
            return found is null || string.Equals(found.TargetFullRelease.PackageId, AppId, StringComparison.OrdinalIgnoreCase) ? found : null;
        }
    }

    // Downloads the update: its deltas, applied to the base package, when
    // Velopack can, or else the full package.
    public Task DownloadAsync(UpdateInfo update) => _manager.DownloadUpdatesAsync(update);

    // The same, reporting how far it got (0 to 100), for the update offer's
    // notice (#435, build 20, UPDATENOTICE).
    public Task DownloadAsync(UpdateInfo update, Action<int> progress) => _manager.DownloadUpdatesAsync(update, progress);

    // Starts Velopack's updater, which waits for this process to end, puts
    // the downloaded version in place of this copy and starts it with the
    // arguments given. Velopack shows nothing (silent). The caller then ends
    // this process.
    public void ApplyAfterExitAndRestart(VelopackAsset target, IReadOnlyList<string> restartArguments) =>
        _manager.WaitExitThenApplyUpdates(target, silent: true, restart: true, [.. restartArguments]);

    // The source given, which keeps every package downloaded through it.
    private sealed class DownloadRecordingSource(IUpdateSource inner) : IUpdateSource
    {
        private readonly List<VelopackAsset> _downloaded = [];
        private readonly Lock _gate = new();

        public IReadOnlyList<VelopackAsset> Downloaded
        {
            get
            {
                lock (_gate)
                {
                    return [.. _downloaded];
                }
            }
        }

        public Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null, VelopackAsset? latestLocalRelease = null) =>
            inner.GetReleaseFeed(logger, appId, channel, stagingId, latestLocalRelease);

        public async Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken = default)
        {
            await inner.DownloadReleaseEntry(logger, releaseEntry, localFile, progress, cancelToken).ConfigureAwait(false);
            lock (_gate)
            {
                _downloaded.Add(releaseEntry);
            }
        }
    }
}
