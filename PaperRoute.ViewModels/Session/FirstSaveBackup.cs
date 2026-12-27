using System.Globalization;
using System.IO.Compression;
using System.Text.Json;
using ManuscriptPipeline.Services;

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
    public static string FreePath(string folder, string version, DateTime local) => FreePath(folder, FileName(version, local));

    // The plain copy Restore keeps of a library with no manuscripts.json, as
    // a person tells it apart in the same folder:
    // "Before Restore 2026-12-19 143005.zip".
    public static string RestoreFileName(DateTime local) =>
        "Before Restore " + local.ToString("yyyy-MM-dd HHmmss", CultureInfo.InvariantCulture) + ".zip";

    public static string FreeRestorePath(string folder, DateTime local) => FreePath(folder, RestoreFileName(local));

    private static string FreePath(string folder, string name)
    {
        string path = Path.Combine(folder, name);
        for (int copy = 2; File.Exists(path); copy++)
        {
            path = Path.Combine(folder, Path.GetFileNameWithoutExtension(name) + " (" + copy.ToString(CultureInfo.InvariantCulture) + ").zip");
        }

        return path;
    }

    // The core's storage files in a library's data folder, as its restore's
    // emergency copy names them (PortableRestoreService.ZipStorageFiles): the
    // record files, the previous save of each, and the storage marker.
    public static readonly string[] StorageFiles =
        ["manuscripts.json", "manuscripts.bak", "authors.json", "authors.bak", CitationStore.FileName, "citations.bak", "schema.json"];

    // The record files: the manuscripts, the people and journals, and the
    // saved citations. A library with none of them has nothing to keep.
    public static readonly string[] RecordFiles = ["manuscripts.json", "authors.json", CitationStore.FileName];

    // What the record says of a backup that is not the core's (FirstSaveEntry.Copy):
    // a plain ZIP of the files a library with no manuscripts.json has, which
    // the core's backup cannot take.
    public const string PlainCopy = "plain";

    // And a partial copy: the same plain ZIP, for a library that names a
    // stored file (a version's copy in the managed library) that is missing,
    // as when a person removed one by hand. The core's backup proves itself
    // with Restore's check, which refuses a backup without that file, so
    // without this every save of the library would be refused.
    public const string PartialCopy = "partial";

    // And the plain copy Restore keeps of a library with no manuscripts.json
    // before it replaces it (RestoreFileName): the core's restore keeps its
    // emergency ZIP only of a library with manuscripts.json, so without this
    // a library of people and journals alone, or of stored files alone,
    // would be replaced with no copy.
    public const string RestoreCopy = "restore";

    // The words the core's proof begins with when a stored file the library
    // names is not in the backup (PortableRestoreService.ValidateManagedFiles:
    // a version's, a Submission Packet's or a correspondence record's file).
    private const string MissingStoredFile = "The backup is missing a managed";

    // And the words of the same proof when a record is marked as stored but
    // names no file ("A managed correspondence record does not contain a
    // file path."): a letter kept in the library whose file was cleared in
    // 1.0.x (#582). Only a save takes the mark away, so the backup before
    // the first one must not refuse it.
    private const string StoredRecord = "A managed ";
    private const string WithNoFile = " does not contain a file path.";

    // The text file in a plain copy that says what it is.
    public const string AboutFileName = "about-this-copy.txt";

    // Whether the core's backup failed only because a stored file the
    // library names is missing, or a record marked as stored names none; any
    // other failure refuses the write.
    public static bool IsMissingStoredFile(Exception failure) =>
        failure is InvalidDataException
        && (failure.Message.StartsWith(MissingStoredFile, StringComparison.Ordinal)
            || (failure.Message.StartsWith(StoredRecord, StringComparison.Ordinal)
                && failure.Message.EndsWith(WithNoFile, StringComparison.Ordinal)));

    // Whether the data folder holds any record file.
    public static bool HoldsRecords(string dataFolder) =>
        RecordFiles.Any(name => File.Exists(Path.Combine(dataFolder, name)));

    // Whether a restore over a library with no manuscripts.json, whose
    // emergency ZIP the core skips, would replace anything a person could
    // want back: any storage file but the storage marker (a record file, or
    // the previous save of one, which the restore overwrites), or any stored
    // file in the managed folder outside its removed folder (the restore
    // keeps only that folder of the managed library it replaces). A data
    // folder that was lost or reset can leave the stored files alone.
    public static bool HoldsAnythingToKeep(string dataFolder, string managedFolder) =>
        StorageFiles.Any(name => name != "schema.json" && File.Exists(Path.Combine(dataFolder, name)))
        || ManagedEntries(managedFolder).Any();

    // The plain copy: every storage file that exists, every managed file
    // that exists under "files" (the removed folder left out, as the core's
    // backup leaves it), and AboutFileName. Written beside the destination
    // and moved into its place only once whole, so a failure leaves no ZIP
    // that looks like a backup; the failure goes to the caller.
    public static void WritePlainCopy(string destination, string dataFolder, string managedFolder, string version, string copy)
    {
        string partial = destination + ".partial";
        try
        {
            using (ZipArchive archive = ZipFile.Open(partial, ZipArchiveMode.Create))
            {
                foreach (string name in StorageFiles.Where(name => File.Exists(Path.Combine(dataFolder, name))))
                {
                    archive.CreateEntryFromFile(Path.Combine(dataFolder, name), name, CompressionLevel.Optimal);
                }

                foreach ((string file, string entry) in ManagedEntries(managedFolder))
                {
                    archive.CreateEntryFromFile(file, entry, CompressionLevel.Optimal);
                }

                using var about = new StreamWriter(archive.CreateEntry(AboutFileName).Open());
                about.Write(AboutText(version, copy));
            }

            File.Move(partial, destination);
        }
        finally
        {
            try
            {
                File.Delete(partial);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Left beside the backups; it is not one of them.
            }
        }
    }

    // Every file in the managed folder but those in its removed folder, with
    // its entry in a plain copy: under "files", as in the managed library.
    private static IEnumerable<(string File, string Entry)> ManagedEntries(string managedFolder)
    {
        if (!Directory.Exists(managedFolder))
        {
            yield break;
        }

        foreach (string file in Directory.EnumerateFiles(managedFolder, "*", SearchOption.AllDirectories))
        {
            string[] parts = Path.GetRelativePath(managedFolder, file).Split(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
            if (!string.Equals(parts[0], ManagedLibraryService.RemovedFolderName, ManuscriptPipeline.PathComparison.Comparison))
            {
                yield return (file, "files/" + string.Join('/', parts));
            }
        }
    }

    private static string AboutText(string version, string copy) =>
        "PaperRoute " + version
        + (copy == RestoreCopy ? " kept this copy of your library before a restore replaced it." : " kept this copy of your library before its first save to it.") + Environment.NewLine
        + copy switch
        {
            PartialCopy => "A file your library keeps in the PaperRoute Library folder was missing, so it holds every file that was there.",
            RestoreCopy => "Your library had no manuscripts yet, so it holds the files your library had: any people and journals, saved citations, and files in the PaperRoute Library folder.",
            _ => "Your library had no manuscripts yet, so it holds the files your library had: your people and journals, and any saved citations.",
        } + Environment.NewLine
        + "Restore Backup... does not take this copy. To take a file back, close PaperRoute and copy the file from this ZIP into your library's data folder (a file in the files folder goes into the PaperRoute Library folder)." + Environment.NewLine;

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
    public static bool Record(string settingsFolder, string dataFolder, string version, string backup, DateTime madeUtc, string? copy = null)
    {
        try
        {
            List<FirstSaveEntry> entries = [.. Read(settingsFolder).Where(entry => !Same(entry, dataFolder, version))];
            entries.Add(new FirstSaveEntry(Path.GetFullPath(dataFolder), version, backup, madeUtc, copy));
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

    // The one plain sentence a restore says, whole, when the copy it keeps
    // first (RestoreCopy) could not be written: why, and that nothing was
    // changed.
    public static string RestoreFailureSentence(Exception failure) =>
        "PaperRoute did not restore the backup: the copy of your library it keeps before a restore could not be written "
        + Reason(failure)
        + ", so nothing in your library was changed.";

    // The core's own account of a restore that failed during the swap
    // (RestoreFailedException), which names no emergency ZIP when the
    // library had no manuscripts.json, with the place of the copy kept first
    // (RestoreCopy), in the words the core uses for its own ZIP.
    public static string RestoreFailedMessage(string coreMessage, string copy) =>
        coreMessage
        + Environment.NewLine + Environment.NewLine
        + "A copy of your library from just before the restore is at:"
        + Environment.NewLine + copy;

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
// the backup it made and when; Copy is null for the core's backup, which
// Restore Backup... takes, and names a plain copy otherwise
// (FirstSaveBackup.PlainCopy, FirstSaveBackup.PartialCopy).
internal sealed record FirstSaveEntry(string Library, string Version, string Backup, DateTime MadeUtc, string? Copy = null);

// A write refused because the backup before it could not be made; its
// message is FirstSaveBackup.FailureSentence, or for a restore
// FirstSaveBackup.RestoreFailureSentence.
internal sealed class FirstSaveBackupException(string message, Exception inner) : Exception(message, inner);

// A restore that failed during the swap after the copy before it
// (FirstSaveBackup.RestoreCopy) was kept: the core's own account, inner,
// with the copy's place added (FirstSaveBackup.RestoreFailedMessage).
internal sealed class RestoreFailedAfterCopyException(string message, Exception inner) : Exception(message, inner);
