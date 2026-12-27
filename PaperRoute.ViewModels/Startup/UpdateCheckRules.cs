using System.Globalization;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Startup;

// The update check's rules that need no Velopack (release design 2.7; build
// 22, U1): where its feed and record may lie, the arguments its second copy
// is started with, and its exit codes. The check itself, which asks
// Velopack, is PaperRoute.Desktop's UpdateCheckRun over VelopackUpdates.
//
// The check runs only in a test root (TestRoot): the feed folder it reads and
// the record it writes must lie inside it, so it never reads or writes beside
// a person's files, and its data root is the test root's (SessionStart). The
// copy Velopack starts after the update gets the same test root, feed, record
// and track (RestartArguments), so it never finds a real data root either.
public static class UpdateCheckRules
{
    // The check found, downloaded and handed an update to Velopack (the first
    // copy), or the restarted copy added to the record and the feed offers
    // it nothing newer.
    public const int PassedExitCode = 0;

    // The check ran and failed: no update in the feed, no channel for this
    // system, an error, or (the restarted copy) the feed still offers a newer
    // version. The record says which.
    public const int FailedExitCode = 1;

    // Velopack did not install this copy (a plain build, or a publish run
    // from its folder): the record says installed false. Neither 0, a pass,
    // nor 4 (StartupSequence.NoOpenSslExitCode), the exit code of a start that
    // found no usable OpenSSL. It is the number of a start whose options were
    // refused (StartupSequence.RefusedExitCode), which writes no record: the
    // record tells the two apart.
    public const int NotInstalledExitCode = 2;

    // Why the update check may not run with these options, or null when it
    // may or when the options name no update check. The test root itself is
    // TestRoot.RefusalFor's; this reads folder and file names, and whether
    // the feed folder and the record's folder exist.
    public static string? RefusalFor(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.UpdateCheck && !options.UpdateCheckAfter)
        {
            return null;
        }

        string testRoot = Path.TrimEndingDirectorySeparator(Path.GetFullPath(options.TestRoot!));
        string feed = options.Feed!;
        string record = options.UpdateRecordFile!;
        if (!Path.IsPathFullyQualified(feed) || !IsInside(testRoot, Path.GetFullPath(feed)))
        {
            return string.Format(CultureInfo.InvariantCulture,
                "\"--feed\" accepts only a folder inside the test root {0}; {1} is not.", testRoot, feed);
        }

        if (!Directory.Exists(feed))
        {
            return string.Format(CultureInfo.InvariantCulture, "\"--feed\" found no folder at {0}.", Path.GetFullPath(feed));
        }

        if (!Path.IsPathFullyQualified(record) || !IsInside(testRoot, Path.GetFullPath(record)))
        {
            return string.Format(CultureInfo.InvariantCulture,
                "\"--record\" accepts only a file inside the test root {0}; {1} is not.", testRoot, record);
        }

        string full = Path.GetFullPath(record);
        if (!full.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || Directory.Exists(full))
        {
            return string.Format(CultureInfo.InvariantCulture, "\"--record\" needs a file name that ends in .json; {0} does not.", full);
        }

        if (!Directory.Exists(Path.GetDirectoryName(full)))
        {
            return string.Format(CultureInfo.InvariantCulture, "\"--record\" names a file in a folder that does not exist: {0}.", full);
        }

        // The first copy starts a record; it never adds to an older one.
        if (options.UpdateCheck && File.Exists(full))
        {
            return string.Format(CultureInfo.InvariantCulture,
                "\"--update-check\" starts a new record and does not replace a file: {0} already exists. Choose a new file name.", full);
        }

        return null;
    }

    // The arguments Velopack starts the updated copy with (its restartArgs):
    // "--update-check-after --test-root <root> --feed <feed> --record <record>
    // --track <track>", the first copy's own test root, feed, record and track.
    public static string[] RestartArguments(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (!options.UpdateCheck || options.TestRoot is null || options.Feed is null || options.UpdateRecordFile is null || options.Track is null)
        {
            throw new ArgumentException("Only the update check's first copy, with its test root, feed, record and track, starts another.", nameof(options));
        }

        return
        [
            TrialOptions.UpdateCheckAfterArgument,
            TrialOptions.TestRootArgument, Path.GetFullPath(options.TestRoot),
            TrialOptions.FeedArgument, Path.GetFullPath(options.Feed),
            TrialOptions.RecordArgument, Path.GetFullPath(options.UpdateRecordFile),
            TrialOptions.TrackArgument, TrackName(options.Track.Value),
        ];
    }

    // The track's word on the command line and in the record.
    public static string TrackName(AppUpdateChannel track) => track == AppUpdateChannel.Stable ? "stable" : "preview";

    // True when path lies below folder (not the folder itself).
    private static bool IsInside(string folder, string path)
    {
        string prefix = folder + Path.DirectorySeparatorChar;
        return path.StartsWith(prefix, PathComparison.Comparison) && path.Length > prefix.Length;
    }
}
