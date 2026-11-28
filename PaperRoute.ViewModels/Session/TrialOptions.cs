using System.Diagnostics.CodeAnalysis;
using System.Globalization;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.ViewModels.Session;

// The trial's command line (d1 1.3 Modes), as far as this step builds it:
//   (none)                     the example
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
// and the start-up design's first arguments (2.1, 2.4a, 2.4b; build 6, I3):
//   --example                  the example, as a plain start opens it until
//                              W1a makes a plain start open the person's own
//                              library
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
// "--snapshot" (the real profile, d1 step 14) is not built, and says so.
// "--measure" and "--self-check" do not go together: one opens a window, the
// other none. "--platform-check" goes with none of "--self-check", "--measure"
// and "--snapshot-from". "--start-check" goes with none of the trial's modes
// and needs "--action"; "--test-root" is accepted only with "--start-check";
// "--example" chooses the library as "--test-root" and "--snapshot-from" do,
// so it goes with neither. Whether the file named may be written is checked after parsing
// (BoardMeasurementReport.RefusalFor for "--measure", PlatformCheckReport.RefusalFor
// for "--platform-check", StartCheck.RefusalFor for "--start-check"), and the
// test root by TestRoot.RefusalFor, before any session starts.
// Arguments the trial does not know are left to Avalonia, as before.
// Parsing reads no file and calls nothing in the core.
public sealed class TrialOptions
{
    public const string SnapshotFromArgument = "--snapshot-from";
    public const string TodayArgument = "--today";
    public const string SnapshotArgument = "--snapshot";
    public const string MeasureArgument = "--measure";
    public const string PlatformCheckArgument = "--platform-check";
    public const string AfterIdleArgument = "--after-idle";
    // The core's own word, which today's app opens the example with; a
    // constant, so naming it calls nothing in the core.
    public const string ExampleArgument = ExampleLibraryService.Argument;
    public const string TestRootArgument = "--test-root";
    public const string StartCheckArgument = "--start-check";
    public const string ActionArgument = "--action";
    public const string TodayFormat = "yyyy-MM-dd";

    private TrialOptions()
    {
    }

    // The folder named after --snapshot-from, or null for the example.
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

    // --example: the example library, by name.
    public bool Example { get; private set; }

    // The folder named after --test-root, or null.
    public string? TestRoot { get; private set; }

    // The JSON record named after --start-check, or null when not a check.
    public string? StartCheckFile { get; private set; }

    // What --action names; set only with --start-check.
    public StartCheckAction? Action { get; private set; }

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
            else if (Is(argument, SnapshotArgument))
            {
                error = "\"--snapshot\" (a copy of your own PaperRoute library) is not part of this trial build. " +
                    "Use \"--snapshot-from <folder>\" with a library folder made for testing.";
                return false;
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

        if (parsed.StartCheckFile is null)
        {
            if (parsed.Action is not null)
            {
                error = "\"--action\" is accepted only with \"--start-check\".";
                return false;
            }

            if (parsed.TestRoot is not null)
            {
                error = "\"--test-root\" is accepted only with \"--start-check\" in this build.";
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

    // True when a value follows args[index]: not blank, and not another argument.
    private static bool HasValue(IReadOnlyList<string> args, int index) =>
        index + 1 < args.Count && !string.IsNullOrWhiteSpace(args[index + 1]) && !args[index + 1].StartsWith("--", StringComparison.Ordinal);

    private static bool Is(string argument, string name) => string.Equals(argument, name, StringComparison.OrdinalIgnoreCase);
}
