using System.Globalization;
using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Measurement;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Startup;

// "--recovery-check <file>.json --test-root <folder>" (start-up design RC1;
// #421, build 6, LOADFAIL): the recovery panel shown on a real system, from
// the program as it is published, with no person's library anywhere near it.
// The first copy, in the test root (TestRoot's rule: a folder made for the
// test, directly inside the temporary folder):
//   1  makes a library of three manuscripts there through the session's own
//      save, and a backup of it through the session's own Backup;
//   2  cuts manuscripts.json and manuscripts.bak in half, as a write that
//      was interrupted leaves them;
//   3  opens the real main window on that library, whose load fails, so the
//      window shows the recovery panel;
//   4  takes Restore From Backup... with the backup of step 1, through the
//      panel's own button and the core's own service, then Open PaperRoute,
//      which restarts PaperRoute; it writes its record and ends with 0.
// The restarted copy ("--restarted-by", with the same arguments) reads the
// library now on disk with no window and writes its own record,
// "<file>.replacement.json": three manuscripts again.
// A check that cannot go on writes the record with the error and ends with 1.
// It damages only a library it made itself: a test root that already holds
// manuscripts is refused. The records name no folder.
public static class RecoveryCheck
{
    public const string Mode = "recovery-check";

    public const int FormatVersion = 1;

    public const string FirstRole = "first";

    public const string ReplacementRole = "replacement";

    // How many manuscripts the check's library and its backup hold.
    public const int ExpectedManuscripts = 3;

    // The backup the first copy makes in the test root and restores.
    public const string BackupFileName = "PaperRoute_Backup_recovery-check.zip";

    public const string NotAsked = "not asked";

    public const string Asked = "asked";

    public const string HandedOver = "handed over";

    public const string RestartFailed = "failed";

    // How often the check looks at the window, and how long the whole check
    // may take: the load, the restore and the replacement's start (up to
    // HandOver.ReplacementLimit), with room for the Intel Mac (#451).
    public static readonly TimeSpan Poll = TimeSpan.FromMilliseconds(50);

    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(4);

    public const string ExistingFileMessage =
        "The recovery check does not replace a file: {0} already exists. Choose a new file name.";

    public const string LibraryThereMessage =
        "The test root already holds manuscripts. The recovery check makes its own library and damages only that one: make a new test root.";

    // The record this start writes: the one named, or the replacement's for
    // the restarted copy.
    public static string? RecordFileOf(TrialOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        return options.RecoveryCheckFile is { } record && options.RestartedBy is not null
            ? ReplacementRecordFor(record)
            : options.RecoveryCheckFile;
    }

    // "<record>.replacement.json", as the start check names its replacement's.
    public static string ReplacementRecordFor(string recordPath) => StartCheck.ReplacementRecordFor(recordPath);

    // Why the check may not write its record at path, or null when it may:
    // the start check's rule, in this mode's words.
    public static string? RefusalFor(string path, IEnumerable<string>? alsoRefuse = null)
    {
        string? refusal = BoardMeasurementReport.RefusalFor(path, TrialOptions.RecoveryCheckArgument, "recovery check", alsoRefuse);
        if (refusal is not null)
        {
            return refusal;
        }

        string full = Path.GetFullPath(path);
        return File.Exists(full) || Directory.Exists(full)
            ? string.Format(CultureInfo.InvariantCulture, ExistingFileMessage, full)
            : null;
    }

    // Steps 1 and 2 on the core's default roots, which the test root has
    // narrowed (SessionStart.Begin): the storage step, the library and its
    // backup, the damage. The session over the damaged library, not yet
    // loaded, or null with the record's error set.
    public static DiskLibrarySession? OpenDamagedLibrary(IInstanceHold hold, string testRoot, RecoveryCheckRecord record)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentException.ThrowIfNullOrWhiteSpace(testRoot);
        ArgumentNullException.ThrowIfNull(record);
        StorageReady? ready = PassStorage(record);
        if (ready is null)
        {
            return null;
        }

        string backup = Path.Combine(testRoot, BackupFileName);
        DiskLibrarySession maker = DiskLibrarySession.OpenOwn(hold, ready, DateTime.Today);
        string dataFolder = maker.DataFolder;
        string? why;
        try
        {
            why = MakeLibraryAsync(maker, backup).GetAwaiter().GetResult();
        }
        finally
        {
            SessionStart.EndLibrary(maker);
        }

        if (why is not null)
        {
            record.Error = why;
            return null;
        }

        try
        {
            record.Damaged = Damage(dataFolder);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            record.Error = "The check's library could not be damaged: " + ex.GetType().Name;
            return null;
        }

        record.Backup = backup;
        return DiskLibrarySession.OpenOwn(hold, ready, DateTime.Today);
    }

    // Step 1 through the session: three manuscripts in three saves, so a
    // previous save exists, then the backup. Why it could not, or null.
    public static async Task<string?> MakeLibraryAsync(DiskLibrarySession session, string backupZip)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupZip);
        if (!await session.LoadAsync(CancellationToken.None).ConfigureAwait(false))
        {
            return "The test root's library could not be read before the check: " + (session.LoadFailure?.Heading ?? "no reason was given") + ".";
        }

        if (session.Manuscripts.Count != 0)
        {
            return LibraryThereMessage;
        }

        for (int number = 1; number <= ExpectedManuscripts; number++)
        {
            ManuscriptSaveResult saved = await session
                .SaveManuscriptAsync(new Manuscript { Title = TitleOf(number) }, new LibraryChanges(), CancellationToken.None)
                .ConfigureAwait(false);
            if (saved.Outcome != ManuscriptSaveOutcome.Saved)
            {
                return string.Format(CultureInfo.InvariantCulture, "Manuscript {0} of the check's library was not saved ({1}).", number, saved.Outcome);
            }
        }

        ArchiveOutcome<string> backup = await session.BackupAsync(backupZip, CancellationToken.None).ConfigureAwait(false);
        return backup.Kind == ArchiveOutcomeKind.Done
            ? null
            : string.Format(CultureInfo.InvariantCulture, "The check's backup was not written ({0}).", backup.Kind);
    }

    public static string TitleOf(int number) =>
        string.Format(CultureInfo.InvariantCulture, "Recovery check manuscript {0}", number);

    // Step 2: both files cut in half. What is left of manuscripts.json.
    public static byte[] Damage(string dataFolder)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        byte[] damaged = CutInHalf(Path.Combine(dataFolder, "manuscripts.json"));
        CutInHalf(Path.Combine(dataFolder, "manuscripts.bak"));
        return damaged;
    }

    // Whether manuscripts.json in the data folder still is the damaged file,
    // byte for byte: nothing wrote over it.
    public static bool DamagedFileIsUnchanged(string dataFolder, byte[] damaged)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        ArgumentNullException.ThrowIfNull(damaged);
        try
        {
            return File.ReadAllBytes(Path.Combine(dataFolder, "manuscripts.json")).AsSpan().SequenceEqual(damaged);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    // Whether the restore kept the damaged file as 1.0.x does: in the data
    // folder's backups folder, in a ZIP named PaperRoute_PreRestore_<date>.zip,
    // as its manuscripts.json, byte for byte.
    public static bool DamagedFileWasKept(string dataFolder, byte[] damaged)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(dataFolder);
        ArgumentNullException.ThrowIfNull(damaged);
        string backups = Path.Combine(dataFolder, "backups");
        if (!Directory.Exists(backups))
        {
            return false;
        }

        try
        {
            foreach (string zip in Directory.GetFiles(backups, "PaperRoute_PreRestore_*.zip"))
            {
                using ZipArchive archive = ZipFile.OpenRead(zip);
                ZipArchiveEntry? entry = archive.Entries.FirstOrDefault(candidate => candidate.Name == "manuscripts.json");
                if (entry is null)
                {
                    continue;
                }

                using Stream stream = entry.Open();
                using var bytes = new MemoryStream();
                stream.CopyTo(bytes);
                if (bytes.ToArray().AsSpan().SequenceEqual(damaged))
                {
                    return true;
                }
            }
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            return false;
        }

        return false;
    }

    // The restarted copy: the library now on disk, read with no window, and
    // its record. 0 when it holds the check's three manuscripts again.
    public static int RunReplacement(IInstanceHold hold, string recordPath, string startedFrom, int restartedBy, TextWriter output)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentException.ThrowIfNullOrWhiteSpace(recordPath);
        ArgumentNullException.ThrowIfNull(output);
        var record = new RecoveryCheckRecord(ReplacementRole, startedFrom) { RestartedBy = restartedBy };
        StorageReady? ready = PassStorage(record);
        if (ready is not null)
        {
            DiskLibrarySession session = DiskLibrarySession.OpenOwn(hold, ready, DateTime.Today);
            try
            {
                ReadBack(session, record);
            }
            finally
            {
                SessionStart.EndLibrary(session);
            }
        }

        bool written = TryWrite(recordPath, record);
        output.WriteLine(record.Passed ? "recovery-check: the restarted copy read the restored library" : "recovery-check: " + record.Error);
        output.Flush();
        return written && record.Passed ? 0 : 1;
    }

    // What the restarted copy reads: the load and its count.
    public static void ReadBack(DiskLibrarySession session, RecoveryCheckRecord record)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(record);
        bool loaded = session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        record.Manuscripts = session.Manuscripts.Count;
        if (!loaded || session.LoadFailure is not null)
        {
            record.Error = "The restored library could not be read: " + (session.LoadFailure?.Heading ?? "no reason was given") + ".";
        }
        else if (record.Manuscripts != ExpectedManuscripts)
        {
            record.Error = string.Format(CultureInfo.InvariantCulture,
                "The restored library holds {0} manuscripts, not the backup's {1}.", record.Manuscripts, ExpectedManuscripts);
        }
    }

    // The record as JSON.
    public static string ToJson(RecoveryCheckRecord record)
    {
        ArgumentNullException.ThrowIfNull(record);
        using var buffer = new MemoryStream();
        using (var json = new Utf8JsonWriter(buffer, new JsonWriterOptions { Indented = true }))
        {
            json.WriteStartObject();
            json.WriteString("mode", Mode);
            json.WriteNumber("formatVersion", FormatVersion);
            json.WriteString("role", record.Role);
            json.WriteString("startedFrom", record.StartedFrom);
            if (record.Role == ReplacementRole)
            {
                json.WriteNumber("restartedBy", record.RestartedBy ?? 0);
                json.WriteNumber("manuscripts", record.Manuscripts);
            }
            else
            {
                json.WriteBoolean("panelShown", record.PanelShown);
                json.WriteString("heading", record.Heading);
                json.WriteBoolean("offersPreviousSave", record.OffersPreviousSave);
                json.WriteBoolean("offersRestore", record.OffersRestore);
                json.WriteBoolean("damagedFileUnchangedAtPanel", record.DamagedFileUnchangedAtPanel);
                json.WriteString("damagedSha256", record.Damaged is null ? string.Empty : Convert.ToHexStringLower(SHA256.HashData(record.Damaged)));
                json.WriteNumber("backupManuscripts", record.BackupManuscripts);
                json.WriteBoolean("restored", record.Restored);
                json.WriteBoolean("damagedFileKept", record.DamagedFileKept);
                json.WriteString("status", record.Status);
                json.WriteString("closeButton", record.CloseButton);
                json.WriteString("restart", record.Restart);
            }

            if (record.Error is null)
            {
                json.WriteNull("error");
            }
            else
            {
                json.WriteString("error", record.Error);
            }

            json.WriteBoolean("passed", record.Passed);
            json.WriteEndObject();
        }

        return Encoding.UTF8.GetString(buffer.ToArray());
    }

    // Whole or not at all, as the start check writes its record.
    public static bool TryWrite(string path, RecoveryCheckRecord record)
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
            Console.Error.WriteLine($"The recovery check could not write its record: {ex.Message}");
            return false;
        }
    }

    private static StorageReady? PassStorage(RecoveryCheckRecord record) =>
        new StorageStep().RunAsync(failure =>
        {
            record.Error = "The test root's storage could not be prepared: " + failure.Heading + ".";
            return Task.FromResult(false);
        }).GetAwaiter().GetResult();

    private static byte[] CutInHalf(string file)
    {
        byte[] whole = File.ReadAllBytes(file);
        byte[] half = whole[..(whole.Length / 2)];
        File.WriteAllBytes(file, half);
        return half;
    }
}

// What a copy of the recovery check saw. The first copy: the panel and its
// offers, whether the damaged file was still as it was when the panel
// showed, the backup's count as the confirmation gave it, whether the
// restore went through and kept the damaged file, the panel's status line
// (with the folders' names taken out), its Close button's text after the
// restore, and how the restart went. The restarted copy: the copy it
// replaced and the manuscripts it read. Passed is worked out, never set.
public sealed class RecoveryCheckRecord(string role, string startedFrom)
{
    public string Role { get; } = role;

    public string StartedFrom { get; } = startedFrom;

    public bool PanelShown { get; set; }

    public string Heading { get; set; } = string.Empty;

    public bool OffersPreviousSave { get; set; }

    public bool OffersRestore { get; set; }

    public bool DamagedFileUnchangedAtPanel { get; set; }

    public int BackupManuscripts { get; set; }

    public bool Restored { get; set; }

    public bool DamagedFileKept { get; set; }

    public string Status { get; set; } = string.Empty;

    public string CloseButton { get; set; } = string.Empty;

    public string Restart { get; set; } = RecoveryCheck.NotAsked;

    public int? RestartedBy { get; set; }

    public int Manuscripts { get; set; }

    public string? Error { get; set; }

    // Not written: what is left of manuscripts.json after the damage, and
    // the backup the first copy made.
    public byte[]? Damaged { get; set; }

    public string? Backup { get; set; }

    public bool Passed => Error is null && (Role == RecoveryCheck.ReplacementRole
        ? Manuscripts == RecoveryCheck.ExpectedManuscripts
        : PanelShown && OffersRestore && DamagedFileUnchangedAtPanel && BackupManuscripts == RecoveryCheck.ExpectedManuscripts &&
          Restored && DamagedFileKept && Restart == RecoveryCheck.HandedOver);
}
