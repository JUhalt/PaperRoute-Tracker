using System.Globalization;
using System.Text.Json;

namespace PaperRoute.ViewModels.Session;

// The one backup a version of this app makes of a person's own library
// before its first save to it (PREVIEW1, 1.1.0-preview.1): the first build
// that writes the library PaperRoute 1.0.x keeps, so the library as 1.0.x
// left it is kept once, where 1.0.x keeps its own safety copies (the data
// folder's backups folder: the pre-import copies and the restore's emergency
// ZIP; the Backup command itself has no default folder). The session makes
// it (DiskLibrarySession, before the first write of the library's files);
// this holds its name, its record and the sentence a failure says.
//
// The record is the app's own state, never the library's: a file in the
// session's settings folder (the data root, beside settings.json, which
// 1.0.x does not read), one entry per library and version. A version that
// finds its entry makes no second backup; a new version makes a new one.
internal static class FirstSaveBackup
{
    public const string RecordFileName = "first-save-backups.json";

    public const string BackupsFolderName = "backups";

    private static readonly JsonSerializerOptions s_json = new() { WriteIndented = true };

    // 1.0.x's backups folder in the library's data folder.
    public static string BackupsFolder(string dataFolder) => Path.Combine(dataFolder, BackupsFolderName);

    // A name a person can tell apart from the others in that folder:
    // "Before PaperRoute 1.1.0-preview.1 2026-12-19 143005.zip".
    public static string FileName(string version, DateTime local) =>
        "Before PaperRoute " + version + " " + local.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".zip";

    // The path of the backup in the folder, with " (2)", " (3)"... before the
    // extension when a file of that name is there already.
    public static string FreePath(string folder, string version, DateTime local)
    {
        string name = FileName(version, local);
        string path = Path.Combine(folder, name);
        for (int copy = 2; File.Exists(path); copy++)
        {
            path = Path.Combine(folder, Path.GetFileNameWithoutExtension(name) + " (" + copy.ToString(CultureInfo.InvariantCulture) + ").zip");
        }

        return path;
    }

    // Whether this version has made its backup of this library already.
    public static bool IsMade(string settingsFolder, string dataFolder, string version) =>
        Read(settingsFolder).Any(entry => Same(entry, dataFolder, version));

    // The entries of the record; none when it is missing or cannot be read
    // (a backup too many is better than none).
    public static IReadOnlyList<FirstSaveEntry> Read(string settingsFolder)
    {
        string path = Path.Combine(settingsFolder, RecordFileName);
        try
        {
            return File.Exists(path)
                ? JsonSerializer.Deserialize<List<FirstSaveEntry>>(File.ReadAllText(path), s_json) ?? []
                : [];
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or NotSupportedException)
        {
            return [];
        }
    }

    // Adds this version's entry for this library, through a temporary file.
    // False when the record could not be written: the backup is made, this
    // session makes no other, and the next session of this version makes one
    // more.
    public static bool Record(string settingsFolder, string dataFolder, string version, string backup, DateTime madeUtc)
    {
        try
        {
            List<FirstSaveEntry> entries = [.. Read(settingsFolder).Where(entry => !Same(entry, dataFolder, version))];
            entries.Add(new FirstSaveEntry(Path.GetFullPath(dataFolder), version, backup, madeUtc));
            Directory.CreateDirectory(settingsFolder);
            string path = Path.Combine(settingsFolder, RecordFileName);
            string temporary = path + ".tmp";
            File.WriteAllText(temporary, JsonSerializer.Serialize(entries, s_json));
            File.Move(temporary, path, overwrite: true);
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // The one plain sentence a failed backup says after "PaperRoute could
    // not save your data: " (LibrarySaveReport.CouldNotSave): why, and that
    // nothing was changed.
    public static string FailureSentence(Exception failure) =>
        "the backup PaperRoute makes once before this version's first save could not be written "
        + Reason(failure)
        + ", so nothing in your library was changed.";

    private static string Reason(Exception failure) => failure switch
    {
        IOException io when IsDiskFull(io) => "because the disk is full",
        IOException io when IsInUse(io) => "because a file of your library is in use by another program",
        UnauthorizedAccessException => "because PaperRoute may not write to the backups folder in your library's data folder",
        FileNotFoundException or DirectoryNotFoundException => "because a file your library names could not be found",
        InvalidDataException => "because the backup did not pass its own check",
        IOException => "because the backups folder in your library's data folder could not be written",
        _ => "because of an unexpected error",
    };

    // ERROR_DISK_FULL and ERROR_HANDLE_DISK_FULL on Windows; ENOSPC elsewhere.
    private static bool IsDiskFull(IOException io) =>
        io.HResult is unchecked((int)0x80070070) or unchecked((int)0x80070027)
        || (!OperatingSystem.IsWindows() && io.HResult == 28);

    // ERROR_SHARING_VIOLATION and ERROR_LOCK_VIOLATION on Windows.
    private static bool IsInUse(IOException io) =>
        io.HResult is unchecked((int)0x80070020) or unchecked((int)0x80070021);

    private static bool Same(FirstSaveEntry entry, string dataFolder, string version) =>
        string.Equals(entry.Version, version, StringComparison.Ordinal)
        && !string.IsNullOrWhiteSpace(entry.Library)
        && string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(entry.Library)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(dataFolder)),
            ManuscriptPipeline.PathComparison.Comparison);
}

// One entry of the record: which library (its data folder), which version,
// the backup it made and when.
internal sealed record FirstSaveEntry(string Library, string Version, string Backup, DateTime MadeUtc);

// A write refused because the backup before it could not be made; its
// message is FirstSaveBackup.FailureSentence.
internal sealed class FirstSaveBackupException(string message, Exception inner) : Exception(message, inner);
