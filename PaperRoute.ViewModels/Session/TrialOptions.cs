using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.ViewModels.Session;

// The trial's command line (d1 1.3 Modes), as far as this step builds it:
//   (none)                     the person's own library (start-up design
//                              question 4; build 6 W1a): read, behind its
//                              guards (OwnLibraryGuard); the trial's checks
//                              below that name no library still open the
//                              example, since no check opens the person's
//                              library (SessionStart)
//   --snapshot-from <folder>   a read-only snapshot of the library in <folder>
//   --today yyyy-MM-dd         the session's day; only with --snapshot-from
//   --self-check               no window: load, check, exit 0 or 1
//   --measure <file>.json      a real window: time the rows of d1 6.3 on the
//                              library, write them as JSON, exit (d1 7.3)
//   --after-idle <side>        with --measure only: the run is one side of a
//                              with-and-without comparison of idle preparation
//                              (IdleSides.All, but for the scaling sides,
//                              which run headless only)
//   --platform-check <file>.json  a real window on the example: try the file
//                              dialog, the launcher and a restart once each,
//                              write the outcomes as JSON, exit (step 15)
//   --skip-file-dialog         with --platform-check only, for CI: leave the
//                              file dialog out and say so, then try the
//                              launcher and the restart (macOS design MC2,
//                              #451: GitHub's hosted Intel Mac never draws
//                              its file panel). Without it the check waits
//                              for the dialog as long as a person takes.
// and the start-up design's first arguments (2.1, 2.4a, 2.4b; build 6, I3):
//   --example                  the example, in a session of its own that is
//                              deleted at the end, as today's app opens it
//   --test-root <folder>       every storage root inside <folder>, an existing
//                              direct child of the temporary folder named
//                              PaperRoute-Test- and 8 hex digits (TestRoot)
//   --start-check <file>.json --action hold
//                              a check mode with no window: start-up's steps
//                              to the hold, then hold until another copy asks
//                              it to come forward, a SIGTERM (Linux, macOS) or
//                              60 s, and write what came (StartCheck); with
//                              --test-root, or with --example
//   --action no-home           the same check mode, whose data-root step
//                              fails as it does when the system names no home
//                              folder, so a test sees the no-window message
//                              off Windows (exit 1, the sentence on standard
//                              error)
// and the start-up design's relaunch arguments (2.3, 2.4b, 2.6; build 6, L1):
//   --action restart           the start check hands its hold to a replacement
//                              (HandOver), which it starts with the same
//                              arguments and --restarted-by
//   --action example           the start check opens the example with
//                              --self-check as a second copy, and records it
//   --action example-window    the same, with --window-check: a real window
//   --restarted-by <id>        this copy replaces process <id> in a restart:
//                              it waits for that copy's hold (HandOver.WaitForHold)
//   --window-check <file>.json a real window on the example, which writes its
//                              title at first render, waits 3 s and closes
//                              through the normal close path (WindowCheck)
//   --work-offline, --services-off=<id>,<id>
//                              the Online services choices the example is
//                              seeded with, as today's app passes them (#86);
//                              kept as given, and read by SessionStart
// and the release design's update check (2.7; build 22, U1):
//   --update-check --test-root <folder> --feed <folder> --record <file>.json
//   --track preview|stable     a check mode with no window and no library: an
//                              installed copy checks the feed folder for a
//                              newer version of its own channel, downloads it,
//                              writes what it did into the record and lets
//                              Velopack apply it and start the new version
//                              with --update-check-after (UpdateCheckRules)
//   --update-check-after       the same arguments: the copy Velopack started
//                              after the update adds what it is to the record
// and where a plain start keeps its files (wave 3):
//   --where-check              no window, no session, nothing created: one
//                              line for each folder and file a plain start
//                              would use (the data folder, the library's data
//                              folder, the lock and id files, the managed
//                              library folder, the two legacy folders the
//                              storage step migrates from, the come-forward
//                              socket, the logs folder), each with what
//                              decides it, through the functions the real
//                              start calls (WhereCheck); exit 0, or 1 when the
//                              system names no home folder. Alone: it goes
//                              with no other option
// "--snapshot" (a snapshot of the real profile, d1 step 14) is gone: a plain
// start opens the real profile itself (W1a), so the trial no longer refuses
// it by name, and like any word it does not know it is left to Avalonia.
// "--measure" and "--self-check" do not go together: one opens a window, the
// other none. "--platform-check" goes with none of "--self-check", "--measure"
// and "--snapshot-from". "--start-check" goes with none of the trial's modes
// and needs "--action"; "--test-root" is accepted only with "--start-check";
// "--example" chooses the library as "--test-root" and "--snapshot-from" do,
// so it goes with neither. "--window-check" opens the example's window, so it
// goes with none of the other modes and neither "--test-root" nor
// "--snapshot-from", and it needs "--example". "--update-check" and
// "--update-check-after" go with none of the other modes, nor "--example" or
// "--snapshot-from", and each needs "--test-root", "--feed", "--record" and
// "--track", which go with nothing else. Whether the file named may be written is checked after parsing
// (BoardMeasurementReport.RefusalFor for "--measure", PlatformCheckReport.RefusalFor
// for "--platform-check", StartCheck.RefusalFor for "--start-check",
// WindowCheck.RefusalFor for "--window-check", UpdateCheckRules.RefusalFor for
// the update check's feed and record), and the
// test root by TestRoot.RefusalFor, before any session starts.
// "--recovery-check" (RecoveryCheck; #421, build 6, LOADFAIL) makes, damages
// and restores a library of its own, so it needs "--test-root" and goes with
// no other mode, nor "--example" or "--snapshot-from"; its record is checked
// after parsing by RecoveryCheck.RefusalFor.
// Arguments the trial does not know are left to Avalonia, as before.
// Parsing reads no file and calls nothing in the core.
public sealed class TrialOptions
{
    public const string SnapshotFromArgument = "--snapshot-from";
    public const string TodayArgument = "--today";
    public const string MeasureArgument = "--measure";
    public const string PlatformCheckArgument = "--platform-check";
    public const string SkipFileDialogArgument = "--skip-file-dialog";
    public const string AfterIdleArgument = "--after-idle";
    // The core's own word, which today's app opens the example with; a
    // constant, so naming it calls nothing in the core.
    public const string ExampleArgument = ExampleLibraryService.Argument;
    public const string TestRootArgument = "--test-root";
    public const string StartCheckArgument = "--start-check";
    public const string ActionArgument = "--action";
    public const string RestartedByArgument = HandOver.RestartedByArgument;
    public const string WindowCheckArgument = "--window-check";
    public const string UpdateCheckArgument = "--update-check";
    public const string UpdateCheckAfterArgument = "--update-check-after";
    public const string FeedArgument = "--feed";
    public const string RecordArgument = "--record";
    public const string TrackArgument = "--track";
    public const string WhereCheckArgument = "--where-check";
    // == The recovery check (#421, build 6, LOADFAIL) ==
    public const string RecoveryCheckArgument = "--recovery-check";
    public const string TodayFormat = "yyyy-MM-dd";

    private readonly List<string> _online = [];

    private TrialOptions()
    {
    }

    // The folder named after --snapshot-from, or null for none.
    public string? SnapshotFrom { get; private set; }

    // The day after --today, or null for the computer's date.
    public DateTime? Today { get; private set; }

    public bool SelfCheck { get; private set; }

    // The JSON file named after --measure, or null when not measuring.
    public string? MeasureFile { get; private set; }

    // The idle side named after --after-idle (IdleSides), or null.
    public string? AfterIdle { get; private set; }

    // The JSON file named after --platform-check, or null.
    public string? PlatformCheckFile { get; private set; }

    // --skip-file-dialog: the platform check leaves its file dialog out.
    public bool SkipFileDialog { get; private set; }

    // --example: the example library, by name.
    public bool Example { get; private set; }

    // The folder named after --test-root, or null.
    public string? TestRoot { get; private set; }

    // The JSON record named after --start-check, or null when not a check.
    public string? StartCheckFile { get; private set; }

    // What --action names; set only with --start-check.
    public StartCheckAction? Action { get; private set; }

    // The process id after --restarted-by, or null for a start that replaces
    // no copy.
    public int? RestartedBy { get; private set; }

    // The JSON record named after --window-check, or null.
    public string? WindowCheckFile { get; private set; }

    // --update-check: the first copy of the update check.
    public bool UpdateCheck { get; private set; }

    // --update-check-after: the copy Velopack started after the update.
    public bool UpdateCheckAfter { get; private set; }

    // The folder named after --feed, or null.
    public string? Feed { get; private set; }

    // The JSON record named after --record, or null.
    public string? UpdateRecordFile { get; private set; }

    // The track named after --track, or null.
    public AppUpdateChannel? Track { get; private set; }

    // --where-check: print where a plain start keeps its files, and stop.
    public bool WhereCheck { get; private set; }

    // == The recovery check (#421, build 6, LOADFAIL) ==
    // The JSON record named after --recovery-check, or null.
    public string? RecoveryCheckFile { get; private set; }

    // "--work-offline" and "--services-off=..." as given, in order: the
    // example's Online services choices, which SessionStart reads through the
    // core (parsing calls nothing in it).
    public IReadOnlyList<string> OnlineArguments => _online;

    // True with the options, or false with a plain message.
    public static bool TryParse(
        IReadOnlyList<string> args,
        [NotNullWhen(true)] out TrialOptions? options,
        [NotNullWhen(false)] out string? error)
    {
        ArgumentNullException.ThrowIfNull(args);
        var parsed = new TrialOptions();
        options = null;
        for (int index = 0; index < args.Count; index++)
        {
            string argument = args[index] ?? string.Empty;
            if (Is(argument, TrialStartup.SelfCheckArgument))
            {
                parsed.SelfCheck = true;
            }
            else if (Is(argument, SnapshotFromArgument))
            {
                if (parsed.SnapshotFrom is not null)
                {
                    error = "\"--snapshot-from\" is given twice.";
                    return false;
                }

                if (index + 1 >= args.Count || string.IsNullOrWhiteSpace(args[index + 1]) || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error = "\"--snapshot-from\" needs the folder of a library after it.";
                    return false;
                }

                parsed.SnapshotFrom = args[++index];
            }
            else if (Is(argument, TodayArgument))
            {
                if (parsed.Today is not null)
                {
                    error = "\"--today\" is given twice.";
                    return false;
                }

                if (index + 1 >= args.Count ||
                    !DateTime.TryParseExact(args[index + 1], TodayFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime day))
                {
                    error = "\"--today\" needs a date written " + TodayFormat + ", such as 2026-10-16.";
                    return false;
                }

                parsed.Today = day.Date;
                index++;
            }
            else if (Is(argument, MeasureArgument))
            {
                if (parsed.MeasureFile is not null)
                {
                    error = "\"--measure\" is given twice.";
                    return false;
                }

                if (index + 1 >= args.Count || string.IsNullOrWhiteSpace(args[index + 1]) || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error = "\"--measure\" needs the full path of the JSON file to write after it.";
                    return false;
                }

                parsed.MeasureFile = args[++index];
            }
            else if (Is(argument, AfterIdleArgument))
            {
                if (parsed.AfterIdle is not null)
                {
                    error = "\"--after-idle\" is given twice.";
                    return false;
                }

                if (index + 1 >= args.Count || !Measurement.IdleSides.IsKnown(args[index + 1]))
                {
                    error = "\"--after-idle\" needs one of " + string.Join(", ", Measurement.IdleSides.All.Where(side => !Measurement.IdleSides.HeadlessOnly(side))) + " after it.";
                    return false;
                }

                // "--after-idle" runs in a real window, which cannot change
                // its own display scaling.
                if (Measurement.IdleSides.HeadlessOnly(args[index + 1]))
                {
                    error = $"\"--after-idle {args[index + 1]}\" changes the display scaling, which a real window cannot do by itself; that side runs headless only.";
                    return false;
                }

                parsed.AfterIdle = args[++index];
            }
            else if (Is(argument, PlatformCheckArgument))
            {
                if (parsed.PlatformCheckFile is not null)
                {
                    error = "\"--platform-check\" is given twice.";
                    return false;
                }

                if (index + 1 >= args.Count || string.IsNullOrWhiteSpace(args[index + 1]) || args[index + 1].StartsWith("--", StringComparison.Ordinal))
                {
                    error = "\"--platform-check\" needs the full path of the JSON file to write after it.";
                    return false;
                }

                parsed.PlatformCheckFile = args[++index];
            }
            else if (Is(argument, SkipFileDialogArgument))
            {
                parsed.SkipFileDialog = true;
            }
            else if (Is(argument, ExampleArgument))
            {
                parsed.Example = true;
            }
            else if (Is(argument, TestRootArgument))
            {
                if (parsed.TestRoot is not null)
                {
                    error = "\"--test-root\" is given twice.";
                    return false;
                }

                if (!HasValue(args, index))
                {
                    error = "\"--test-root\" needs the full path of a folder made for the test after it.";
                    return false;
                }

                parsed.TestRoot = args[++index];
            }
            else if (Is(argument, StartCheckArgument))
            {
                if (parsed.StartCheckFile is not null)
                {
                    error = "\"--start-check\" is given twice.";
                    return false;
                }

                if (!HasValue(args, index))
                {
                    error = "\"--start-check\" needs the full path of the JSON file to write after it.";
                    return false;
                }

                parsed.StartCheckFile = args[++index];
            }
            else if (Is(argument, ActionArgument))
            {
                if (parsed.Action is not null)
                {
                    error = "\"--action\" is given twice.";
                    return false;
                }

                StartCheckAction? action = index + 1 < args.Count ? StartCheckActions.Parse(args[index + 1]) : null;
                if (action is null)
                {
                    error = "\"--action\" needs one of: " + string.Join(", ", StartCheckActions.Names) + ".";
                    return false;
                }

                parsed.Action = action;
                index++;
            }
            else if (Is(argument, RestartedByArgument))
            {
                if (parsed.RestartedBy is not null)
                {
                    error = "\"--restarted-by\" is given twice.";
                    return false;
                }

                if (index + 1 >= args.Count ||
                    !int.TryParse(args[index + 1], NumberStyles.None, CultureInfo.InvariantCulture, out int processId) || processId <= 0)
                {
                    error = "\"--restarted-by\" needs the id of the process this copy replaces after it.";
                    return false;
                }

                parsed.RestartedBy = processId;
                index++;
            }
            else if (Is(argument, WindowCheckArgument))
            {
                if (parsed.WindowCheckFile is not null)
                {
                    error = "\"--window-check\" is given twice.";
                    return false;
                }

                if (!HasValue(args, index))
                {
                    error = "\"--window-check\" needs the full path of the JSON file to write after it.";
                    return false;
                }

                parsed.WindowCheckFile = args[++index];
            }
            else if (Is(argument, UpdateCheckArgument))
            {
                parsed.UpdateCheck = true;
            }
            else if (Is(argument, UpdateCheckAfterArgument))
            {
                parsed.UpdateCheckAfter = true;
            }
            else if (Is(argument, FeedArgument))
            {
                if (parsed.Feed is not null)
                {
                    error = "\"--feed\" is given twice.";
                    return false;
                }

                if (!HasValue(args, index))
                {
                    error = "\"--feed\" needs the full path of the folder that holds the update feed after it.";
                    return false;
                }

                parsed.Feed = args[++index];
            }
            else if (Is(argument, RecordArgument))
            {
                if (parsed.UpdateRecordFile is not null)
                {
                    error = "\"--record\" is given twice.";
                    return false;
                }

                if (!HasValue(args, index))
                {
                    error = "\"--record\" needs the full path of the JSON file to write after it.";
                    return false;
                }

                parsed.UpdateRecordFile = args[++index];
            }
            else if (Is(argument, TrackArgument))
            {
                if (parsed.Track is not null)
                {
                    error = "\"--track\" is given twice.";
                    return false;
                }

                AppUpdateChannel? track = index + 1 < args.Count ? TrackNamed(args[index + 1]) : null;
                if (track is null)
                {
                    error = "\"--track\" needs preview or stable after it.";
                    return false;
                }

                parsed.Track = track;
                index++;
            }
            else if (Is(argument, WhereCheckArgument))
            {
                parsed.WhereCheck = true;
            }
            else if (Is(argument, RecoveryCheckArgument))
            {
                // == The recovery check (#421, build 6, LOADFAIL) ==
                if (parsed.RecoveryCheckFile is not null)
                {
                    error = "\"--recovery-check\" is given twice.";
                    return false;
                }

                if (!HasValue(args, index))
                {
                    error = "\"--recovery-check\" needs the full path of the JSON file to write after it.";
                    return false;
                }

                parsed.RecoveryCheckFile = args[++index];
            }
            else if (Is(argument, ExampleLibraryService.WorkOfflineArgument) ||
                argument.StartsWith(ExampleLibraryService.ServicesOffArgument, StringComparison.OrdinalIgnoreCase))
            {
                parsed._online.Add(argument);
            }
        }

        if (parsed.WhereCheck && OthersThanWhereCheck(parsed))
        {
            error = "\"--where-check\" prints where a plain start keeps its files and starts nothing: give it alone.";
            return false;
        }

        // == The recovery check (#421, build 6, LOADFAIL) ==
        if (RecoveryCheckRefusal(parsed) is { } recoveryError)
        {
            error = recoveryError;
            return false;
        }

        if (parsed.WindowCheckFile is not null &&
            (parsed.SelfCheck || parsed.MeasureFile is not null || parsed.PlatformCheckFile is not null || parsed.StartCheckFile is not null ||
             parsed.SnapshotFrom is not null || parsed.TestRoot is not null))
        {
            error = "\"--window-check\" opens the example's window and checks it: leave out \"--self-check\", \"--measure\", " +
                "\"--platform-check\", \"--start-check\", \"--test-root\" and \"--snapshot-from\".";
            return false;
        }

        // A check mode never opens the person's library (start-up design
        // 2.4b), and W1a makes a plain start open it, so the window check
        // names the example itself, as the start check names a test root or
        // the example.
        if (parsed.WindowCheckFile is not null && !parsed.Example)
        {
            error = "\"--window-check\" needs \"--example\": it never opens your own library.";
            return false;
        }

        if (UpdateCheckRefusal(parsed) is { } updateError)
        {
            error = updateError;
            return false;
        }

        if (parsed.Today is not null && parsed.SnapshotFrom is null)
        {
            error = "\"--today\" is accepted only with \"--snapshot-from\".";
            return false;
        }

        if (parsed.AfterIdle is not null && parsed.MeasureFile is null)
        {
            error = "\"--after-idle\" is accepted only with \"--measure\".";
            return false;
        }

        if (parsed.MeasureFile is not null && parsed.SelfCheck)
        {
            error = "\"--measure\" opens a window and \"--self-check\" opens none: give one or the other.";
            return false;
        }

        if (parsed.PlatformCheckFile is not null && parsed.SelfCheck)
        {
            error = "\"--platform-check\" opens a window and \"--self-check\" opens none: give one or the other.";
            return false;
        }

        if (parsed.PlatformCheckFile is not null && parsed.MeasureFile is not null)
        {
            error = "\"--platform-check\" and \"--measure\" each run their own check in the window: give one or the other.";
            return false;
        }

        if (parsed.PlatformCheckFile is not null && parsed.SnapshotFrom is not null)
        {
            error = "\"--platform-check\" runs on the example library only: leave out \"--snapshot-from\".";
            return false;
        }

        if (parsed.SkipFileDialog && parsed.PlatformCheckFile is null)
        {
            error = "\"--skip-file-dialog\" is accepted only with \"--platform-check\".";
            return false;
        }

        if (parsed.StartCheckFile is null)
        {
            if (parsed.Action is not null)
            {
                error = "\"--action\" is accepted only with \"--start-check\".";
                return false;
            }

            if (parsed.TestRoot is not null && !parsed.UpdateCheck && !parsed.UpdateCheckAfter && parsed.RecoveryCheckFile is null)
            {
                error = "\"--test-root\" is accepted only with \"--start-check\", \"--update-check\", \"--update-check-after\" or \"--recovery-check\" in this build.";
                return false;
            }
        }
        else
        {
            if (parsed.Action is null)
            {
                error = "\"--start-check\" needs \"--action\" and one of: " + string.Join(", ", StartCheckActions.Names) + ".";
                return false;
            }

            if (parsed.SelfCheck || parsed.MeasureFile is not null || parsed.PlatformCheckFile is not null || parsed.SnapshotFrom is not null)
            {
                error = "\"--start-check\" runs its own check with no window: leave out \"--self-check\", \"--measure\", " +
                    "\"--platform-check\" and \"--snapshot-from\".";
                return false;
            }

            if (parsed.TestRoot is null && !parsed.Example)
            {
                error = "\"--start-check\" needs \"--test-root <folder>\" or \"--example\": it never opens your own library.";
                return false;
            }
        }

        if (parsed.Example && (parsed.TestRoot is not null || parsed.SnapshotFrom is not null))
        {
            error = "\"--example\" opens the example library: leave out \"--test-root\" and \"--snapshot-from\".";
            return false;
        }

        options = parsed;
        error = null;
        return true;
    }

    // == The recovery check (#421, build 6, LOADFAIL) ==
    // Why the recovery check's arguments cannot run together, or null. The
    // check damages the library it opens, so it never opens a person's own,
    // the example or a snapshot: it needs a test root, where it makes that
    // library itself, and it goes with no other mode.
    private static string? RecoveryCheckRefusal(TrialOptions parsed)
    {
        if (parsed.RecoveryCheckFile is null)
        {
            return null;
        }

        if (parsed.WhereCheck || parsed.SelfCheck || parsed.MeasureFile is not null || parsed.PlatformCheckFile is not null ||
            parsed.StartCheckFile is not null || parsed.Action is not null || parsed.WindowCheckFile is not null ||
            parsed.UpdateCheck || parsed.UpdateCheckAfter || parsed.SnapshotFrom is not null || parsed.Example)
        {
            return "\"--recovery-check\" makes a library of its own, damages it and restores it: leave out every other check, " +
                "\"--example\" and \"--snapshot-from\".";
        }

        return parsed.TestRoot is null
            ? "\"--recovery-check\" needs \"--test-root <folder>\": it never opens your own library."
            : null;
    }

    // Whether any option but --where-check was given.
    private static bool OthersThanWhereCheck(TrialOptions parsed) =>
        parsed.SelfCheck || parsed.SnapshotFrom is not null || parsed.Today is not null || parsed.MeasureFile is not null ||
        parsed.AfterIdle is not null || parsed.PlatformCheckFile is not null || parsed.SkipFileDialog || parsed.Example ||
        parsed.TestRoot is not null || parsed.StartCheckFile is not null || parsed.Action is not null || parsed.RestartedBy is not null ||
        parsed.WindowCheckFile is not null || parsed.UpdateCheck || parsed.UpdateCheckAfter || parsed.Feed is not null ||
        parsed.UpdateRecordFile is not null || parsed.Track is not null || parsed._online.Count > 0;

    // Why the update check's arguments cannot run together, or null. The
    // check never opens a library or a window (release design 2.7): it names
    // a test root, and the folders it reads and the record it writes must lie
    // in that root (UpdateCheckRules.RefusalFor, after parsing). Both of its
    // copies take the same four arguments, so that the copy Velopack starts
    // after the update stays in the same test root.
    private static string? UpdateCheckRefusal(TrialOptions parsed)
    {
        if (!parsed.UpdateCheck && !parsed.UpdateCheckAfter)
        {
            return parsed.Feed is not null || parsed.UpdateRecordFile is not null || parsed.Track is not null
                ? "\"--feed\", \"--record\" and \"--track\" are accepted only with \"--update-check\" or \"--update-check-after\"."
                : null;
        }

        string mode = parsed.UpdateCheck ? UpdateCheckArgument : UpdateCheckAfterArgument;
        if (parsed.UpdateCheck && parsed.UpdateCheckAfter)
        {
            return "\"--update-check\" starts the update check and \"--update-check-after\" is its copy after the update: give one or the other.";
        }

        if (parsed.SelfCheck || parsed.MeasureFile is not null || parsed.PlatformCheckFile is not null || parsed.StartCheckFile is not null ||
            parsed.WindowCheckFile is not null || parsed.SnapshotFrom is not null || parsed.Example || parsed.Action is not null)
        {
            return $"\"{mode}\" runs its own check with no window and no library: leave out \"--self-check\", \"--measure\", " +
                "\"--platform-check\", \"--start-check\", \"--action\", \"--window-check\", \"--example\" and \"--snapshot-from\".";
        }

        if (parsed.TestRoot is null)
        {
            return $"\"{mode}\" needs \"--test-root <folder>\": it never opens your own library, and its feed and record lie in the test root.";
        }

        if (parsed.Feed is null || parsed.UpdateRecordFile is null || parsed.Track is null)
        {
            return $"\"{mode}\" needs \"--feed <folder>\", \"--record <file>.json\" and \"--track preview\" or \"--track stable\".";
        }

        return null;
    }

    // The track a word names: preview or stable, as the release matrix names
    // the tracks; null for any other word.
    private static AppUpdateChannel? TrackNamed(string? word) => word?.Trim().ToLowerInvariant() switch
    {
        "preview" => AppUpdateChannel.Preview,
        "stable" => AppUpdateChannel.Stable,
        _ => null,
    };

    // True when a value follows args[index]: not blank, and not another argument.
    private static bool HasValue(IReadOnlyList<string> args, int index) =>
        index + 1 < args.Count && !string.IsNullOrWhiteSpace(args[index + 1]) && !args[index + 1].StartsWith("--", StringComparison.Ordinal);

    private static bool Is(string argument, string name) => string.Equals(argument, name, StringComparison.OrdinalIgnoreCase);
}
