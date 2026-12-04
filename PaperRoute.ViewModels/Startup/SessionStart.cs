using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Startup;

// Start-up's step 3, "session" (start-up design 2.4, build 6 I3), in the view
// models because the core grants its internals to PaperRoute.ViewModels and
// not to PaperRoute.Desktop (the Friend rule, design 2.1): every Friend core
// item start-up uses is used here or in the trial's TrialStartup, never in
// the app (CoreSurface/friend-uses.txt). It runs before any data root is
// found, so the session it begins decides where every root lies:
//   --test-root   every root inside the test root (StorageEnvironment.
//                 RootOverride), for the start check; no library session
//   --snapshot-from  the trial's read-only snapshot (TrialStartup.StartSnapshot)
//   otherwise     the example's own session (TrialStartup.StartExample),
//                 seeded with the command line's Online services choices: a
//                 plain start and --example alike, as today, until W1a makes
//                 a plain start open the person's own library behind its
//                 three guards. Nothing here opens a person's library.
public static class SessionStart
{
    // Begins the session the options ask for, and returns the library
    // session the app shows, or null for a test root. The options step has
    // accepted the test root (TestRoot.RefusalFor) and the snapshot's folder.
    public static ILibrarySession? Begin(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (options.TestRoot is { } testRoot)
        {
            // The core's field for tests; this use is for tests too (design
            // 2.4a). It narrows where every root resolves and writes nothing.
            StorageEnvironment.RootOverride = Path.TrimEndingDirectorySeparator(Path.GetFullPath(testRoot));
            return null;
        }

        if (options.SnapshotFrom is { } folder)
        {
            return TrialStartup.StartSnapshot(folder, options.Today ?? DateTime.Today);
        }

        return TrialStartup.StartExample(DateTime.Today, OnlineSettingsFrom(options));
    }

    // The Online services choices the command line names ("--work-offline",
    // "--services-off=<id>,<id>"), read back by the core's own reader
    // (ExampleLibraryService.OnlineSettingsFrom, as Program.vb:117 does): the
    // example is seeded with them (start-up design M2; build 6, L1), and a
    // start check passes them on to the example it opens.
    public static OnlineServicesSettings OnlineSettingsFrom(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return ExampleLibraryService.OnlineSettingsFrom([.. options.OnlineArguments]);
    }

    // The end, "end-session": ends the library session and deletes the
    // example's or the snapshot's folder. Safe when Begin began nothing or
    // failed partway. A test root is the test's to delete.
    public static void End(ILibrarySession? session)
    {
        session?.Dispose();
        TrialStartup.End();
    }
}
