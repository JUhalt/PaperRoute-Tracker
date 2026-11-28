using System.Globalization;
using System.Text;
using System.Text.Json;
using PaperRoute.ViewModels.Measurement;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Startup;

// What "--action" names after "--start-check" (start-up design 2.4b). L1 adds
// restart, example and example-window.
public enum StartCheckAction
{
    // Start-up's steps to the hold, then hold (build 6, I3).
    Hold,

    // The same, but the data-root step fails as it does when the system names
    // no home folder, so the no-window message is shown by a real process.
    NoHome,
}

public static class StartCheckActions
{
    public static IReadOnlyList<string> Names { get; } = ["hold", "no-home"];

    // The action a name stands for, or null for a name no action has.
    public static StartCheckAction? Parse(string? name) => name?.Trim().ToLowerInvariant() switch
    {
        "hold" => StartCheckAction.Hold,
        "no-home" => StartCheckAction.NoHome,
        _ => null,
    };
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
    // could not be written.
    public static int Hold(IInstanceHold hold, string recordPath, TimeSpan limit, CancellationToken stop, TextWriter output, PrivacyScrubber scrubber)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        ArgumentNullException.ThrowIfNull(output);
        ArgumentNullException.ThrowIfNull(scrubber);

        var ended = new TaskCompletionSource<string>(TaskCreationOptions.RunContinuationsAsynchronously);
        string dataRoot = scrubber.Scrub(hold.DataRoot);
        if (!TryWrite(recordPath, dataRoot, endedBy: null))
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
        return TryWrite(recordPath, dataRoot, endedBy) ? 0 : 1;
    }

    // The record as JSON: the mode, the format's version, the action, whether
    // it holds or has ended, the data root and what ended the hold.
    public static string ToJson(string dataRoot, string? endedBy)
    {
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("mode", Mode);
            json.WriteNumber("formatVersion", FormatVersion);
            json.WriteString("action", "hold");
            json.WriteString("state", endedBy is null ? "holding" : "ended");
            json.WriteString("dataRoot", dataRoot);
            if (endedBy is null)
            {
                json.WriteNull("endedBy");
            }
            else
            {
                json.WriteString("endedBy", endedBy);
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    // Whole or not at all: written beside the record, then moved over it, so
    // a reader never sees half a record.
    private static bool TryWrite(string recordPath, string dataRoot, string? endedBy)
    {
        string full = Path.GetFullPath(recordPath);
        string part = full + ".part";
        try
        {
            File.WriteAllText(part, ToJson(dataRoot, endedBy), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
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
