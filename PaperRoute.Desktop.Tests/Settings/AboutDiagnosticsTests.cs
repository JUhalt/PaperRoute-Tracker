using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input.Platform;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Settings;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Settings;

// Settings' About and Diagnostics sections (#435, build 20, ABOUTDIAG):
// today's About PaperRoute and Diagnostics windows (AboutForm.vb,
// DiagnosticsForm.vb) as two sections of one card on the General tab. The
// model's words and commands over a library in memory, through a recording
// platform (no clipboard, picker or launcher of the system's); the report's
// lines, its privacy and its system; Save Report into a temporary folder; and
// the page in the real window over the example, in Light and Dark, with the
// General tab still fitting the window.
[TestClass]
public sealed class AboutDiagnosticsTests : StorageCheckedTests
{
    // The main window's own size (MainWindow.axaml).
    private const double DefaultWidth = 1280;
    private const double DefaultHeight = 840;

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(10);

    private string _root = string.Empty;

    public TestContext TestContext { get; set; } = null!;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialAbout-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
        DiagnosticsFacts.InstalledBuildAnswer = null;
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // Today's About window's words (AboutForm.vb:79-112): the version line,
    // the licence with the library's year, the description and its motto;
    // the section opens closed, its line naming the version and the licence.
    [TestMethod]
    public void TheAboutSectionSaysWhatTodaysWindowSaid()
    {
        AboutSectionViewModel about = Page(new MemorySession([], Papers.Today)).About;
        string version = AboutSectionViewModel.ProgramVersion();

        Assert.AreEqual(version, about.VersionText);
        Assert.IsFalse(version.Contains('+', StringComparison.Ordinal), "The version has no commit.");
        Assert.AreEqual("PaperRoute Tracker  •  Version " + version, about.VersionLine);
        Assert.AreEqual("© " + Papers.Today.Year.ToString(CultureInfo.InvariantCulture) + " Joshua Uhalt  •  GNU GPL v3.0", about.LicenseText);
        Assert.AreEqual("PaperRoute", AboutSectionViewModel.ProductHeading);
        Assert.AreEqual("Track • Submit • Publish", AboutSectionViewModel.Tagline);
        Assert.AreEqual(ProductInfo.Description + Environment.NewLine + Environment.NewLine + "Open source • Local first • Built for academic publishing workflows.", AboutSectionViewModel.Description);
        Assert.AreEqual(about.VersionLine + "  •  GNU GPL v3.0", about.Summary);
        Assert.AreEqual("About PaperRoute", AboutSectionViewModel.Title);

        Assert.IsFalse(about.IsOpen);
        Assert.AreEqual("Show", about.ShowText);
        Assert.AreEqual("Show About PaperRoute", about.ShowName);
        about.ToggleCommand.Execute(null);
        Assert.IsTrue(about.IsOpen);
        Assert.AreEqual("Hide About PaperRoute", about.ShowName);
        Assert.AreEqual(string.Empty, about.Note);
    }

    // Copy Version Info puts today's three lines on the clipboard, the third
    // naming this system, and says so on the note line (AboutForm.vb:129-154).
    [TestMethod]
    public void CopyVersionInfoCopiesThreeLinesAndSaysSo()
    {
        AboutSectionViewModel about = Page(new MemorySession([], Papers.Today)).About;
        var platform = new RecordingAboutPlatform();
        about.Platform = platform;

        about.CopyVersionInfoCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.HasCount(1, platform.Copied);
        Assert.AreEqual(
            "PaperRoute Tracker " + about.VersionText + Environment.NewLine +
            ".NET " + Environment.Version + Environment.NewLine +
            DiagnosticsReport.SystemName() + " " + Environment.OSVersion.Version,
            platform.Copied[0]);
        Assert.AreEqual(AboutSectionViewModel.CopiedText, about.Note);
        Assert.IsTrue(about.HasNote);
    }

    // A clipboard that refuses is said on each section's note line with its
    // reason, as today's warning box said it, and nothing throws.
    [TestMethod]
    public void AClipboardThatRefusesIsSaidOnTheNote()
    {
        SettingsPageViewModel page = Page(new MemorySession([], Papers.Today));
        var platform = new RecordingAboutPlatform { CopyFailure = new InvalidOperationException("The clipboard is held by another program.") };
        page.About.Platform = platform;
        page.Diagnostics.Platform = platform;

        page.About.CopyVersionInfoCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        page.Diagnostics.CopyReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.AreEqual(AboutSectionViewModel.CouldNotCopyText + " The clipboard is held by another program.", page.About.Note);
        Assert.AreEqual(DiagnosticsSectionViewModel.CouldNotCopyText + " The clipboard is held by another program.", page.Diagnostics.Note);
    }

    // With no window to copy, save or open with, every command is off.
    [TestMethod]
    public void WithNoPlatformEveryCommandIsOff()
    {
        SettingsPageViewModel page = Page(new MemorySession([], Papers.Today));

        Assert.IsFalse(page.About.CopyVersionInfoCommand.CanExecute(null));
        Assert.IsFalse(page.Diagnostics.CopyReportCommand.CanExecute(null));
        Assert.IsFalse(page.Diagnostics.SaveReportCommand.CanExecute(null));
        Assert.IsFalse(page.Diagnostics.OpenDataFolderCommand.CanExecute(null));
        Assert.IsTrue(page.About.ToggleCommand.CanExecute(null) && page.Diagnostics.ToggleCommand.CanExecute(null), "Show still opens each section.");
    }

    // The report's lines in today's order (DiagnosticsForm.vb:242-283), with
    // the system's line, the Linux session's lines on Linux only, and folders.
    [TestMethod]
    public void TheReportHasTodaysLinesInTodaysOrder()
    {
        string report = DiagnosticsReport.Build(Facts(), new AppSettings());
        string[] labels = [.. report.ReplaceLineEndings("\n").Split('\n')
            .Where(line => line.Contains(": ", StringComparison.Ordinal))
            .Select(line => line[..line.IndexOf(": ", StringComparison.Ordinal)])];
        List<string> expected =
        [
            "Version", "Update channel", "Installed build", "Storage profile", "Automatic update checks", "Work offline",
            "Online services turned off", "OpenAlex key", "AI assistant", "Claude key", "Server key", "Storage schema",
            "System", "OS", "Runtime identifier", "Architecture", "Process architecture", "Runtime", "64-bit process",
        ];
        if (OperatingSystem.IsLinux())
        {
            expected.AddRange(["Session type", "WAYLAND_DISPLAY set", "DISPLAY set", "APPIMAGE set"]);
        }

        expected.AddRange(["Executable", "Settings folder", "Data folder", "Managed library", "Error reports folder", "Last error report",
            "Legacy data retained", "Legacy library retained"]);

        Assert.AreEqual(string.Join(" | ", expected), string.Join(" | ", labels));
        StringAssert.StartsWith(report, "PaperRoute Diagnostics" + Environment.NewLine + "======================" + Environment.NewLine + Environment.NewLine);
        StringAssert.Contains(report, "Version: 1.1.0-test" + Environment.NewLine);
        StringAssert.Contains(report, "Update channel: Stable" + Environment.NewLine);
        StringAssert.Contains(report, "Installed build: No (developer/portable)" + Environment.NewLine);
        StringAssert.Contains(report, "Automatic update checks: On" + Environment.NewLine);
        StringAssert.Contains(report, "Work offline: Off" + Environment.NewLine);
        StringAssert.Contains(report, "Online services turned off: None" + Environment.NewLine);
        StringAssert.Contains(report, "OpenAlex key: Added" + Environment.NewLine);
        StringAssert.Contains(report, "Storage schema: 10" + Environment.NewLine);
        StringAssert.Contains(report, "Last error report: None" + Environment.NewLine);
        StringAssert.Contains(report, "64-bit process: " + Environment.Is64BitProcess + Environment.NewLine);
        Assert.Contains("Installed build: Yes", DiagnosticsReport.Build(Facts() with { InstalledBuild = true }, null));
        Assert.Contains("Installed build: " + DiagnosticsReport.NotKnownText, DiagnosticsReport.Build(Facts() with { InstalledBuild = null }, null));
    }

    // On every runner the report names the system it runs on, and the OS
    // line is the system's own description.
    [TestMethod]
    public void TheReportNamesItsSystem()
    {
        string report = Page(new MemorySession([], Papers.Today)).Diagnostics.ReportText;
        string system = OperatingSystem.IsWindows() ? "Windows" : OperatingSystem.IsMacOS() ? "macOS" : OperatingSystem.IsLinux() ? "Linux" : "an unknown system";

        Assert.Contains("System: " + system + Environment.NewLine, report);
        Assert.Contains("Runtime identifier: " + System.Runtime.InteropServices.RuntimeInformation.RuntimeIdentifier + Environment.NewLine, report);
        TestContext.WriteLine(report);
    }

    // What a tester copies holds no user name, no computer name and no path
    // under the home folder: a report built over such names and folders has
    // each replaced by its placeholder (PrivacyScrubber).
    [TestMethod]
    public void TheReportHoldsNoUserNameComputerNameOrPathUnderTheHome()
    {
        string home = Path.Combine(Path.GetTempPath(), "Users", "pat-quill");
        string data = Path.Combine(home, "AppData", "Local", "PaperRoute");
        var scrubber = new PrivacyScrubber(Path.Combine(home, "apps", "PaperRoute", "PaperRoute.exe"), Path.Combine(home, "work"), home, "pat-quill", "QUILL-DESKTOP-7");
        DiagnosticsFacts facts = Facts() with
        {
            ExecutablePath = Path.Combine(home, "apps", "PaperRoute", "PaperRoute.exe"),
            SettingsFolder = data,
            DataFolder = Path.Combine(data, "data"),
            ManagedLibrary = Path.Combine(home, "Documents", "PaperRoute Library"),
            ErrorReportsFolder = Path.Combine(data, "logs"),
            StorageProfile = "Standard on QUILL-DESKTOP-7 for Pat-Quill",
            Scrubber = scrubber,
        };

        string report = DiagnosticsReport.Build(facts, new AppSettings());

        Assert.DoesNotContain("pat-quill", report.ToLowerInvariant(), "The user name is in the report:\n" + report);
        Assert.DoesNotContain("quill-desktop-7", report.ToLowerInvariant(), "The computer name is in the report:\n" + report);
        Assert.DoesNotContain(home, report, StringComparison.OrdinalIgnoreCase, "A path under the home folder is in the report:\n" + report);
        Assert.Contains("Executable: PaperRoute.exe" + Environment.NewLine, report);
        Assert.Contains("Data folder: " + Path.Combine(PrivacyScrubber.HomeFolder, "AppData", "Local", "PaperRoute", "data"), report);
        Assert.Contains(PrivacyScrubber.ComputerName, report);
        Assert.Contains(PrivacyScrubber.UserName, report);
    }

    // The report this process builds holds neither this computer's name, nor
    // the user's, nor the home folder.
    [TestMethod]
    public void TheReportOfThisProcessHoldsNoNameOfThisComputerOrItsUser()
    {
        string report = Page(new MemorySession([], Papers.Today)).Diagnostics.ReportText;
        string home = Environment.GetFolderPath(Environment.SpecialFolder.UserProfile).TrimEnd('/', '\\');
        string[] placeholders = [PrivacyScrubber.ProgramFolder, PrivacyScrubber.WorkingFolder, PrivacyScrubber.HomeFolder, PrivacyScrubber.UserName, PrivacyScrubber.ComputerName];
        string withoutPlaceholders = placeholders.Aggregate(report, (text, placeholder) => text.Replace(placeholder, string.Empty, StringComparison.Ordinal));

        foreach (string name in new[] { Environment.UserName, Environment.MachineName }.Where(name => name.Trim().Length >= 2))
        {
            Assert.DoesNotContain(name, withoutPlaceholders, StringComparison.OrdinalIgnoreCase, "A name of this computer or its user is in the report.");
        }

        if (home.Length > 1)
        {
            Assert.DoesNotContain(home, report, StringComparison.OrdinalIgnoreCase, "The home folder is in the report.");
        }
    }

    // "Last error report:" names the newest report of the error path's
    // folder by its time and file name, never its path or content; "None"
    // for a folder with none, or none at all.
    [TestMethod]
    public void TheLastErrorReportIsNamedByItsTimeAndFileOnly()
    {
        string logs = Path.Combine(_root, "logs");
        Directory.CreateDirectory(logs);
        Assert.AreEqual("None", DiagnosticsFacts.LastErrorReportIn(logs));
        Assert.AreEqual("None", DiagnosticsFacts.LastErrorReportIn(Path.Combine(_root, "no-such-folder")));
        Assert.AreEqual("None", DiagnosticsFacts.LastErrorReportIn(null));

        File.WriteAllText(Path.Combine(logs, "error-report_20261209_160000_001.txt"), "an older report");
        File.WriteAllText(Path.Combine(logs, "error-report_20261210_090807_123.txt"), "The reviewer's secret comment");
        File.WriteAllText(Path.Combine(logs, "notes.txt"), "not a report");

        string last = DiagnosticsFacts.LastErrorReportIn(logs);
        Assert.AreEqual("2026-12-10 09:08:07 (error-report_20261210_090807_123.txt)", last);

        string report = DiagnosticsReport.Build(Facts() with { LastErrorReport = last }, null);
        Assert.Contains("Last error report: " + last + Environment.NewLine, report);
        Assert.DoesNotContain("secret", report);
    }

    // The services turned off by name, the assistant never among them, and
    // today's assistant lines; never an address, host or key.
    [TestMethod]
    public void TheServicesAndAssistantLinesAreTodays()
    {
        OnlineService crossref = OnlineServiceCatalog.Services.Single(service => service.Id == OnlineServiceCatalog.Crossref);
        var settings = new AppSettings();
        settings.OnlineServices.TurnedOff.AddRange([OnlineServiceCatalog.Crossref, OnlineServiceCatalog.AssistantClaude]);
        Assert.AreEqual(crossref.Name, DiagnosticsReport.TurnedOffServices(settings));

        Assert.AreEqual("AI assistant: Off | Claude key: Not added | Server key: Not added", Lines(null, false, false));
        Assert.AreEqual("AI assistant: On (Claude, claude-opus-5-5) | Claude key: Added | Server key: Not added",
            Lines(new AssistantSettings { Enabled = true, ClaudeModel = "not a model id!" }, true, false));
        Assert.AreEqual("AI assistant: On (Claude, claude-sonnet-5) | Claude key: Not added | Server key: Added",
            Lines(new AssistantSettings { Enabled = true, ClaudeModel = " claude-sonnet-5 " }, false, true));
        Assert.AreEqual("AI assistant: On (OpenAI-compatible server on this computer) | Claude key: Not added | Server key: Not added",
            Lines(new AssistantSettings { Enabled = true, Provider = AssistantProvider.Compatible, Endpoint = "http://localhost:11434/v1" }, false, false));
        string elsewhere = Lines(new AssistantSettings { Enabled = true, Provider = AssistantProvider.Compatible, Endpoint = "https://models.example.test/v1" }, false, false);
        Assert.AreEqual("AI assistant: On (OpenAI-compatible server elsewhere, https) | Claude key: Not added | Server key: Not added", elsewhere);
        Assert.AreEqual("AI assistant: On (OpenAI-compatible server, not set up) | Claude key: Not added | Server key: Not added",
            Lines(new AssistantSettings { Enabled = true, Provider = AssistantProvider.Compatible, Endpoint = string.Empty }, false, false));

        static string Lines(AssistantSettings? assistant, bool claude, bool server) =>
            string.Join(" | ", DiagnosticsReport.AssistantLines(assistant, claude, server));
    }

    // Save Report...: the picker is offered today's file name, and the report
    // is written to the file chosen, as UTF-8 with no byte order mark, read
    // back from disk; the note says so (DiagnosticsForm.vb:325-357).
    [TestMethod]
    public void SaveReportWritesTheReportIntoTheChosenFile()
    {
        DiagnosticsSectionViewModel diagnostics = Page(new MemorySession([], Papers.Today)).Diagnostics;
        string chosen = Path.Combine(_root, "report.txt");
        var platform = new RecordingAboutPlatform { Chosen = chosen };
        diagnostics.Platform = platform;

        diagnostics.SaveReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.HasCount(1, platform.Suggested);
        Assert.MatchesRegex(new Regex(@"^PaperRoute_Diagnostics_\d{4}-\d{2}-\d{2}_\d{4}\.txt$"), platform.Suggested[0]);
        Assert.AreEqual("PaperRoute_Diagnostics_2026-12-11_0905.txt", DiagnosticsSectionViewModel.FileNameFor(new DateTime(2026, 12, 11, 9, 5, 42)));
        byte[] written = File.ReadAllBytes(chosen);
        Assert.IsFalse(written.Length >= 3 && written[0] == 0xEF && written[1] == 0xBB && written[2] == 0xBF, "The report has a byte order mark.");
        Assert.AreEqual(diagnostics.ReportText, Encoding.UTF8.GetString(written));
        Assert.AreEqual(DiagnosticsSectionViewModel.SavedText, diagnostics.Note);
    }

    // No file chosen writes nothing and says nothing, as today's Cancel; a
    // file the disk refuses is said with its reason.
    [TestMethod]
    public void ACancelledSaveWritesNothingAndARefusedOneSaysWhy()
    {
        DiagnosticsSectionViewModel diagnostics = Page(new MemorySession([], Papers.Today)).Diagnostics;
        var platform = new RecordingAboutPlatform { Chosen = null };
        diagnostics.Platform = platform;

        diagnostics.SaveReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.HasCount(1, platform.Suggested);
        Assert.AreEqual(string.Empty, diagnostics.Note);
        Assert.IsEmpty(Directory.GetFileSystemEntries(_root));

        platform.Chosen = Path.Combine(_root, "no-such-folder", "report.txt");
        diagnostics.SaveReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        StringAssert.StartsWith(diagnostics.Note, DiagnosticsSectionViewModel.CouldNotSaveText + " ");
        Assert.IsFalse(File.Exists(platform.Chosen));
    }

    // Open Data Folder opens the library's data folder through the window's
    // launcher; one the system could not open, or that failed, is said.
    [TestMethod]
    public void OpenDataFolderOpensTheDataFolderAndSaysWhenItCannot()
    {
        DiagnosticsSectionViewModel diagnostics = Page(new MemorySession([], Papers.Today)).Diagnostics;
        var platform = new RecordingAboutPlatform();
        diagnostics.Platform = platform;

        diagnostics.OpenDataFolderCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.HasCount(1, platform.Opened);
        Assert.AreEqual(StorageLocations.LibraryDataFolder(), platform.Opened[0]);
        Assert.AreEqual(diagnostics.DataFolder, platform.Opened[0]);
        Assert.AreEqual(string.Empty, diagnostics.Note, "A folder that opened says nothing, as today.");

        platform.OpenAnswer = false;
        diagnostics.OpenDataFolderCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(DiagnosticsSectionViewModel.CouldNotOpenText, diagnostics.Note);

        platform.OpenFailure = new IOException("The file manager is not there.");
        diagnostics.OpenDataFolderCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(DiagnosticsSectionViewModel.CouldNotOpenText + " The file manager is not there.", diagnostics.Note);
    }

    // Nothing here writes the library: every command works on a read-only
    // snapshot, on a person's own library (read-only here as it was until
    // 1.1.0-preview.1; the commands do not ask), and while library work runs,
    // and no library save is asked for.
    [TestMethod]
    public void EveryCommandWorksOnAReadOnlyLibraryAndWhileTheLibraryIsBusy()
    {
        foreach (LibraryKind kind in new[] { LibraryKind.Snapshot, LibraryKind.Own })
        {
            var session = new MemorySession([], Papers.Today) { Kind = kind };
            session.SetWorking(true);
            SettingsPageViewModel page = SettingsSurfaces.Model(session, SettingsPageViewModel.GeneralSection);
            string chosen = Path.Combine(_root, kind + ".txt");
            var platform = new RecordingAboutPlatform { Chosen = chosen };
            page.About.Platform = platform;
            page.Diagnostics.Platform = platform;

            Assert.IsTrue(page.About.CopyVersionInfoCommand.CanExecute(null), kind + ": Copy Version Info is off.");
            Assert.IsTrue(page.Diagnostics.CopyReportCommand.CanExecute(null) && page.Diagnostics.SaveReportCommand.CanExecute(null)
                && page.Diagnostics.OpenDataFolderCommand.CanExecute(null), kind + ": a Diagnostics command is off.");
            page.About.CopyVersionInfoCommand.ExecuteAsync(null).GetAwaiter().GetResult();
            page.Diagnostics.CopyReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();
            page.Diagnostics.SaveReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();
            page.Diagnostics.OpenDataFolderCommand.ExecuteAsync(null).GetAwaiter().GetResult();

            Assert.HasCount(2, platform.Copied, kind + ": not both copies were made.");
            Assert.AreEqual(page.Diagnostics.ReportText, platform.Copied[1]);
            Assert.IsTrue(File.Exists(chosen), kind + ": the report was not saved.");
            Assert.HasCount(1, platform.Opened);
            Assert.AreEqual(0, session.SavesAsked, kind + ": a library save was asked for.");
        }
    }

    // The report names the settings saved: built for the visit, and again
    // once a save of the preferences has gone through.
    [TestMethod]
    public void TheReportIsBuiltAgainAfterTheSettingsAreSaved()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        SettingsPageViewModel page = harness.Page;
        Assert.Contains("Update channel: Stable" + Environment.NewLine, page.Diagnostics.ReportText);

        page.UpdateChannelIndex = 1;
        page.CheckForUpdatesAutomatically = false;
        Assert.Contains("Update channel: Stable" + Environment.NewLine, page.Diagnostics.ReportText, "The unsaved copy is not the report's.");
        page.SaveAsync().GetAwaiter().GetResult();
        ((QueuedUiDispatcher)harness.Navigator.Services.Dispatcher).RunAll();

        Assert.HasCount(1, session.Saves);
        Assert.Contains("Update channel: Preview" + Environment.NewLine, page.Diagnostics.ReportText);
        Assert.Contains("Automatic update checks: Off" + Environment.NewLine, page.Diagnostics.ReportText);
    }

    // A save of the preferences that fails puts the settings back after
    // IsSaving has fallen: the report built again names the settings still
    // saved, never the copy the save refused.
    [TestMethod]
    public void AFailedSettingsSaveLeavesTheReportNamingTheSavedSettings()
    {
        var session = new SettingsSession { SaveAnswer = false };
        var harness = new SettingsHarness(session);
        SettingsPageViewModel page = harness.Page;

        page.UpdateChannelIndex = 1;
        page.CheckForUpdatesAutomatically = false;
        page.SaveAsync().GetAwaiter().GetResult();
        ((QueuedUiDispatcher)harness.Navigator.Services.Dispatcher).RunAll();

        Assert.HasCount(1, session.Saves, "The save was not tried.");
        Assert.AreEqual(AppUpdateChannel.Stable, session.Settings.UpdateChannel, "The failed save did not put the settings back.");
        Assert.Contains("Update channel: Stable" + Environment.NewLine, page.Diagnostics.ReportText);
        Assert.Contains("Automatic update checks: On" + Environment.NewLine, page.Diagnostics.ReportText);
    }

    // "Work offline:" says what the online gate holds now, as today's report
    // read OnlineAccess.IsWorkingOffline; with no gate, the settings say.
    [TestMethod]
    public void WorkOfflineIsWhatTheGateHoldsNow()
    {
        var settings = new AppSettings();
        settings.OnlineServices.WorkOffline = false;
        Assert.Contains("Work offline: On" + Environment.NewLine, DiagnosticsReport.Build(Facts(), settings, workingOffline: true));
        Assert.Contains("Work offline: Off" + Environment.NewLine, DiagnosticsReport.Build(Facts(), settings));

        bool offline = true;
        var diagnostics = new DiagnosticsSectionViewModel(() => settings, Facts, workingOffline: () => offline);
        Assert.Contains("Work offline: On" + Environment.NewLine, diagnostics.ReportText);
        offline = false;
        settings.OnlineServices.WorkOffline = true;
        diagnostics.Refresh();
        Assert.Contains("Work offline: Off" + Environment.NewLine, diagnostics.ReportText);
    }

    // Each command first clears what the last one said: a folder that opened
    // after one that could not leaves no failure standing, and a save the
    // person cancelled leaves no earlier "saved".
    [TestMethod]
    public void EachCommandClearsTheLastNoteFirst()
    {
        SettingsPageViewModel page = Page(new MemorySession([], Papers.Today));
        DiagnosticsSectionViewModel diagnostics = page.Diagnostics;
        var platform = new RecordingAboutPlatform { OpenAnswer = false, Chosen = Path.Combine(_root, "report.txt") };
        diagnostics.Platform = platform;

        diagnostics.OpenDataFolderCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(DiagnosticsSectionViewModel.CouldNotOpenText, diagnostics.Note);
        platform.OpenAnswer = true;
        diagnostics.OpenDataFolderCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(string.Empty, diagnostics.Note, "The failure stands beside a folder that opened.");

        diagnostics.SaveReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(DiagnosticsSectionViewModel.SavedText, diagnostics.Note);
        platform.Chosen = null;
        diagnostics.SaveReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(string.Empty, diagnostics.Note, "A cancelled save still says the report was saved.");

        platform.CopyFailure = new InvalidOperationException("The clipboard is held by another program.");
        page.About.Platform = platform;
        page.About.CopyVersionInfoCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        StringAssert.StartsWith(page.About.Note, AboutSectionViewModel.CouldNotCopyText);
        platform.CopyFailure = null;
        page.About.CopyVersionInfoCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual(AboutSectionViewModel.CopiedText, page.About.Note);
    }

    // A report file another program holds is said as today's
    // StorageFile.WriteFailureText says it: its name and what to do.
    [TestMethod]
    public void AReportFileAnotherProgramHoldsIsNamedWithWhatToDo()
    {
        DiagnosticsSectionViewModel diagnostics = Page(new MemorySession([], Papers.Today)).Diagnostics;
        string held = Path.Combine(_root, "held-report.txt");
        File.WriteAllText(held, "before");
        diagnostics.Platform = new RecordingAboutPlatform { Chosen = held };

        using (new FileStream(held, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
        {
            diagnostics.SaveReportCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        }

        Assert.AreEqual(DiagnosticsSectionViewModel.CouldNotSaveText + " held-report.txt is open in another program. Close it there, then try again.", diagnostics.Note);
        Assert.AreEqual("before", File.ReadAllText(held));
        Assert.AreEqual("Access is denied here.", DiagnosticsSectionViewModel.WriteFailureText(held, new UnauthorizedAccessException("Access is denied here.")));
    }

    // A link to About or Diagnostics opens Settings on General, where both are.
    [TestMethod]
    public void ALinkToAboutOrDiagnosticsOpensGeneral()
    {
        foreach (string section in new[] { SettingsPageViewModel.AboutSection, SettingsPageViewModel.DiagnosticsSection })
        {
            SettingsPageViewModel page = new SettingsHarness(new MemorySession([], Papers.Today), section).Page;
            Assert.AreEqual(0, page.SelectedTabIndex, section + " did not open General.");
        }
    }

    // The window of a person's start says whether this copy was installed;
    // an answer that fails is "not known", never a failure of the report.
    [TestMethod]
    public void TheInstalledLineFollowsTheWindowsAnswer()
    {
        Assert.IsNull(DiagnosticsFacts.ForThisProcess().InstalledBuild, "With no answer given, it is not known.");
        DiagnosticsFacts.InstalledBuildAnswer = () => true;
        Assert.IsTrue(DiagnosticsFacts.ForThisProcess().InstalledBuild);
        DiagnosticsFacts.InstalledBuildAnswer = () => throw new InvalidOperationException("No locator.");
        Assert.IsNull(DiagnosticsFacts.ForThisProcess().InstalledBuild);
    }

    // The page in the real window over the example: General shows the card
    // with both sections closed and, above Keep it safe, still fits the
    // window; Show opens About
    // with today's words, and Copy Version Info goes to the window's own
    // clipboard with the note; Show opens Diagnostics with the report, and
    // its three commands go through the platform. Pictures in Light and Dark.
    [TestMethod]
    [DataRow("Light", DisplayName = "TheGeneralTabShowsAboutAndDiagnostics(Light)")]
    [DataRow("Dark", DisplayName = "TheGeneralTabShowsAboutAndDiagnostics(Dark)")]
    public void TheGeneralTabShowsAboutAndDiagnostics(string theme)
    {
        LargeLibraryFixture.WriteExample(_root);
        using DiskLibrarySession session = OpenSession();
        string chosen = Path.Combine(_root, "saved-report.txt");

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, theme == "Dark" ? ThemeVariant.Dark : ThemeVariant.Light, DefaultWidth, DefaultHeight);
            Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
            Dispatcher.UIThread.RunJobs();
            SettingsPageView view = PageView(board);
            var page = (SettingsPageViewModel)view.DataContext!;

            // Everything above Keep it safe, General's last card, fits
            // (SettingsPageViewTests.NoTabScrollsAtTheDefaultWindowSize).
            ScrollViewer general = Named<ScrollViewer>(view, "GeneralScroller");
            double above = general.Extent.Height - SettingsPageViewTests.KeepItSafeHeight(view);
            if (above > general.Viewport.Height + 0.5)
            {
                found.Add($"General needs {above:0} px in {general.Viewport.Height:0} above Keep it safe");
            }

            found.AddRange(Shows(view, "About PaperRoute", page.About.Summary, "Diagnostics", DiagnosticsSectionViewModel.Summary, "Show"));
            if (Named<StackPanel>(view, "AboutBody").IsVisible || Named<StackPanel>(view, "DiagnosticsBody").IsVisible)
            {
                found.Add("A section is open at first");
            }

            if (AutomationProperties.GetName(Named<Button>(view, "AboutToggle")) != "Show About PaperRoute"
                || AutomationProperties.GetHeadingLevel(Named<TextBlock>(view, "AboutTitle")) != 2
                || AutomationProperties.GetHeadingLevel(Named<TextBlock>(view, "DiagnosticsTitle")) != 2)
            {
                found.Add("A section's heading or Show is not named for a screen reader");
            }

            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-about-closed-" + theme.ToLowerInvariant(), TestContext);

            board.Click(Named<Button>(view, "AboutToggle"));
            found.AddRange(Shows(view, "PaperRoute", "Track • Submit • Publish", page.About.VersionLine, AboutSectionViewModel.Description,
                page.About.LicenseText, "Copy Version Info", "Hide"));
            if (!(page.About.Platform is Desktop.Settings.About.WindowAboutPlatform))
            {
                found.Add("The view did not give About the window's platform");
            }

            board.Click(Named<Button>(view, "CopyVersionInfoButton"));
            if (!BoardWindow.WaitFor(() => page.About.HasNote, s_limit))
            {
                found.Add("Copy Version Info said nothing");
            }

            Task<string?> clipboard = (board.Window.Clipboard ?? throw new AssertFailedException("The window has no clipboard.")).TryGetTextAsync();
            if (!BoardWindow.WaitFor(() => clipboard.IsCompleted, s_limit) || clipboard.Result != page.About.VersionInfo)
            {
                found.Add("The window's clipboard holds \"" + (clipboard.IsCompleted ? clipboard.Result : "nothing yet") + "\"");
            }

            found.AddRange(Shows(view, AboutSectionViewModel.CopiedText));
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-about-open-" + theme.ToLowerInvariant(), TestContext);

            board.Click(Named<Button>(view, "AboutToggle"));
            var platform = new RecordingAboutPlatform { Chosen = chosen };
            page.Diagnostics.Platform = platform;
            board.Click(Named<Button>(view, "DiagnosticsToggle"));
            found.AddRange(Shows(view, DiagnosticsSectionViewModel.Summary, DiagnosticsSectionViewModel.PrivacyText, "Open Data Folder", "Save Report...", "Copy Report"));
            TextBox box = Named<TextBox>(view, "DiagnosticsReportBox");
            if (box.Text != page.Diagnostics.ReportText || !box.IsReadOnly || box.TextWrapping != TextWrapping.NoWrap
                || AutomationProperties.GetName(box) != "Diagnostics report" || box.SelectionEnd != box.SelectionStart)
            {
                found.Add("The report box is not today's read-only, unwrapped, named report with nothing selected");
            }

            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-diagnostics-open-" + theme.ToLowerInvariant(), TestContext);

            board.Click(Named<Button>(view, "CopyReportButton"));
            board.Click(Named<Button>(view, "SaveReportButton"));
            if (!BoardWindow.WaitFor(() => page.Diagnostics.Note == DiagnosticsSectionViewModel.SavedText, s_limit))
            {
                found.Add("Save Report said \"" + page.Diagnostics.Note + "\"");
            }

            found.AddRange(Shows(view, DiagnosticsSectionViewModel.SavedText));
            board.Click(Named<Button>(view, "OpenDataFolderButton"));
            Dispatcher.UIThread.RunJobs();
            if (platform.Copied.Count != 1 || platform.Copied[0] != page.Diagnostics.ReportText || platform.Opened.Count != 1
                || platform.Opened[0] != page.Diagnostics.DataFolder)
            {
                found.Add($"The platform saw {platform.Copied.Count} copies and {platform.Opened.Count} folders opened");
            }

            // A folder that opened says nothing, and clears what Save said.
            if (page.Diagnostics.HasNote || Named<TextBlock>(view, "DiagnosticsNote").IsEffectivelyVisible)
            {
                found.Add("After Open Data Folder the note still says \"" + page.Diagnostics.Note + "\"");
            }

            return found;
        });

        Assert.IsEmpty(problems, string.Join(Environment.NewLine, problems));
        Assert.AreEqual(File.ReadAllText(chosen), DiagnosticsReport.Build(DiagnosticsFacts.ForThisProcess(), session.Settings), "The saved report is not the one shown.");
    }

    // The open section says the help line's first sentence once (the join's
    // check saw it twice in settings-diagnostics-open-light.png: under the
    // title and again as the body's first line), and still says both of
    // today's sentences (DiagnosticsForm.vb:76).
    [TestMethod]
    public void TheOpenSectionSaysItsFirstSentenceOnce()
    {
        Assert.AreEqual(
            "Safe technical information for troubleshooting. Manuscript titles, notes, reviewer comments, and document contents are not included.",
            string.Join(" ", DiagnosticsSectionViewModel.Summary, DiagnosticsSectionViewModel.PrivacyText),
            "The two sentences are not today's help line.");

        string[] drawn = Headless.Run(() =>
        {
            var view = (SettingsPageView)AboutDiagnosticsSurfaces.DiagnosticsOpen(new MemorySession([], Papers.Today));
            var window = new Window { Width = DefaultWidth, Height = DefaultHeight, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                Control body = Named<StackPanel>(view, "DiagnosticsBody").Parent as Control
                    ?? throw new AssertFailedException("The Diagnostics body has no parent.");
                return body.GetVisualDescendants().Where(visual => visual is Visual { IsEffectivelyVisible: true }).SelectMany(TextsOf).ToArray();
            }
            finally
            {
                window.Close();
            }
        });

        string sentence = DiagnosticsSectionViewModel.Summary;
        Assert.AreEqual(1, drawn.Count(text => text.Contains(sentence, StringComparison.Ordinal)),
            $"\"{sentence}\" is shown other than once: " + string.Join(" | ", drawn));
        Assert.AreEqual(1, drawn.Count(text => text == DiagnosticsSectionViewModel.PrivacyText), "The help line's second sentence is not shown once.");
    }

    // The report's "Storage schema:" names the schema of the library this
    // process has open, read where the core reads it (the data root's
    // data\schema.json). The example, written as the new interface's seed
    // writes it (the core's files, no marker), is this core's schema, not 0,
    // the core's answer for a missing marker (the join's check read "Storage
    // schema: 0" on the example). A library whose marker says 7 is 7, one
    // that holds this core's version says it, and a marker that cannot be
    // read says so.
    [TestMethod]
    public void TheReportNamesTheOpenLibrarysSchema()
    {
        string current = StorageMigrationService.CurrentSchemaVersion.ToString(CultureInfo.InvariantCulture);
        string? rootBefore = StorageEnvironment.RootOverride;
        var seen = new List<string>();
        try
        {
            StorageEnvironment.RootOverride = Path.Combine(_root, "example-profile");
            LargeLibraryFixture.WriteExample(StorageMigrationService.CurrentDataRoot());
            Assert.IsTrue(File.Exists(Path.Combine(StorageMigrationService.CurrentDataRoot(), "data", "manuscripts.json")), "The example was not written where the core reads it.");
            Assert.IsFalse(File.Exists(StorageMigrationService.SchemaFilePath()), "The example's seed writes no marker; this test needs none.");
            Assert.AreEqual(0, StorageMigrationService.ReadSchemaVersion(), "The core reads a missing marker as 0.");
            seen.Add("example " + SchemaLine());

            StorageEnvironment.RootOverride = Path.Combine(_root, "older-profile");
            string marker = StorageMigrationService.SchemaFilePath();
            Directory.CreateDirectory(Path.GetDirectoryName(marker)!);
            File.WriteAllText(marker, "{\"SchemaVersion\":7}");
            seen.Add("older " + SchemaLine());

            File.WriteAllText(marker, "{\"SchemaVersion\":" + current + "}");
            seen.Add("current " + SchemaLine());

            File.WriteAllText(marker, "{\"SchemaVersion\":");
            seen.Add("unreadable " + SchemaLine());
        }
        finally
        {
            StorageEnvironment.RootOverride = rootBefore;
        }

        CollectionAssert.AreEqual(
            new[]
            {
                "example Storage schema: " + current,
                "older Storage schema: 7",
                "current Storage schema: " + current,
                "unreadable Storage schema: " + DiagnosticsReport.CouldNotBeReadText,
            },
            seen,
            string.Join(Environment.NewLine, seen));
        Assert.AreNotEqual("0", current, "This core's schema is a real version.");
    }

    // The report box draws in the technical font, a monospace family with a
    // name each system has (Consolas on Windows, Menlo on macOS, DejaVu Sans
    // Mono on Ubuntu), so the report's lines read as today's Consolas did
    // (DiagnosticsForm.vb:90); the join's check found it in Inter. The box's
    // own family is the token's, and the help line beside it keeps Inter.
    [TestMethod]
    public void TheReportBoxIsMonospace()
    {
        (FontFamily box, FontFamily help, object? token) = Headless.Run(() =>
        {
            var view = (SettingsPageView)AboutDiagnosticsSurfaces.DiagnosticsOpen(new MemorySession([], Papers.Today));
            var window = new Window { Width = DefaultWidth, Height = DefaultHeight, Content = view };
            window.Show();
            try
            {
                Dispatcher.UIThread.RunJobs();
                TextBlock line = view.GetVisualDescendants().OfType<TextBlock>()
                    .Single(block => block.Text == DiagnosticsSectionViewModel.PrivacyText);
                window.TryFindResource("TechnicalFontFamily", window.ActualThemeVariant, out object? found);
                return (Named<TextBox>(view, "DiagnosticsReportBox").FontFamily, line.FontFamily, found);
            }
            finally
            {
                window.Close();
            }
        });

        string[] names = [.. box.FamilyNames];
        Assert.AreEqual(token, box, "The report box does not take TechnicalFontFamily.");
        CollectionAssert.IsSubsetOf(new[] { "Consolas", "Menlo", "DejaVu Sans Mono" }, names,
            "The report box's family lacks a monospace face of Windows, macOS or Ubuntu: " + string.Join(", ", names));
        Assert.AreEqual("Consolas", box.FamilyNames.PrimaryFamilyName, "Windows draws the report in today's Consolas.");
        Assert.AreEqual("Inter", help.FamilyNames.PrimaryFamilyName, "The help line beside the box left Inter.");
    }

    // The report's "Storage schema:" line for the facts of this process now.
    private static string SchemaLine()
    {
        DiagnosticsFacts facts = DiagnosticsFacts.ForThisProcess();
        string line = DiagnosticsReport.Build(facts, null).Split(Environment.NewLine).Single(text => text.StartsWith("Storage schema: ", StringComparison.Ordinal));
        Assert.AreEqual("Storage schema: " + facts.SchemaVersion, line, "The report's line is not the facts' schema.");
        return line;
    }

    private static SettingsPageViewModel Page(ILibrarySession session) => new SettingsHarness(session).Page;

    // Facts of a made-up copy, with no folder or name of this computer's.
    private static DiagnosticsFacts Facts() => new()
    {
        Version = "1.1.0-test",
        InstalledBuild = false,
        StorageProfile = "Standard",
        SchemaVersion = "10",
        OpenAlexKeyStored = true,
        ExecutablePath = Path.Combine("apps", "PaperRoute.exe"),
        SettingsFolder = "PaperRoute",
        DataFolder = Path.Combine("PaperRoute", "data"),
        ManagedLibrary = "PaperRoute Library",
        ErrorReportsFolder = Path.Combine("PaperRoute", "logs"),
        LastErrorReport = DiagnosticsReport.NoneText,
        System = PlatformFacts.Read(_ => null, 1.0, string.Empty, string.Empty),
        Scrubber = new PrivacyScrubber(null, null, null, null, null),
    };

    private DiskLibrarySession OpenSession()
    {
        var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult();
        return session;
    }

    private static SettingsPageView PageView(BoardWindow board) =>
        board.Window.GetVisualDescendants().OfType<SettingsPageView>().SingleOrDefault(view => view.IsEffectivelyVisible)
        ?? throw new AssertFailedException("The window shows no Settings page.");

    // A control by name anywhere in the page, the sections' own name scopes included.
    private static T Named<T>(Control view, string name)
        where T : Control =>
        view.GetVisualDescendants().OfType<T>().SingleOrDefault(control => control.Name == name)
        ?? throw new AssertFailedException($"The Settings page has no {typeof(T).Name} named {name}.");

    // Each text the page should draw, that it does not.
    private static IEnumerable<string> Shows(SettingsPageView view, params string[] texts)
    {
        Dispatcher.UIThread.RunJobs();
        HashSet<string> drawn = [.. view.GetVisualDescendants().Where(visual => visual is Visual { IsEffectivelyVisible: true }).SelectMany(TextsOf)];
        return texts.Where(text => !drawn.Contains(text)).Select(text => $"\"{text}\" is not shown");
    }

    private static IEnumerable<string> TextsOf(Visual visual) => visual switch
    {
        AccessText { Text: { Length: > 0 } text } => [text.Replace("_", string.Empty, StringComparison.Ordinal)],
        TextBlock { Text: { Length: > 0 } text } => [text],
        Avalonia.Controls.Presenters.ContentPresenter { Content: string text } => [text],
        _ => [],
    };
}

// The window's clipboard, save picker and launcher as a test gives them:
// each records what it was asked, and answers as the test says.
internal sealed class RecordingAboutPlatform : IAboutPlatform
{
    public List<string> Copied { get; } = [];

    public Exception? CopyFailure { get; set; }

    // The file names the picker was offered, and the path it answers (null: none chosen).
    public List<string> Suggested { get; } = [];

    public string? Chosen { get; set; }

    public List<string> Opened { get; } = [];

    public bool OpenAnswer { get; set; } = true;

    public Exception? OpenFailure { get; set; }

    public Task CopyTextAsync(string text)
    {
        if (CopyFailure is not null)
        {
            return Task.FromException(CopyFailure);
        }

        Copied.Add(text);
        return Task.CompletedTask;
    }

    public Task<string?> ChooseReportFileAsync(string suggestedName)
    {
        Suggested.Add(suggestedName);
        return Task.FromResult(Chosen);
    }

    public Task<bool> OpenFolderAsync(string folder)
    {
        Opened.Add(folder);
        return OpenFailure is not null ? Task.FromException<bool>(OpenFailure) : Task.FromResult(OpenAnswer);
    }
}

// The surfaces' catalog entries (TargetSurfaceCatalog): the Settings page on
// General with About or Diagnostics opened, over a recording platform.
internal static class AboutDiagnosticsSurfaces
{
    public static Control AboutOpen(ILibrarySession? session) => View(session, page => page.About.IsOpen = true);

    public static Control DiagnosticsOpen(ILibrarySession? session) => View(session, page => page.Diagnostics.IsOpen = true);

    private static SettingsPageView View(ILibrarySession? session, Action<SettingsPageViewModel> open)
    {
        SettingsPageViewModel page = SettingsSurfaces.Model(
            session ?? throw new InvalidOperationException("The Settings page needs a library."), SettingsPageViewModel.GeneralSection);
        var platform = new RecordingAboutPlatform();
        page.About.Platform = platform;
        page.Diagnostics.Platform = platform;
        open(page);
        return new SettingsPageView { DataContext = page };
    }
}
