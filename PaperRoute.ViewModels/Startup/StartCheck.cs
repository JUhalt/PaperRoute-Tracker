using System.Globalization;
using System.Text;
using System.Text.Json;
using PaperRoute.ViewModels.Measurement;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Startup;

// What "--action" names after "--start-check" (start-up design 2.4b).
public enum StartCheckAction
{
    // Start-up's steps to the hold, then hold (build 6, I3).
    Hold,

    // The same, but the data-root step fails as it does when the system names
    // no home folder, so the no-window message is shown by a real process.
    NoHome,

    // Takes the hold, then hands it to a replacement it starts through the
    // relauncher (HandOver), and ends (build 6, L1). The replacement, started
    // with the same arguments and "--restarted-by", waits for the hold, then
    // holds as "hold" does and writes its own record beside this one.
    Restart,

    // Opens the example as a second copy with "--self-check" through the
    // relauncher, waits for it and records its exit code (L1, the fast half).
    Example,

    // The same with "--window-check": the second copy opens the example's real
    // window (L1, the real half).
    ExampleWindow,
}

public static class StartCheckActions
{
    public static IReadOnlyList<string> Names { get; } = ["hold", "no-home", "restart", "example", "example-window"];

    // The action a name stands for, or null for a name no action has.
    public static StartCheckAction? Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "hold" => StartCheckAction.Hold,
        "no-home" => StartCheckAction.NoHome,
        "restart" => StartCheckAction.Restart,
        "example" => StartCheckAction.Example,
        "example-window" => StartCheckAction.ExampleWindow,
        _ => null,
    };

    // The name the record gives the action.
    public static string NameOf(StartCheckAction action) => Names[(int)action];
}

// The start check (start-up design 2.4b, build 6 I3): a check mode that runs
// start-up's real steps with no window and no person, and writes a JSON
// record. The "hold" action takes the hold on its library as any start does
// (step 6), then holds it until another copy asks it to come forward, a
// SIGTERM ends it (Linux and macOS) or the limit passes, and records which.
// A second copy started the same way stops at step 6 with exit code 3 and
// writes nothing. The record says only fixed words and the data root, with
// the person's names and folders taken out (PrivacyScrubber); it never names
// the person's library, because a start check runs only on a test root or
// the example. W1a adds the storage step before the hold's wait.
//
// L1's actions (2.4b) open no dialog, so no restart or example evidence waits
// behind one (#439, #451): "restart" hands the hold over and records the
// form it started from; the replacement records that it waited and then
// held, and the form it runs from, in "<record>.replacement.json"; "example"
// and "example-window" start the example through the relauncher and record
// its exit code, and the window's copy writes "<record>.window.json"
// (WindowCheck).
public static class StartCheck
{
    public const string Mode = "start-check";

    public const int FormatVersion = 1;

    // The line the hold action writes to standard output once it holds its
    // library and listens, so a test waits on it rather than on a clock.
    public const string HoldingLine = "start-check: holding";

    public const string CameForward = "come-forward";

    public const string Sigterm = "sigterm";

    public const string TimeLimit = "time limit";

    // How long the hold action holds when nothing asks it to stop.
    public static readonly TimeSpan HoldLimit = TimeSpan.FromSeconds(60);

    // The states of L1's records.
    public const string HandingOver = "handing over";
    public const string HandedOver = "handed over";
    public const string RestartFailed = "restart failed";
    public const string Ended = "ended";

    // Beside the record: the replacement's (restart) and the window's
    // (example-window).
    public const string ReplacementSuffix = ".replacement.json";
    public const string WindowSuffix = ".window.json";

    // How long the example's copy may take: its self-check, or its window's
    // first render, 3 s and close. The Intel Mac runner is about four times
    // slower than the others (#451), and a hung copy is stopped at the limit,
    // inside the test runs' 5-minute limit for a hung test.
    public static readonly TimeSpan ExampleLimit = TimeSpan.FromMinutes(3);

    public const string ExistingFileMessage =
        "The start check does not replace a file: {0} already exists. Choose a new file name.";

    // Why the check may not write its record at path, or null when it may:
    // the rule "--measure" follows (BoardMeasurementReport.RefusalFor), in this
    // mode's words, and a path that exists already is refused, so a mistyped
    // path never replaces another file.
    public static string? RefusalFor(string path, IEnumerable<string>? alsoRefuse = null)
    {
        string? refusal = BoardMeasurementReport.RefusalFor(path, TrialOptions.StartCheckArgument, "start check", alsoRefuse);
        if (refusal is not null)
        {
            return refusal;
        }

        string full = Path.GetFullPath(path);
        return File.Exists(full) || Directory.Exists(full)
            ? string.Format(CultureInfo.InvariantCulture, ExistingFileMessage, full)
            : null;
    }

    // The hold action, once start-up's step 6 has taken the hold: writes the
    // record ("holding"), listens for come-forward requests (one that came
    // before is delivered at once), writes HoldingLine, waits for the first
    // of a request, stop (the SIGTERM) and the limit, writes the record again
    // with what ended it, and returns the exit code: 0, or 1 when the record
    // could not be written. A replacement of the restart action holds the
    // same way, and its record also names the action, the copy it replaced
    // (restartedBy) and its own process id.
    public static int Hold(IInstanceHold hold, string recordPath, TimeSpan limit, CancellationToken stop, TextWriter output, PrivacyScrubber scrubber,
        StartCheckAction action = StartCheckAction.Hold, int? restartedBy = null)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scrubber);

        var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        string dataRoot = scrubber.Scrub(hold.DataRoot);
        RelaunchTarget? ownTarget = restartedBy is null ? null : RelaunchTarget.ForThisProcess();
        if (!TryWrite(recordPath, HoldRecord(dataRoot, endedBy: null, action, restartedBy, ownTarget)))
        {
            return 1;
        }

        using CancellationTokenRegistration onStop = stop.Register(() => ended.TrySetResult(Sigterm));
        using var timer = new Timer(_ => ended.TrySetResult(TimeLimit), null, limit, Timeout.InfiniteTimeSpan);
        hold.Listen(() => ended.TrySetResult(CameForward));
        output.WriteLine(HoldingLine);
        output.Flush();

        // No synchronization context here, so blocking cannot deadlock.
        string endedBy = ended.Task.GetAwaiter().GetResult();
        return TryWrite(recordPath, HoldRecord(dataRoot, endedBy, action, restartedBy, ownTarget)) ? 0 : 1;
    }

    // The restart action, once start-up's step 6 has taken the hold: writes
    // the record ("handing over"), hands the hold over (HandOver.Restart: the
    // replacement is started with the arguments of this start and
    // "--restarted-by"), and writes the record again with the form it started
    // from, or with the notice and the reason when the replacement could not
    // be started. Returns 0 when it handed over, else 1. This copy then ends,
    // and its hold with it, which is the replacement's signal.
    public static int Restart(IInstanceHold hold, string recordPath, HandOver handOver, IReadOnlyList<string> argumentsOfThisStart,
        TextWriter output, PrivacyScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        ArgumentNullException.ThrowIfNull(handOver);
        ArgumentNullException.ThrowIfNull(argumentsOfThisStart);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scrubber);

        string dataRoot = scrubber.Scrub(hold.DataRoot);
        string action = StartCheckActions.NameOf(StartCheckAction.Restart);
        if (!TryWrite(recordPath, Record(action, HandingOver, dataRoot)))
        {
            return 1;
        }

        HandOverOutcome outcome = handOver.Restart(argumentsOfThisStart, shutdown: () => { });
        string state = outcome.HandedOver ? HandedOver : RestartFailed;
        output.WriteLine($"start-check: {state}");
        output.Flush();
        var record = Record(action, state, dataRoot);
        record.Add(("startedFrom", outcome.Target.Source));
        record.Add(("program", outcome.Target.ProgramFile is { } program ? RelaunchTarget.FileNameOf(program) : null));
        record.Add(("notice", outcome.Notice));
        record.Add(("whyNot", outcome.WhyNot is null ? null : scrubber.Scrub(outcome.WhyNot)));
        return TryWrite(recordPath, record) && outcome.HandedOver ? 0 : 1;
    }

    // The example and example-window actions: start the example as a second
    // copy through the relauncher, with ExampleLaunch's arguments for the
    // Online services choices given and then "--self-check", or
    // "--window-check <windowRecord>"; wait for it within the limit, stopping
    // it after; and write the record: the form it started from, the program's
    // file name, and the copy's exit code. Returns 0 when the copy started
    // and exited 0, else 1.
    public static int OpenExample(IInstanceHold hold, string recordPath, IRelauncher relauncher, OnlineServicesSettings? online, string? windowRecord,
        TimeSpan limit, TextWriter output, PrivacyScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        ArgumentNullException.ThrowIfNull(relauncher);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scrubber);

        string dataRoot = scrubber.Scrub(hold.DataRoot);
        string action = StartCheckActions.NameOf(windowRecord is null ? StartCheckAction.Example : StartCheckAction.ExampleWindow);
        List<string> arguments = [.. ExampleLaunch.Arguments(online)];
        arguments.AddRange(windowRecord is null ? [TrialStartup.SelfCheckArgument] : [TrialOptions.WindowCheckArgument, windowRecord]);

        StartResult started = relauncher.StartAnotherCopy(arguments);
        int? exitCode = null;
        bool? stopped = null;
        if (started.Program is { } program)
        {
            using (program)
            {
                // No synchronization context here, so blocking cannot deadlock.
                bool exited = program.WaitForExitAsync(limit).GetAwaiter().GetResult();
                stopped = !exited;
                if (exited)
                {
                    exitCode = program.ExitCode;
                }
                else
                {
                    program.Stop();
                }
            }
        }

        output.WriteLine($"start-check: {action} {(exitCode is { } code ? "exited " + code.ToString(CultureInfo.InvariantCulture) : "did not exit")}");
        output.Flush();
        RelaunchTarget target = relauncher.Target;
        var record = Record(action, Ended, dataRoot);
        record.Add(("startedFrom", target.Source));
        record.Add(("program", target.ProgramFile is { } file ? RelaunchTarget.FileNameOf(file) : null));
        record.Add(("arguments", string.Join(' ', arguments.Select(scrubber.Scrub))));
        record.Add(("started", started.Started));
        record.Add(("whyNot", started.WhyNot is null ? null : scrubber.Scrub(started.WhyNot)));
        record.Add(("exitCode", exitCode));
        record.Add(("stoppedAfterLimit", stopped));
        record.Add(("windowRecord", windowRecord is null ? null : Path.GetFileName(windowRecord)));
        return TryWrite(recordPath, record) && exitCode == 0 ? 0 : 1;
    }

    // The record of a restarted copy of the restart action, beside the record
    // the copy it replaced wrote: "<record>.replacement.json".
    public static string ReplacementRecordFor(string recordPath) => WithSuffix(recordPath, ReplacementSuffix);

    // The window record of the example-window action: "<record>.window.json".
    public static string WindowRecordFor(string recordPath) => WithSuffix(recordPath, WindowSuffix);

    // The record this start writes: the one named, or the replacement's when
    // it is the restarted copy of the restart action.
    public static string? RecordFileOf(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.StartCheckFile is { } record && options.Action == StartCheckAction.Restart && options.RestartedBy is not null
            ? ReplacementRecordFor(record)
            : options.StartCheckFile;
    }

    // The record as JSON: the mode, the format's version, the action, whether
    // it holds or has ended, the data root and what ended the hold.
    public static string ToJson(string dataRoot, string? endedBy) => ToJson(HoldRecord(dataRoot, endedBy, StartCheckAction.Hold, restartedBy: null, ownTarget: null));

    // A replacement's record also says what this copy runs from, in the
    // restart record's words (startedFrom and program, from its own
    // RelaunchTarget), so a restart from a package is shown from both sides:
    // the copy that started it and the copy that started (build 6, A1).
    private static List<(string Name, object? Value)> HoldRecord(string dataRoot, string? endedBy, StartCheckAction action, int? restartedBy, RelaunchTarget? ownTarget)
    {
        List<(string Name, object? Value)> record = Record(StartCheckActions.NameOf(action), endedBy is null ? "holding" : Ended, dataRoot);
        record.Add(("endedBy", endedBy));
        if (restartedBy is not null)
        {
            record.Add(("restartedBy", restartedBy));
            record.Add(("processId", Environment.ProcessId));
        }

        if (ownTarget is not null)
        {
            record.Add(("startedFrom", ownTarget.Source));
            record.Add(("program", ownTarget.ProgramFile is { } program ? RelaunchTarget.FileNameOf(program) : null));
        }

        return record;
    }

    private static List<(string Name, object? Value)> Record(string action, string state, string dataRoot) =>
    [
        ("mode", Mode),
        ("formatVersion", FormatVersion),
        ("action", action),
        ("state", state),
        ("dataRoot", dataRoot),
    ];

    private static string ToJson(IReadOnlyList<(string Name, object? Value)> record)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            foreach ((string name, object? value) in record)
            {
                switch (value)
                {
                    case null:
                        json.WriteNull(name);
                        break;
                    case string text:
                        json.WriteString(name, text);
                        break;
                    case int number:
                        json.WriteNumber(name, number);
                        break;
                    case bool flag:
                        json.WriteBoolean(name, flag);
                        break;
                    default:
                        throw new ArgumentException($"The record cannot hold a {value.GetType().Name} ({name}).", nameof(record));
                }
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    private static string WithSuffix(string recordPath, string suffix)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        return recordPath.EndsWith(".json", StringComparison.OrdinalIgnoreCase)
            ? recordPath[..^".json".Length] + suffix
            : recordPath + suffix;
    }

    // Whole or not at all: written beside the record, then moved over it, so
    // a reader never sees half a record.
    private static bool TryWrite(string recordPath, IReadOnlyList<(string Name, object? Value)> record)
    {
        string full = Path.GetFullPath(recordPath);
        string part = full + ".part";
        try
        {
            File.WriteAllText(part, ToJson(record), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(part, full, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"The start check could not write its record: {ex.Message}");
            return false;
        }
    }
}
