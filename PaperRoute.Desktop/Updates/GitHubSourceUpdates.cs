using ManuscriptPipeline.Models;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Updates;
using Velopack;
using Velopack.Sources;

namespace PaperRoute.Desktop.Updates;

// The update offer's updater for a person's window (#435, build 20): today's
// UpdateService.CreateManager (UpdateService.vb:325-349) over U1's
// VelopackUpdates. The releases come from the project's GitHub repository,
// with no token, prereleases only on the Preview track, through Velopack's
// downloader behind the Online services gate (GatedDownloader). The channel
// each track asks for is ReleaseChannels' row for this process, which the
// release matrix names (decision 1: Preview is a channel of its own), and no
// version older than this copy's is ever offered. A VelopackUpdates is made
// for each check, so a channel changed in Settings counts at the next one.
// Each step runs off the interface thread; a failure is put into words there
// (FailureWords, as today's OnlineAccess.Describe(ex, "GitHub")) and thrown as
// UpdateStepException. No test reaches the network: the tests build this class
// and its source, and drive the offer through a fake.
public sealed class GitHubSourceUpdates : IAppUpdates
{
    // Today's address (UpdateService.vb:16-17).
    public const string RepositoryUrl = "https://github.com/JUhalt/PaperRoute-Tracker";

    // The service's name in the words for a failure (UpdateService.vb:286).
    public const string ServiceName = "GitHub";

    private readonly Func<AppUpdateChannel, VelopackUpdates> _make;

    // The real updater: GitHub's releases, this process's Velopack locator.
    public GitHubSourceUpdates()
        : this(track => new VelopackUpdates(Source(track), track))
    {
    }

    // For tests: the VelopackUpdates of a track made as given.
    public GitHubSourceUpdates(Func<AppUpdateChannel, VelopackUpdates> make)
    {
        _make = make ?? throw new ArgumentNullException(nameof(make));
    }

    // The release source of a track: the repository, no token, prereleases
    // only for Preview, through the gate.
    public static GithubSource Source(AppUpdateChannel track) =>
        new(RepositoryUrl, accessToken: null, prerelease: track == AppUpdateChannel.Preview, new GatedDownloader());

    // A copy Velopack did not install, or one whose locator cannot be read
    // (a developer build), is not installed (UpdateService.IsInstalledBuild).
    public bool IsInstalled
    {
        get
        {
            try
            {
                return _make(AppUpdateChannel.Stable).IsInstalled;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                return false;
            }
        }
    }

    // Velopack's version of this copy, or the program's own when it did not
    // install it (UpdateService.CurrentInstalledVersion).
    public string CurrentVersion
    {
        get
        {
            try
            {
                return _make(AppUpdateChannel.Stable).CurrentVersion ?? VelopackUpdates.AssemblyVersion;
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                return VelopackUpdates.AssemblyVersion;
            }
        }
    }

    public Task<UpdateRelease?> CheckAsync(AppUpdateChannel track) => Task.Run(async () =>
    {
        try
        {
            UpdateRequests.Admit();
            VelopackUpdates updates = _make(track);
            UpdateInfo? update = await updates.CheckAsync().ConfigureAwait(false);
            if (update is null || update.IsDowngrade)
            {
                return null;
            }

            VelopackAsset target = update.TargetFullRelease;
            return new UpdateRelease(target.Version.ToString(), target.NotesMarkdown ?? string.Empty, new Found(updates, update));
        }
        catch (Exception error) when (error is not OutOfMemoryException and not UpdateStepException)
        {
            throw Failure(error);
        }
    });

    public Task DownloadAsync(UpdateRelease release, Action<int> progress)
    {
        ArgumentNullException.ThrowIfNull(progress);
        Found found = FoundOf(release);
        return Task.Run(async () =>
        {
            try
            {
                UpdateRequests.Admit();
                await found.Updates.DownloadAsync(found.Update, progress).ConfigureAwait(false);
            }
            catch (Exception error) when (error is not OutOfMemoryException)
            {
                throw Failure(error);
            }
        });
    }

    // Velopack's updater waits for this process to end, puts the release in
    // place and starts it with no arguments, as today's restart did
    // (ApplyUpdatesAndRestart, UpdateService.vb:384).
    public void ApplyAndRestart(UpdateRelease release)
    {
        Found found = FoundOf(release);
        try
        {
            found.Updates.ApplyAfterExitAndRestart(found.Update.TargetFullRelease, []);
        }
        catch (Exception error) when (error is not OutOfMemoryException)
        {
            throw Failure(error);
        }
    }

    private static Found FoundOf(UpdateRelease release)
    {
        ArgumentNullException.ThrowIfNull(release);
        return release.Handle as Found ?? throw new ArgumentException("The release was not found by this updater.", nameof(release));
    }

    private static UpdateStepException Failure(Exception error) =>
        new(FailureWords.For(error, ServiceName) ?? error.Message, error);

    // What a check found, for the download and the restart.
    private sealed record Found(VelopackUpdates Updates, UpdateInfo Update);
}

// Velopack's downloader behind the Online services gate (today's
// GatedDownloader, UpdateService.vb:394-433): each request is refused before
// Velopack sends it while Work offline is on or the update check is turned
// off, and the client's handler checks it, and every redirect GitHub sends it
// through, against the gate again (GitHub's listed hosts only, https only).
// Velopack's time-out is in minutes.
public sealed class GatedDownloader : HttpClientFileDownloader
{
    public override Task<byte[]> DownloadBytes(string url, IDictionary<string, string>? headers, double timeout)
    {
        UpdateRequests.Admit();
        return base.DownloadBytes(url, headers, timeout);
    }

    public override Task DownloadFile(string url, string targetFile, Action<int> progress, IDictionary<string, string>? headers, double timeout, CancellationToken cancelToken)
    {
        UpdateRequests.Admit();
        return base.DownloadFile(url, targetFile, progress, headers, timeout, cancelToken);
    }

    public override Task<string> DownloadString(string url, IDictionary<string, string>? headers, double timeout)
    {
        UpdateRequests.Admit();
        return base.DownloadString(url, headers, timeout);
    }

    protected override HttpClient CreateHttpClient(IDictionary<string, string>? headers, double timeout)
    {
        HttpClient client = UpdateRequests.CreateClient(TimeSpan.FromMinutes(timeout));
        if (headers is not null)
        {
            foreach (KeyValuePair<string, string> header in headers)
            {
                client.DefaultRequestHeaders.TryAddWithoutValidation(header.Key, header.Value);
            }
        }

        return client;
    }
}
