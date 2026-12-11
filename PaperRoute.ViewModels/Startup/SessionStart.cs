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
//   --example, or a check mode
//                 the example's own session (TrialStartup.StartExample),
//                 seeded with the command line's Online services choices, as
//                 today (Program.vb:49-50, 117). A check mode never opens the
//                 person's library (start-up design 2.4b), so the trial's
//                 checks that name no library keep the example
//   otherwise     nothing: a plain start of a person's opens the person's own
//                 library (start-up design question 4; build 6 W1a). Its
//                 roots are the core's defaults, and the app opens it only
//                 later, with this copy's hold and a storage step that passed
//                 (DiskLibrarySession.OpenOwn), behind its guards
//                 (OwnLibraryGuard).
public static class SessionStart
{
    // Begins the session the options ask for, and returns the library
    // session the app shows, or null for a test root and for a person's own
    // library (OpensTheOwnLibrary). The options step has accepted the test
    // root (TestRoot.RefusalFor) and the snapshot's folder.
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

        if (OpensTheOwnLibrary(options))
        {
            return null;
        }

        return TrialStartup.StartExample(DateTime.Today, OnlineSettingsFrom(options));
    }

    // A plain start of a person's: no library named, no test root and no
    // check mode. Its library is the person's own.
    public static bool OpensTheOwnLibrary(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return !options.Example && options.TestRoot is null && options.SnapshotFrom is null && !IsACheck(options);
    }

    // The trial's check modes, which run a fixed task with no person: none of
    // them opens the person's library.
    private static bool IsACheck(TrialOptions options) =>
        options.SelfCheck || options.MeasureFile is not null || options.PlatformCheckFile is not null || options.StartCheckFile is not null ||
        options.WindowCheckFile is not null || options.UpdateCheck || options.UpdateCheckAfter;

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
        EndLibrary(session);
        TrialStartup.End();
    }

    // Ends one library session: waits first for a save or load still running
    // on its worker, as today's shutdown waits for library work
    // (Form1.LibraryWork.vb:180-190; the save design's W-8), then disposes it.
    public static void EndLibrary(ILibrarySession? session)
    {
        session?.WaitForWork();
        session?.Dispose();
    }
}
