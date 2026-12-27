using System.Text.Json;
using Avalonia.Threading;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Startup;
using PaperRoute.Desktop.Startup.MidSession;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Startup;
using static PaperRoute.Desktop.Tests.Startup.MidSession.RecoveryPanelHarness;

namespace PaperRoute.Desktop.Tests.Startup.MidSession;

// "--recovery-check" (#421, build 6, LOADFAIL; start-up design RC1): its
// arguments, its records, and its steps run headless over a folder of its
// own in the temporary folder, with the core's own recovery service over
// that folder and a recording relauncher. The switch itself runs from the
// packed program in build.yml's jobs on each system (PackedRecoveryTests);
// no test here starts a copy, and none touches a person's library, settings
// or Documents folder.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class RecoveryCheckTests : StorageCheckedTests
{
    [TestMethod]
    public void TheRecoveryCheckIsReadWithItsTestRoot()
    {
        Assert.IsTrue(TrialOptions.TryParse(["--recovery-check", "C:/r.json", "--test-root", "T"], out TrialOptions? first, out string? error), error);
        Assert.AreEqual("C:/r.json", first.RecoveryCheckFile);
        Assert.AreEqual("T", first.TestRoot);
        Assert.IsNull(first.RestartedBy);
        Assert.AreEqual(StartupMode.Check, DesktopStartupSteps.ModeOf(first), "The recovery check is a check: a second copy of it must not exit 0.");
        Assert.IsFalse(SessionStart.OpensTheOwnLibrary(first), "The recovery check would open a person's own library.");
        Assert.AreEqual("C:/r.json", RecoveryCheck.RecordFileOf(first));

        // The restarted copy, as the hand-over starts it: the same arguments
        // and the copy it replaces. It writes its own record.
        IReadOnlyList<string> restarted = HandOver.ReplacementArguments(["--recovery-check", "C:/r.json", "--test-root", "T"], 4242);
        Assert.IsTrue(TrialOptions.TryParse(restarted, out TrialOptions? second, out error), error);
        Assert.AreEqual("C:/r.json", second.RecoveryCheckFile);
        Assert.AreEqual("T", second.TestRoot);
        Assert.AreEqual(4242, second.RestartedBy);
        Assert.AreEqual("C:/r.replacement.json", RecoveryCheck.RecordFileOf(second));
    }

    [TestMethod]
    [DataRow("--recovery-check|C:/r.json", "\"--recovery-check\" needs \"--test-root <folder>\": it never opens your own library.", DisplayName = "no test root")]
    [DataRow("--recovery-check", "\"--recovery-check\" needs the full path of the JSON file", DisplayName = "no record")]
    [DataRow("--recovery-check|C:/r.json|--recovery-check|C:/s.json|--test-root|T", "\"--recovery-check\" is given twice.", DisplayName = "given twice")]
    [DataRow("--recovery-check|C:/r.json|--example", "leave out every other check, \"--example\" and \"--snapshot-from\"", DisplayName = "with the example")]
    [DataRow("--recovery-check|C:/r.json|--snapshot-from|C:/library", "leave out every other check", DisplayName = "with a snapshot")]
    [DataRow("--recovery-check|C:/r.json|--test-root|T|--self-check", "leave out every other check", DisplayName = "with the self-check")]
    [DataRow("--recovery-check|C:/r.json|--test-root|T|--start-check|C:/s.json|--action|hold", "leave out every other check", DisplayName = "with the start check")]
    [DataRow("--recovery-check|C:/r.json|--test-root|T|--window-check|C:/w.json|--example", "leave out every other check", DisplayName = "with the window check")]
    [DataRow("--recovery-check|C:/r.json|--where-check", "leave out every other check", DisplayName = "with the where check")]
    public void TheRecoveryCheckIsRefusedWithoutATestRootOrWithAnotherMode(string commandLine, string expected)
    {
        bool parsed = TrialOptions.TryParse(commandLine.Split('|'), out TrialOptions? options, out string? error);

        Assert.IsFalse(parsed, $"The command line {commandLine} was accepted.");
        Assert.IsNull(options);
        StringAssert.Contains(error, expected);
    }

    [TestMethod]
    public void ARecordThatExistsOrIsNotAFullJsonPathIsRefused()
    {
        string folder = Path.Combine(Path.GetTempPath(), "PaperRoute-RecoveryCheckTests-" + Guid.NewGuid().ToString("N")[..8]);
        Directory.CreateDirectory(folder);
        try
        {
            string record = Path.Combine(folder, "recovery.json");
            Assert.IsNull(RecoveryCheck.RefusalFor(record), "A new file in a folder of the temporary folder was refused.");
            Assert.IsFalse(File.Exists(record), "The rule made the file.");

            File.WriteAllText(record, "{}");
            StringAssert.Contains(RecoveryCheck.RefusalFor(record), "does not replace a file");
            StringAssert.Contains(RecoveryCheck.RefusalFor("recovery.json"), "\"--recovery-check\" needs the full path of the JSON file to write");
            StringAssert.Contains(RecoveryCheck.RefusalFor(Path.Combine(folder, "recovery.txt")), "does not end in .json");
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [TestMethod]
    public void TheRecordsSayWhatEachCopySawAndPassOnlyWhenAllOfItHolds()
    {
        var first = new RecoveryCheckRecord(RecoveryCheck.FirstRole, RelaunchTarget.FromProcessPath)
        {
            PanelShown = true,
            Heading = "PaperRoute could not read your manuscript library.",
            OffersRestore = true,
            DamagedFileUnchangedAtPanel = true,
            BackupManuscripts = RecoveryCheck.ExpectedManuscripts,
            Restored = true,
            DamagedFileKept = true,
            Status = "restored",
            CloseButton = "Open PaperRoute",
            Restart = RecoveryCheck.Asked,
            Damaged = [1, 2, 3],
        };
        Assert.IsFalse(first.Passed, "A check whose restart was only asked for passed.");
        first.Restart = RecoveryCheck.HandedOver;
        Assert.IsTrue(first.Passed);

        using (JsonDocument json = JsonDocument.Parse(RecoveryCheck.ToJson(first)))
        {
            JsonElement root = json.RootElement;
            Assert.AreEqual("recovery-check", root.GetProperty("mode").GetString());
            Assert.AreEqual(1, root.GetProperty("formatVersion").GetInt32());
            Assert.AreEqual("first", root.GetProperty("role").GetString());
            Assert.AreEqual("process path", root.GetProperty("startedFrom").GetString());
            Assert.IsTrue(root.GetProperty("panelShown").GetBoolean());
            Assert.IsTrue(root.GetProperty("offersRestore").GetBoolean());
            Assert.IsFalse(root.GetProperty("offersPreviousSave").GetBoolean());
            Assert.IsTrue(root.GetProperty("damagedFileUnchangedAtPanel").GetBoolean());
            Assert.AreEqual("039058c6f2c0cb492c533b0a4d14ef77cc0f78abccced5287d84a1a2011cfb81", root.GetProperty("damagedSha256").GetString());
            Assert.AreEqual(3, root.GetProperty("backupManuscripts").GetInt32());
            Assert.IsTrue(root.GetProperty("restored").GetBoolean());
            Assert.IsTrue(root.GetProperty("damagedFileKept").GetBoolean());
            Assert.AreEqual("Open PaperRoute", root.GetProperty("closeButton").GetString());
            Assert.AreEqual("handed over", root.GetProperty("restart").GetString());
            Assert.AreEqual(JsonValueKind.Null, root.GetProperty("error").ValueKind);
            Assert.IsTrue(root.GetProperty("passed").GetBoolean());
        }

        first.Error = "The restore did not go through.";
        Assert.IsFalse(first.Passed, "A record with an error passed.");

        var replacement = new RecoveryCheckRecord(RecoveryCheck.ReplacementRole, RelaunchTarget.FromAppBundle) { RestartedBy = 4242, Manuscripts = 2 };
        Assert.IsFalse(replacement.Passed, "A restarted copy that read two manuscripts passed.");
        replacement.Manuscripts = RecoveryCheck.ExpectedManuscripts;
        using JsonDocument second = JsonDocument.Parse(RecoveryCheck.ToJson(replacement));
        Assert.AreEqual("replacement", second.RootElement.GetProperty("role").GetString());
        Assert.AreEqual("app bundle", second.RootElement.GetProperty("startedFrom").GetString());
        Assert.AreEqual(4242, second.RootElement.GetProperty("restartedBy").GetInt32());
        Assert.AreEqual(3, second.RootElement.GetProperty("manuscripts").GetInt32());
        Assert.IsTrue(second.RootElement.GetProperty("passed").GetBoolean());
        Assert.IsFalse(second.RootElement.TryGetProperty("panelShown", out _), "The restarted copy's record speaks of a panel it never opens.");
    }

    // The check's steps, as the first copy and then the restarted copy run
    // them: the library and its backup made through the session, both files
    // cut, the real main window over it, the panel's own buttons pressed by
    // the driver, the restart asked for once, and the restored library read
    // back from disk.
    [TestMethod]
    public void TheCheckDamagesItsOwnLibraryAndThePanelRestoresIt()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        string backup = Path.Combine(folder.Root, RecoveryCheck.BackupFileName);
        var record = new RecoveryCheckRecord(RecoveryCheck.FirstRole, RelaunchTarget.FromProcessPath);
        using (DiskLibrarySession maker = folder.Open(folder.Ready()))
        {
            Assert.IsNull(RecoveryCheck.MakeLibraryAsync(maker, backup).GetAwaiter().GetResult());
        }

        record.Damaged = RecoveryCheck.Damage(folder.DataFolder);
        record.Backup = backup;
        var relauncher = new FakeRelauncher();
        string[] args = ["--recovery-check", "r.json", "--test-root", "T"];

        // Opened here, off the interface thread: the storage step's wait would hold the thread its end comes back on.
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            (int code, string waitedFor) = Headless.Run(() =>
            {
                (MainWindow window, ShellViewModel shell) = Show(opened);
                var driver = new RecoveryCheckDriver(window, shell, opened, record, () => RecoveryOver(folder), new HandOver(relauncher), args, text => text);
                _ = shell.LoadCommand.ExecuteAsync(null);
                int? ended = null;
                bool done = BoardWindow.WaitFor(() => (ended = driver.Step()) is not null, Limit);
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return (done ? ended!.Value : -1, driver.WaitingFor);
            });

            Assert.AreNotEqual(-1, code, $"The check did not end: it waited for {waitedFor}. {RecoveryCheck.ToJson(record)}");
            Assert.AreEqual(0, code, RecoveryCheck.ToJson(record));
            Assert.IsTrue(record.Passed, RecoveryCheck.ToJson(record));
            Assert.IsTrue(record.PanelShown && record.OffersRestore && record.DamagedFileUnchangedAtPanel);
            Assert.AreEqual(RecoveryCheck.ExpectedManuscripts, record.BackupManuscripts);
            Assert.IsTrue(record.DamagedFileKept, "The damaged file was not kept in the ZIP from before the restore.");
            Assert.AreEqual("Open PaperRoute", record.CloseButton);
            Assert.AreEqual(RecoveryCheck.HandedOver, record.Restart);
            (string call, string[] arguments) = relauncher.Calls.Single();
            Assert.AreEqual("replacement", call, "The restart was not asked for exactly once.");
            CollectionAssert.AreEqual(args, arguments.Take(args.Length).ToArray(), "The restarted copy is not given this start's arguments, so it would not be the check's.");
        }
        finally
        {
            opened.Dispose();
        }

        var replacement = new RecoveryCheckRecord(RecoveryCheck.ReplacementRole, RelaunchTarget.FromProcessPath) { RestartedBy = 4242 };
        using DiskLibrarySession again = folder.Open(folder.Ready());
        RecoveryCheck.ReadBack(again, replacement);
        Assert.IsTrue(replacement.Passed, replacement.Error);
        CollectionAssert.AreEquivalent(
            new[] { RecoveryCheck.TitleOf(1), RecoveryCheck.TitleOf(2), RecoveryCheck.TitleOf(3) },
            again.Manuscripts.Select(manuscript => manuscript.Title).ToArray());
    }

    [TestMethod]
    public void ATestRootThatHoldsManuscriptsIsNeverDamaged()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        SortedDictionary<string, string> before = folder.Hashes();
        string backup = Path.Combine(folder.Root, RecoveryCheck.BackupFileName);

        string? refusal;
        using (DiskLibrarySession maker = folder.Open(folder.Ready()))
        {
            refusal = RecoveryCheck.MakeLibraryAsync(maker, backup).GetAwaiter().GetResult();
        }

        Assert.AreEqual(RecoveryCheck.LibraryThereMessage, refusal);
        Assert.IsFalse(File.Exists(backup), "A backup was written although the check refused.");
        StorageFixture.AssertSame(before, folder.Hashes(), "The refused check changed the library it found.");
    }

    [TestMethod]
    public void ARestartThatCannotHappenFailsTheCheckAndSaysSo()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        string backup = Path.Combine(folder.Root, RecoveryCheck.BackupFileName);
        var record = new RecoveryCheckRecord(RecoveryCheck.FirstRole, RelaunchTarget.FromProcessPath);
        using (DiskLibrarySession maker = folder.Open(folder.Ready()))
        {
            Assert.IsNull(RecoveryCheck.MakeLibraryAsync(maker, backup).GetAwaiter().GetResult());
        }

        record.Damaged = RecoveryCheck.Damage(folder.DataFolder);
        record.Backup = backup;
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            int code = Headless.Run(() =>
            {
                (MainWindow window, ShellViewModel shell) = Show(opened);
                var driver = new RecoveryCheckDriver(window, shell, opened, record, () => RecoveryOver(folder),
                    new HandOver(new FakeRelauncher { Refuse = "No program." }), [], text => text);
                _ = shell.LoadCommand.ExecuteAsync(null);
                int? ended = null;
                bool done = BoardWindow.WaitFor(() => (ended = driver.Step()) is not null, Limit);
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return done ? ended!.Value : -1;
            });

            Assert.AreEqual(1, code, RecoveryCheck.ToJson(record));
            Assert.IsFalse(record.Passed);
            Assert.IsTrue(record.Restored, "The restore itself went through.");
            Assert.AreEqual(RecoveryCheck.RestartFailed, record.Restart);
            StringAssert.StartsWith(record.Error, "PaperRoute did not restart: " + HandOver.CouldNotRestartText);
        }
        finally
        {
            opened.Dispose();
        }
    }

    // The panel's recovery over the folder's own library: the core's
    // service, as the app's StartupRecovery wraps it, on named folders.
    private static IStartupRecovery RecoveryOver(OwnLibraryFolder folder) => new StartupRecovery(
        new StartupRecoveryService(new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot), folder.ManagedLibraryRoot, folder.SchemaFilePath));
}
