using System.IO.Compression;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Threading;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.Desktop.Tests.Platform;
using PaperRoute.Desktop.Tests.Startup.OwnLibrary;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;
using static PaperRoute.Desktop.Tests.Startup.MidSession.RecoveryPanelHarness;

namespace PaperRoute.Desktop.Tests.Startup.MidSession;

// The recovery panel over libraries on disk (#421, build 6, LOADFAIL;
// start-up design 5.3, part b), headless: each library is a folder of its
// own in the temporary folder, loaded by the real session in the real main
// window, and put right through the core's own recovery service over that
// folder. The picker and the confirmation are stand-ins and the restart is
// a recording relauncher: no library of a person's, no settings and no
// Documents folder is touched, and no second copy starts.
// Limits of headless: HeadlessLimits.md
[TestClass]
public sealed class RecoveryPanelDiskTests : StorageCheckedTests
{
    private const string ThirdTitle = "A Third Paper on Tidal Mixing";

    // both-damaged: manuscripts.json and manuscripts.bak both cut. The panel
    // shows with Restore From Backup... and without Use the Previous Save,
    // and nothing changes until a choice. The newest of two backups, chosen
    // by its date, is confirmed with that date and its count and restored by
    // the core's service; the damaged file is kept in backups\ in the ZIP
    // 1.0.x names PaperRoute_PreRestore_<date>.zip; Open PaperRoute asks for
    // the restart once; and a new session reads the restored library back
    // from disk.
    [TestMethod]
    public void ADamagedLibraryShowsThePanelAndRestoresTheNewestBackup()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string chosenFrom = Path.Combine(folder.Root, "chosen-backups");
        Directory.CreateDirectory(chosenFrom);
        Backup(folder, Path.Combine(chosenFrom, "PaperRoute_Backup_first.zip"));
        AddManuscript(folder, ThirdTitle);
        Backup(folder, Path.Combine(chosenFrom, "PaperRoute_Backup_second.zip"));
        byte[] damaged = CutInHalf(folder.LibraryFile);
        CutInHalf(Path.Combine(folder.DataFolder, "manuscripts.bak"));
        SortedDictionary<string, string> before = folder.Hashes();

        IStartupRecovery recovery = RecoveryOver(folder);
        string newest = Directory.GetFiles(chosenFrom, "*.zip")
            .OrderBy(zip => recovery.InspectBackup(zip).CreatedUtc)
            .ThenBy(File.GetLastWriteTimeUtc)
            .Last();
        var questions = new RecordingStartupQuestions { Backup = newest, Confirms = true };
        var relauncher = new FakeRelauncher();
        int shutdowns = 0;
        // Opened here, off the interface thread: the storage step's wait would hold the thread its end comes back on.
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            (StartupFailureKind kind, bool previous, bool restore, int cards, SortedDictionary<string, string> atPanel, string status, string closeText) = Headless.Run(() =>
            {
                DiskLibrarySession session = opened;
                (MainWindow window, ShellViewModel shell) = Show(session, given =>
                {
                    given.LoadRecovery = () => recovery;
                    given.RecoveryQuestions = questions;
                    given.RestoreRestart = new RestoreRestart(new HandOver(relauncher), [], () => shutdowns++);
                });
                Task load = shell.LoadCommand.ExecuteAsync(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => load.IsCompleted && window.RecoveryPanel is not null, Limit), "The failed load showed no panel.");
                StartupFailureViewModel model = shell.RecoveryPanel!;
                var shown = (model.Failure.Kind, model.OffersPreviousSave, model.OffersRestore, session.Manuscripts.Count, folder.Hashes());

                Click(Part<Button>(window, "RestoreFromBackup"));
                Assert.IsTrue(BoardWindow.WaitFor(() => model.Recovered || (!model.IsWorking && model.Status.Length > 0 && model.CanRecover), Limit), "The restore did not end.");
                Assert.IsTrue(model.Recovered, $"The backup was not restored: {model.Status}");
                string said = model.Status;
                string button = AutomationProperties.GetName(Part<Button>(window, "CloseButton")) ?? string.Empty;

                Click(Part<Button>(window, "CloseButton"));
                Assert.IsTrue(BoardWindow.WaitFor(() => shutdowns > 0, Limit), $"PaperRoute did not restart: {model.Status}");
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return (shown.Kind, shown.OffersPreviousSave, shown.OffersRestore, shown.Count, shown.Item5, said, button);
            });

            Assert.AreEqual(StartupFailureKind.ManuscriptLibrary, kind);
            Assert.IsFalse(previous, "Use the Previous Save was offered although the previous save cannot be read.");
            Assert.IsTrue(restore, "Restore From Backup... was not offered.");
            Assert.AreEqual(0, cards, "A library that could not be read shows no manuscript.");
            StorageFixture.AssertSame(before, atPanel, "The failed load and the panel changed the library before any choice.");

            BackupInspection asked = questions.Asked ?? throw new AssertFailedException("The restore was not confirmed.");
            Assert.AreEqual(3, asked.ManuscriptCount, "The backup confirmed is not the newest one.");
            Assert.IsNotNull(asked.CreatedUtc, "The confirmation has no date for the backup.");
            StringAssert.StartsWith(asked.DescribeOrigin(), "Created: ");
            Assert.IsFalse(asked.DescribeOrigin().Contains("not recorded", StringComparison.Ordinal), "The confirmation names no date or version: " + asked.DescribeOrigin());

            string kept = Directory.GetFiles(Path.Combine(folder.DataFolder, "backups"), "PaperRoute_PreRestore_*.zip").Single();
            StringAssert.StartsWith(status, "PaperRoute restored 3 manuscripts from the backup and kept your library files from before the restore at ");
            StringAssert.Contains(status, kept, "The panel does not say where the damaged library was kept.");
            CollectionAssert.AreEqual(damaged, EntryBytes(kept, "manuscripts.json"), "The damaged file is not kept, byte for byte, in the ZIP from before the restore.");
            Assert.AreEqual("Open PaperRoute", closeText);
            Assert.AreEqual("replacement", relauncher.Calls.Single().Call, "The restart was not asked for exactly once.");
            Assert.AreEqual(1, shutdowns);
        }
        finally
        {
            opened.Dispose();
        }

        // Read back from disk by a new session, as the restarted copy reads it.
        using DiskLibrarySession again = folder.Open(folder.Ready());
        Assert.IsTrue(again.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
        Assert.IsNull(again.LoadFailure, "The restored library does not load.");
        CollectionAssert.AreEquivalent(
            OwnLibraryFolder.Titles.Append(ThirdTitle).ToArray(),
            again.Manuscripts.Select(manuscript => manuscript.Title).ToArray(),
            "The library on disk is not the newest backup's.");
    }

    // damaged-with-good-previous-save: the repository opens the previous
    // save itself, so no panel shows; the library has its manuscripts, and
    // the damaged file is kept, byte for byte, under the name 1.0.x gives it,
    // data\recovery\manuscripts_corrupt_<date>.json. A notice that stays says
    // so, as 1.0.x's box "Previous Save Opened" (Form1.vb:1319-1370): the last
    // save's changes are missing. Its Dismiss takes it away.
    [TestMethod]
    public void ADamagedFileWithAGoodPreviousSaveOpensWithNoPanelAndIsKeptAside()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        byte[] damaged = CutInHalf(folder.LibraryFile);
        // Opened here, off the interface thread: the storage step's wait would hold the thread its end comes back on.
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            (bool panel, string[] titles, string[] notices, string[] afterAResult, string[] dismissed) = Headless.Run(() =>
            {
                DiskLibrarySession session = opened;
                (MainWindow window, ShellViewModel shell) = Show(session);
                Task load = shell.LoadCommand.ExecuteAsync(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => load.IsCompleted, Limit), "The load did not end.");
                Dispatcher.UIThread.RunJobs();
                string[] said = NoticesOf(shell);
                shell.NoticeStrip.Notice("The result of something done next.");
                string[] stays = NoticesOf(shell);
                shell.NoticeStrip.StandingNotices.SingleOrDefault()?.Actions.Single().Command.Execute(null);
                var result = (window.RecoveryPanel is not null || shell.RecoveryPanel is not null, session.Manuscripts.Select(manuscript => manuscript.Title).ToArray(), said, stays, NoticesOf(shell));
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return result;
            });

            Assert.IsFalse(panel, "A library whose previous save opened showed the panel.");
            CollectionAssert.AreEquivalent(OwnLibraryFolder.Titles, titles);
            string kept = Directory.GetFiles(Path.Combine(folder.DataFolder, "recovery"), "manuscripts_corrupt_*.json").Single();
            Assert.HasCount(1, notices, "Nothing that stays says that the previous save was opened.");
            StringAssert.StartsWith(notices[0], "PaperRoute could not read the manuscript data file, so it opened the previous save instead");
            StringAssert.Contains(notices[0], "Changes made in that last save are not in it. 2 manuscripts were loaded from the previous save.");
            StringAssert.Contains(notices[0], kept, "The notice does not say where the damaged file was kept.");
            CollectionAssert.AreEqual(notices, afterAResult, "The next result took the notice away.");
            Assert.IsEmpty(dismissed, "Dismiss did not take the notice away.");
            CollectionAssert.AreEqual(damaged, File.ReadAllBytes(kept), "The damaged file was not kept byte for byte.");
            CollectionAssert.AreEqual(
                File.ReadAllBytes(Path.Combine(folder.DataFolder, "manuscripts.bak")),
                File.ReadAllBytes(folder.LibraryFile),
                "The library file is not the previous save.");
        }
        finally
        {
            opened.Dispose();
        }
    }

    // The same for the people, affiliations and journals (Form1.vb:1470-1500),
    // read at the start and again as a page opens: a damaged authors.json
    // whose previous save opened is said in a notice, with the kept file.
    [TestMethod]
    [DataRow(true, DisplayName = "at the start")]
    [DataRow(false, DisplayName = "as a page opens")]
    public void ADamagedAuthorFileWithAGoodPreviousSaveIsSaidInANotice(bool atTheStart)
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        var authors = new AuthorLibraryRepository(folder.DataFolder);
        authors.Save(new AuthorLibraryData());
        authors.Save(new AuthorLibraryData());
        if (atTheStart)
        {
            CutInHalf(folder.AuthorsFile);
        }

        // Opened here, off the interface thread: the storage step's wait would hold the thread its end comes back on.
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            (bool panel, string[] before, string[] notices) = Headless.Run(() =>
            {
                (MainWindow window, ShellViewModel shell) = Show(opened);
                Task load = shell.LoadCommand.ExecuteAsync(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => load.IsCompleted, Limit), "The load did not end.");
                Dispatcher.UIThread.RunJobs();
                string[] loaded = NoticesOf(shell);
                if (!atTheStart)
                {
                    CutInHalf(folder.AuthorsFile);
                    _ = opened.ReadAuthorLibrary();
                    Assert.IsTrue(BoardWindow.WaitFor(() => NoticesOf(shell).Length > 0, Limit), "The read said nothing.");
                }

                var result = (window.RecoveryPanel is not null, loaded, NoticesOf(shell));
                window.Close();
                Dispatcher.UIThread.RunJobs();
                return result;
            });

            Assert.IsFalse(panel, "An author file whose previous save opened showed the panel.");
            Assert.HasCount(atTheStart ? 1 : 0, before, "What the load said.");
            string kept = Directory.GetFiles(Path.Combine(folder.DataFolder, "recovery")).Single();
            Assert.HasCount(1, notices, "Nothing that stays says that the previous save was opened.");
            StringAssert.StartsWith(notices[0], "PaperRoute could not read the author library, so it opened the previous save instead");
            StringAssert.Contains(notices[0], kept, "The notice does not say where the damaged file was kept.");
        }
        finally
        {
            opened.Dispose();
        }
    }

    // A restore that fails says so and changes nothing: a file that is no
    // backup is refused when it is read, and a backup the person does not
    // confirm is not restored. The panel stays, unrecovered, and Close then
    // closes the window with the library as it was.
    [TestMethod]
    [DataRow(true, DisplayName = "a file that is no backup")]
    [DataRow(false, DisplayName = "a backup not confirmed")]
    public void ARestoreThatFailsSaysSoAndChangesNothing(bool notABackup)
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string zip = Path.Combine(folder.Root, "chosen-backups", "PaperRoute_Backup.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        if (notABackup)
        {
            File.WriteAllText(zip, "This is not a backup.");
        }
        else
        {
            Backup(folder, zip);
        }

        CutInHalf(folder.LibraryFile);
        CutInHalf(Path.Combine(folder.DataFolder, "manuscripts.bak"));
        SortedDictionary<string, string> before = folder.Hashes();
        var questions = new RecordingStartupQuestions { Backup = zip, Confirms = false };
        var relauncher = new FakeRelauncher();
        // Opened here, off the interface thread: the storage step's wait would hold the thread its end comes back on.
        DiskLibrarySession opened = folder.Open(folder.Ready());
        try
        {
            (string status, bool recovered, bool stays, string closeText, bool closed) = Headless.Run(() =>
            {
                DiskLibrarySession session = opened;
                (MainWindow window, ShellViewModel shell) = Show(session, given =>
                {
                    given.LoadRecovery = () => RecoveryOver(folder);
                    given.RecoveryQuestions = questions;
                    given.RestoreRestart = new RestoreRestart(new HandOver(relauncher), [], () => { });
                });
                Task load = shell.LoadCommand.ExecuteAsync(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => load.IsCompleted && window.RecoveryPanel is not null, Limit), "The failed load showed no panel.");
                StartupFailureViewModel model = shell.RecoveryPanel!;
                Click(Part<Button>(window, "RestoreFromBackup"));
                Assert.IsTrue(BoardWindow.WaitFor(() => !model.IsWorking && model.CanRecover, Limit), "The restore did not end.");
                Dispatcher.UIThread.RunJobs();
                var result = (model.Status, model.Recovered, window.RecoveryPanel is not null, AutomationProperties.GetName(Part<Button>(window, "CloseButton")) ?? string.Empty);
                Click(Part<Button>(window, "CloseButton"));
                return (result.Status, result.Recovered, result.Item3, result.Item4, BoardWindow.WaitFor(() => !window.IsVisible, Limit));
            });

            if (notABackup)
            {
                StringAssert.StartsWith(status, StartupFailureViewModel.BackupNotValidated, "The panel does not say that the backup could not be read.");
                Assert.IsNull(questions.Asked, "A file that is no backup was offered for confirmation.");
            }
            else
            {
                Assert.AreEqual(string.Empty, status, "A restore the person did not confirm says nothing was done by doing nothing.");
                Assert.IsNotNull(questions.Asked, "The backup was not offered for confirmation.");
            }

            Assert.IsFalse(recovered);
            Assert.IsTrue(stays, "The panel went although nothing was put right.");
            Assert.AreEqual("Close", closeText);
            Assert.IsTrue(closed, "Close did not close the window.");
            Assert.IsEmpty(relauncher.Calls, "PaperRoute restarted although nothing was put right.");
            StorageFixture.AssertSame(before, folder.Hashes(), "A restore that failed changed the library.");
        }
        finally
        {
            opened.Dispose();
        }
    }

    // A snapshot may not be written to (LibraryWrites): its unreadable
    // library shows the panel, never an empty Board, with neither offer and
    // the reason, and no recovery is made; the folder it was copied from and
    // the copy stay as they were, and Close closes the window.
    [TestMethod]
    public void ASnapshotThatCannotBeReadOffersNoRestoreAndSaysWhy()
    {
        string root = Path.Combine(Path.GetTempPath(), "PaperRoute-RecoveryPanel-" + Guid.NewGuid().ToString("N"));
        string source = Path.Combine(root, "Lab library");
        string sessionRoot = Path.Combine(root, "session");
        Directory.CreateDirectory(root);
        try
        {
            LargeLibraryFixture.WriteExample(source);
            string sourceData = Path.Combine(source, ReadOnlySnapshot.DataFolderName);
            CutInHalf(Path.Combine(sourceData, "manuscripts.json"));
            File.Delete(Path.Combine(sourceData, "manuscripts.bak"));
            SortedDictionary<string, string> sourceBefore = StorageFixture.HashesOf(source);
            SnapshotCopy copy = ReadOnlySnapshot.Copy(source, Path.Combine(sessionRoot, "current-data"), sessionRoot);
            SortedDictionary<string, string> copyBefore = StorageFixture.HashesOf(copy.DestinationFolder);
            int made = 0;

            using var session = new DiskLibrarySession(copy, Path.Combine(sessionRoot, "managed-library"), LargeLibraryFixture.Today);
            (bool readOnly, StartupFailureKind kind, bool previous, bool restore, string why, string[] offers, bool closed) = Headless.Run(() =>
            {
                (MainWindow window, ShellViewModel shell) = Show(session, given =>
                {
                    given.LoadRecovery = () =>
                    {
                        made++;
                        return RecoveryOverNothing();
                    };
                    given.RecoveryQuestions = new RecordingStartupQuestions();
                });
                Task load = shell.LoadCommand.ExecuteAsync(null);
                Assert.IsTrue(BoardWindow.WaitFor(() => load.IsCompleted && window.RecoveryPanel is not null, Limit), "A snapshot that could not be read showed no panel.");
                StartupFailureViewModel model = shell.RecoveryPanel!;
                string[] shown = [.. new[] { "UsePreviousSave", "RestoreFromBackup" }.Where(name => Part<Button>(window, name).IsEffectivelyVisible)];
                var result = (session.IsReadOnly, model.Failure.Kind, model.OffersPreviousSave, model.OffersRestore, Part<TextBlock>(window, "WhyNot").Text ?? string.Empty, shown);
                Click(Part<Button>(window, "CloseButton"));
                return (result.IsReadOnly, result.Kind, result.OffersPreviousSave, result.OffersRestore, result.Item5, result.shown, BoardWindow.WaitFor(() => !window.IsVisible, Limit));
            });

            Assert.IsTrue(readOnly, "A snapshot is read-only.");
            Assert.AreEqual(StartupFailureKind.ManuscriptLibrary, kind);
            Assert.IsFalse(previous || restore, "A recovery was offered over a snapshot.");
            Assert.IsEmpty(offers, "Offers can be seen: " + string.Join(", ", offers));
            Assert.AreEqual(ShellViewModel.NothingRestoredHere + " " + LibraryWrites.ReadOnlyLine, why);
            Assert.AreEqual(0, made, "A recovery was made over a snapshot.");
            Assert.IsTrue(closed, "Close did not close the window.");
            StorageFixture.AssertSame(sourceBefore, StorageFixture.HashesOf(source), "The folder the snapshot was copied from changed.");
            StorageFixture.AssertSame(copyBefore, StorageFixture.HashesOf(copy.DestinationFolder), "The snapshot's copy changed.");
        }
        finally
        {
            try
            {
                Directory.Delete(root, recursive: true);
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
    }

    private static string[] NoticesOf(ShellViewModel shell) => [.. shell.NoticeStrip.StandingNotices.Select(notice => notice.Text)];

    // The panel's recovery over the folder's own library: the core's
    // service, as the app's StartupRecovery wraps it, on named folders.
    private static IStartupRecovery RecoveryOver(OwnLibraryFolder folder) => new StartupRecovery(
        new StartupRecoveryService(new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot), folder.ManagedLibraryRoot, folder.SchemaFilePath));

    // Never reached: a snapshot makes no recovery.
    private static IStartupRecovery RecoveryOverNothing() => new FakeStartupRecovery();

    // A backup of the folder's library, written by the session's own Backup.
    private static void Backup(OwnLibraryFolder folder, string zip)
    {
        using DiskLibrarySession session = folder.Open(folder.Ready());
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
        ArchiveOutcome<string> outcome = session.BackupAsync(zip, CancellationToken.None).GetAwaiter().GetResult();
        Assert.AreEqual(ArchiveOutcomeKind.Done, outcome.Kind, outcome.Message);
    }

    private static void AddManuscript(OwnLibraryFolder folder, string title)
    {
        var repository = new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot);
        List<Manuscript> library = repository.Load();
        library.Add(new Manuscript { Title = title });
        repository.Save(library);
        repository.Save(library);
    }

    // Cuts the file in half, as a write that was interrupted leaves it;
    // returns what is left.
    private static byte[] CutInHalf(string file)
    {
        byte[] whole = File.ReadAllBytes(file);
        byte[] half = whole[..(whole.Length / 2)];
        File.WriteAllBytes(file, half);
        return half;
    }

    private static byte[] EntryBytes(string zip, string name)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);
        ZipArchiveEntry entry = archive.Entries.Single(candidate => candidate.Name == name);
        using Stream stream = entry.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }
}
