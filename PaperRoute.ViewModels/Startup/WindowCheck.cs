using System.Globalization;
using System.Text;
using System.Text.Json;
using PaperRoute.ViewModels.Measurement;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Startup;

// "--window-check <file>.json" (start-up design 2.4b, M5; build 6, L1): the
// example's real window, opened by a copy that a start check's
// example-window action started through the relauncher. At the window's
// first render with the library loaded, the copy writes this record: the
// window's title, where the program was started from (RelaunchTarget's form:
// APPIMAGE, process path or app bundle), the manuscripts shown and the
// example's session folder by name; then it waits 3 s and closes the window
// through the normal close path, and exits 0. A window that never renders
// within the limit writes the record with the error and exits 1. The record
// names no folder: only the session folder's own name, which a test looks
// for in the temporary folder once the copy has ended.
public static class WindowCheck
{
    public const string Mode = "window-check";

    public const int FormatVersion = 1;

    // How long the window stays open after its first render.
    public static readonly TimeSpan OpenFor = TimeSpan.FromSeconds(3);

    // How long the window may take to load the example and draw it: room for
    // the Intel Mac runner, about four times slower (#451), and well inside the
    // test runs' 5-minute limit for a hung test.
    public static readonly TimeSpan RenderLimit = TimeSpan.FromMinutes(2);

    public const string ExistingFileMessage =
        "The window check does not replace a file: {0} already exists. Choose a new file name.";

    // Why the check may not write its record at path, or null when it may:
    // the start check's rule, in this mode's words.
    public static string? RefusalFor(string path, IEnumerable<string>? alsoRefuse = null)
    {
        string? refusal = BoardMeasurementReport.RefusalFor(path, TrialOptions.WindowCheckArgument, "window check", alsoRefuse);
        if (refusal is not null)
        {
            return refusal;
        }

        string full = Path.GetFullPath(path);
        return File.Exists(full) || Directory.Exists(full)
            ? string.Format(CultureInfo.InvariantCulture, ExistingFileMessage, full)
            : null;
    }

    // The record as JSON.
    public static string ToJson(WindowCheckRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("mode", Mode);
            json.WriteNumber("formatVersion", FormatVersion);
            json.WriteString("title", record.Title);
            json.WriteString("startedFrom", record.StartedFrom);
            json.WriteBoolean("firstRender", record.FirstRender);
            json.WriteNumber("manuscripts", record.Manuscripts);
            json.WriteString("sessionFolder", record.SessionFolder);
            if (record.Error is null)
            {
                json.WriteNull("error");
            }
            else
            {
                json.WriteString("error", record.Error);
            }

            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    // Whole or not at all, as the start check writes its record.
    public static bool TryWrite(string path, WindowCheckRecord record)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        string full = Path.GetFullPath(path);
        string part = full + ".part";
        try
        {
            File.WriteAllText(part, ToJson(record), new UTF8Encoding(encoderShouldEmitUTF8Identifier: false));
            File.Move(part, full, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"The window check could not write its record: {ex.Message}");
            return false;
        }
    }
}

// What the window check saw: the window's title, the program's form, whether
// the first render came, how many manuscripts the Board held then, the
// session folder's own name, and the error when there was one.
public sealed record WindowCheckRecord(string Title, string StartedFrom, bool FirstRender, int Manuscripts, string SessionFolder, string? Error);
