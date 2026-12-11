using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Platform;

namespace PaperRoute.Desktop.Startup;

// "--where-check" (TrialOptions): where a plain start keeps its files, one
// line each, "<what>: <path> (<what decides it>)", and nothing created. Every
// path comes from the function the real start calls for it: the data root
// from the steps' own data-root step (DesktopStartupSteps.FindDataRoot, the
// core's StorageMigrationService.CurrentDataRoot), the library's data folder
// as DiskLibrarySession.OpenOwn makes it, the managed library and the two
// legacy folders from the core's resolvers the storage step uses, the logs
// folder from StorageLocations, and the lock, id and socket from this
// system's single-instance form (UnixSingleInstance; on Windows the named
// mutex and event of WindowsSingleInstance, which are no files). None of
// these reads or makes a folder: each is Path.Combine over the system's
// answer for a folder of the user's, asked without creating it.
public static class WhereCheck
{
    // The line for a data root that cannot be found, before exit code 1.
    public const string NoHomeLine = "data folder: none (the system names no home folder, so a plain start stops with exit code 1)";

    // The lines, over the data root the steps found.
    public static IReadOnlyList<WhereLine> Lines(string dataRoot)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataRoot);
        string profile = StorageEnvironment.IsDevelopmentProfile() ? "the development profile" : "the standard profile";
        var lines = new List<WhereLine>
        {
            new("data folder", dataRoot,
                $"the system's local application data folder and the folder name {StorageEnvironment.DataFolderName()} of {profile}; " +
                "PAPERROUTE_DEV_STORAGE or a debugger choose the development profile"),
            new("library data folder", Path.Combine(dataRoot, "data"), "the data folder's \"data\" folder, which the library opens, as DiskLibrarySession.OpenOwn makes it"),
            new("managed library folder", StorageMigrationService.CurrentManagedLibraryRoot(),
                $"the system's Documents folder and the folder name {StorageEnvironment.ManagedLibraryFolderName()} of {profile}"),
            new("legacy data folder", StorageMigrationService.LegacyDataRoot(),
                $"the folder name {StorageEnvironment.LegacyDataFolderName()}; the storage step moves it to the data folder when that is empty"),
            new("legacy managed library folder", StorageMigrationService.LegacyManagedLibraryRoot(),
                $"the folder name {StorageEnvironment.LegacyManagedLibraryFolderName()}; the storage step moves it to the managed library folder"),
            new("logs folder", StorageLocations.LogsFolder(), "the data folder's \"logs\" folder, where error reports go"),
        };

        if (OperatingSystem.IsWindows())
        {
            string key = SingleInstanceService.KeyFor(dataRoot);
            lines.Add(new("lock", WindowsSingleInstance.InstanceName(key), "a named mutex over the data folder's path, PaperRoute 1.0.x's key, no file"));
            lines.Add(new("id file", "none", "Windows names the mutex and the event by the key, so there is no id file"));
            lines.Add(new("socket", WindowsSingleInstance.ActivateName(key), "a named event a second copy sets to bring this window forward, no file"));
        }
        else
        {
            lines.Add(new("lock file", UnixSingleInstance.LockFileFor(dataRoot), "beside the data folder, never inside it: the folder's name and " + UnixSingleInstance.LockSuffix));
            lines.Add(new("id file", UnixSingleInstance.IdFileFor(dataRoot), "beside the lock file; 32 hex digits written once, while holding the lock"));
            lines.Add(new("socket", Path.Combine(UnixSingleInstance.DefaultSocketFolder(), "paperroute-<first 16 digits of the id>.sock"),
                OperatingSystem.IsLinux()
                    ? "XDG_RUNTIME_DIR when it names a folder, else the temporary folder"
                    : "the temporary folder, the per-user TMPDIR"));
        }

        return lines;
    }

    // Writes the lines over the data root findDataRoot gives and returns the
    // exit code: 0, or 1 with NoHomeLine when no data root can be found, as a
    // plain start stops then (StartupSequence.NoHomeFolderExitCode).
    public static int Run(Func<string> findDataRoot, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(findDataRoot);
        ArgumentNullException.ThrowIfNull(output);
        string dataRoot;
        try
        {
            dataRoot = findDataRoot();
        }
        catch (InvalidOperationException)
        {
            dataRoot = string.Empty;
        }

        if (string.IsNullOrWhiteSpace(dataRoot) || !Path.IsPathFullyQualified(dataRoot))
        {
            output.WriteLine(NoHomeLine);
            return ViewModels.Startup.StartupSequence.NoHomeFolderExitCode;
        }

        foreach (WhereLine line in Lines(dataRoot))
        {
            output.WriteLine(line.ToString());
        }

        return 0;
    }
}

// One line of the where check.
public sealed record WhereLine(string What, string Path, string DecidedBy)
{
    public override string ToString() => $"{What}: {Path} ({DecidedBy})";
}
