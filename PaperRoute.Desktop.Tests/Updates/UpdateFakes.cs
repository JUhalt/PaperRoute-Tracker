using System.Security.Cryptography;
using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;
using Velopack;
using Velopack.Locators;
using Velopack.Logging;
using Velopack.Sources;

namespace PaperRoute.Desktop.Tests.Updates;

// A Velopack update source held in memory: it records every channel it is
// asked for and every package downloaded through it, and serves the packages
// it was given as bytes whose size and hash the feed names, so Velopack's own
// checks pass. It reads and writes no file but the one Velopack asks it to
// download into.
internal sealed class RecordingSource : IUpdateSource
{
    private readonly Dictionary<string, byte[]> _bytes = new(StringComparer.Ordinal);
    private readonly List<VelopackAsset> _assets = [];

    public List<string> Channels { get; } = [];

    public List<string> Downloads { get; } = [];

    // A package of the given kind and version, of the given package id.
    public RecordingSource With(string packageId, string version, VelopackAssetType type)
    {
        string name = $"{packageId}-{version}-{type.ToString().ToLowerInvariant()}.nupkg";
        byte[] bytes = System.Text.Encoding.UTF8.GetBytes($"package {name}");
        _bytes[name] = bytes;
        _assets.Add(new VelopackAsset
        {
            PackageId = packageId,
            Version = SemanticVersion.Parse(version),
            Type = type,
            FileName = name,
            SHA1 = Convert.ToHexString(SHA1.HashData(bytes)),
            Size = bytes.Length,
        });
        return this;
    }

    public Task<VelopackAssetFeed> GetReleaseFeed(IVelopackLogger logger, string? appId, string channel, Guid? stagingId = null, VelopackAsset? latestLocalRelease = null)
    {
        Channels.Add(channel);
        return Task.FromResult(new VelopackAssetFeed { Assets = [.. _assets] });
    }

    public async Task DownloadReleaseEntry(IVelopackLogger logger, VelopackAsset releaseEntry, string localFile, Action<int> progress, CancellationToken cancelToken = default)
    {
        Downloads.Add(releaseEntry.FileName);
        await File.WriteAllBytesAsync(localFile, _bytes[releaseEntry.FileName], cancelToken).ConfigureAwait(false);
    }
}

// Velopack's own locator for tests, as a copy Velopack did not install: no
// version, as a plain build or a publish run from its folder.
internal sealed class NotInstalledLocator(string packagesFolder) : TestVelopackLocator(UpdateTestRoot.PackageId, "0.0.1", packagesFolder, null)
{
    public override SemanticVersion? CurrentlyInstalledVersion => null;
}

// Velopack's own locator for tests, as a copy it installed at a version,
// which names the file it was started from (its own throws when asked).
internal sealed class InstalledLocator(string version, string packagesFolder, string startedFrom) : TestVelopackLocator(UpdateTestRoot.PackageId, version, packagesFolder, null)
{
    public override string? RootAppDir => startedFrom;
}

// A test root (TestRoot's rule) with a feed folder and a packages folder for
// Velopack inside it, deleted at the end.
internal sealed class UpdateTestRoot : IDisposable
{
    public const string PackageId = "JUhalt.PaperRouteTracker.Rehearsal";

    public UpdateTestRoot()
    {
        Folder = Path.Combine(Path.GetTempPath(), TestRoot.Prefix + Guid.NewGuid().ToString("N")[..8]);
        Feed = Path.Combine(Folder, "feed");
        Packages = Path.Combine(Folder, "packages");
        Directory.CreateDirectory(Feed);
        Directory.CreateDirectory(Packages);
        Record = Path.Combine(Folder, "update-record.json");
    }

    public string Folder { get; }

    public string Feed { get; }

    public string Packages { get; }

    public string Record { get; }

    // Where an installed copy says it was started from: the AppImage file a
    // packed copy names (Velopack's test locator names none).
    public string Program => Path.Combine(Folder, PackageId + "-linux-x64-preview.AppImage");

    // Velopack's test locator, as a copy installed at this version and
    // started from Program.
    public TestVelopackLocator InstalledAt(string version) => new InstalledLocator(version, Packages, Program);

    // The options of the first copy ("--update-check") or of the copy after
    // the update ("--update-check-after"), on this root, feed and record.
    public TrialOptions Options(bool first, AppUpdateChannel track = AppUpdateChannel.Preview)
    {
        string[] args =
        [
            first ? TrialOptions.UpdateCheckArgument : TrialOptions.UpdateCheckAfterArgument,
            TrialOptions.TestRootArgument, Folder,
            TrialOptions.FeedArgument, Feed,
            TrialOptions.RecordArgument, Record,
            TrialOptions.TrackArgument, UpdateCheckRules.TrackName(track),
        ];
        Assert.IsTrue(TrialOptions.TryParse(args, out TrialOptions? options, out string? error), error);
        return options;
    }

    public void Dispose()
    {
        if (Directory.Exists(Folder))
        {
            Directory.Delete(Folder, recursive: true);
        }
    }
}
