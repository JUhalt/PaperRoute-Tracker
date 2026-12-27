using System.Globalization;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Platform;

namespace PaperRoute.ViewModels.Settings.About;

// What the Diagnostics report reads from this copy and its system
// (#435, build 20, ABOUTDIAG), apart from the library's settings: today's
// BuildReport read each of these as it wrote its line (DiagnosticsForm.vb:
// 242-283). ForThisProcess reads them; a test gives its own, so the report's
// words can be checked without the test's own folders, names or keys.
// Reading them writes nothing and asks no keyring.
public sealed record DiagnosticsFacts
{
    // The newest error report's file names start so (ErrorReportService.vb:19).
    public const string ErrorReportPrefix = "error-report_";

    // The core's stamp in those names (ErrorReportService.vb:173).
    public const string ErrorReportStamp = "yyyyMMdd_HHmmss_fff";

    // The names of the key files the core's key store keeps
    // (ProtectedKeyStore.vb:16-20, 146-149). Only whether each file is there
    // is read, never its content: ProtectedKeyStore stays banned in the new
    // interface, and reading a key could wait on the keyring on the window's
    // thread (start-up design, S6).
    public const string OpenAlexKeyFile = "openalex.key";
    public const string ClaudeKeyFile = "anthropic.key";
    public const string ServerKeyFile = "assistant-endpoint.key";

    public required string Version { get; init; }

    // Whether this copy was installed by a release (true), is a developer or
    // portable copy (false), or the window was not told (null).
    public bool? InstalledBuild { get; init; }

    public required string StorageProfile { get; init; }

    // The library's storage schema (SchemaVersionText), or today's "Could not be read".
    public required string SchemaVersion { get; init; }

    public bool OpenAlexKeyStored { get; init; }

    public bool ClaudeKeyStored { get; init; }

    public bool ServerKeyStored { get; init; }

    public string? ExecutablePath { get; init; }

    // Where settings.json and settings.bak sit.
    public required string SettingsFolder { get; init; }

    // manuscripts.json, authors.json and the schema marker: what Open Data
    // Folder opens (DiagnosticsForm.vb:395-406).
    public required string DataFolder { get; init; }

    public required string ManagedLibrary { get; init; }

    // Where the error path writes its reports (ErrorReports.LogFolder).
    public required string ErrorReportsFolder { get; init; }

    // "None", or the newest report's time and file name; never its content.
    public required string LastErrorReport { get; init; }

    public bool LegacyDataRetained { get; init; }

    public bool LegacyLibraryRetained { get; init; }

    // The system as the platform check names it (PlatformFacts).
    public required PlatformFacts System { get; init; }

    // What takes the person's names and folders out of the report.
    public required PrivacyScrubber Scrubber { get; init; }

    // Whether this copy was installed by a release: given once by the window
    // of a person's start (App.axaml.cs, Prepare), which has the updater; null
    // where nothing gave it (a test, the example's own window).
    public static Func<bool>? InstalledBuildAnswer { get; set; }

    // The facts of this process, read now.
    public static DiagnosticsFacts ForThisProcess()
    {
        string programFile = Environment.ProcessPath ?? string.Empty;
        string dataRoot = Read(StorageMigrationService.CurrentDataRoot);
        string keys = Read(StorageLocations.KeysFolder);
        string logs = Read(StorageLocations.LogsFolder);
        return new DiagnosticsFacts
        {
            Version = AboutSectionViewModel.ProgramVersion(),
            InstalledBuild = AskInstalled(),
            StorageProfile = Read(StorageEnvironment.ProfileDisplayName),
            SchemaVersion = SchemaVersionText(),
            OpenAlexKeyStored = FileIn(keys, OpenAlexKeyFile),
            ClaudeKeyStored = FileIn(keys, ClaudeKeyFile),
            ServerKeyStored = FileIn(keys, ServerKeyFile),
            ExecutablePath = programFile,
            SettingsFolder = dataRoot,
            DataFolder = Read(StorageLocations.LibraryDataFolder),
            ManagedLibrary = Read(StorageMigrationService.CurrentManagedLibraryRoot),
            ErrorReportsFolder = logs,
            LastErrorReport = LastErrorReportIn(logs),
            LegacyDataRetained = FolderExists(StorageMigrationService.LegacyDataRoot),
            LegacyLibraryRetained = FolderExists(StorageMigrationService.LegacyManagedLibraryRoot),
            System = PlatformFacts.Read(Environment.GetEnvironmentVariable, 1.0, string.Empty, string.Empty),
            Scrubber = PrivacyScrubber.ForThisProcess(programFile),
        };
    }

    // The newest report in the folder (today's LastReportPath: names in
    // descending ordinal order, ErrorReportService.vb:191-199), as its time
    // and file name, or "None". Its content is never read.
    public static string LastErrorReportIn(string? folder)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(folder) || !Directory.Exists(folder))
            {
                return DiagnosticsReport.NoneText;
            }

            string? newest = Directory.GetFiles(folder, ErrorReportPrefix + "*.txt")
                .Select(Path.GetFileName)
                .OfType<string>()
                .OrderByDescending(name => name, StringComparer.Ordinal)
                .FirstOrDefault();
            if (newest is null)
            {
                return DiagnosticsReport.NoneText;
            }

            return ReportTime(newest, Path.Combine(folder, newest)) + " (" + newest + ")";
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return DiagnosticsReport.NoneText;
        }
    }

    // The time in the report's name, or the file's own time when the name
    // holds none.
    private static string ReportTime(string name, string path)
    {
        string stamp = Path.GetFileNameWithoutExtension(name)[ErrorReportPrefix.Length..];
        if (stamp.Length >= ErrorReportStamp.Length
            && DateTime.TryParseExact(stamp[..ErrorReportStamp.Length], ErrorReportStamp, CultureInfo.InvariantCulture, DateTimeStyles.None, out DateTime written))
        {
            return written.ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
        }

        return File.GetLastWriteTime(path).ToString("yyyy-MM-dd HH:mm:ss", CultureInfo.InvariantCulture);
    }

    private static bool? AskInstalled()
    {
        try
        {
            return InstalledBuildAnswer?.Invoke();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return null;
        }
    }

    // The storage schema of the library this process has open: the version
    // its marker (the data folder's schema.json, SchemaFilePath) holds. A
    // library with no marker has this core's version, the one the core's
    // storage step writes for it (StorageMigrationService.EnsureSchemaVersion)
    // and a backup of it records (PortableBackupService): the new
    // interface's example is written by this core's seed with no marker, as
    // the trial never runs the storage step, and the core's ReadSchemaVersion
    // reads a missing marker as 0, which no library has. Start-up can fail on
    // this very file, so the report says so rather than failing with it
    // (DiagnosticsForm.vb:299-310).
    private static string SchemaVersionText()
    {
        try
        {
            int version = File.Exists(StorageMigrationService.SchemaFilePath())
                ? StorageMigrationService.ReadSchemaVersion()
                : StorageMigrationService.CurrentSchemaVersion;
            return version.ToString(CultureInfo.InvariantCulture);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return DiagnosticsReport.CouldNotBeReadText;
        }
    }

    private static string Read(Func<string> read)
    {
        try
        {
            return read() ?? string.Empty;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return string.Empty;
        }
    }

    private static bool FolderExists(Func<string> folder)
    {
        string path = Read(folder);
        return path.Length > 0 && Directory.Exists(path);
    }

    private static bool FileIn(string folder, string name)
    {
        try
        {
            return folder.Length > 0 && File.Exists(Path.Combine(folder, name));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException)
        {
            return false;
        }
    }
}
