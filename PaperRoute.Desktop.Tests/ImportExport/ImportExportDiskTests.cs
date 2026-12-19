using System.IO.Compression;
using System.Security.Cryptography;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.ImportExport;

// Backup and Restore through the session (#434, build 19): the core's
// portable backup and restore over a library in this test's own folder in
// the temporary folder, read back through DiskLibrarySession, as the page
// runs them. The clock and the ids are fixed, so a round trip gives the same
// bytes on every system; the managed folder's path, the one thing a restore
// rewrites, is the same folder before and after.
[TestClass]
public sealed class ImportExportDiskTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialBackup-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void DeleteRoot()
    {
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

    // A backup writes one ZIP at the chosen path in the test root, with
    // today's parts, and changes nothing in the library it read; it runs as
    // library work (IsWorking, StateChanged).
    [TestMethod]
    public async Task ABackupWritesTheZipIntoTheTestRoot()
    {
        LargeLibraryFixture.Create(_root, 4);
        using DiskLibrarySession session = Open(_root, LibraryKind.Example);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        Dictionary<string, string> before = Hashes(_root);
        var states = new List<bool>();
        session.StateChanged += (_, _) => states.Add(session.IsWorking);

        string zip = Path.Combine(_root, "out", "PaperRoute_Backup_2026-10-16_140509.zip");
        Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
        ArchiveOutcome<string> outcome = await session.BackupAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, outcome.Kind, outcome.Message);
        Assert.AreEqual(Path.GetFullPath(zip), outcome.Value);
        CollectionAssert.AreEqual(new[] { true, false }, states, "The backup did not run as library work.");
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            string[] names = [.. archive.Entries.Select(entry => entry.FullName.Replace('\\', '/'))];
            foreach (string part in new[] { "manuscripts.json", "authors.json", "library.xlsx", "backup-info.txt", "backup.json" })
            {
                CollectionAssert.Contains(names, part, $"The backup holds no {part}.");
            }

            Assert.IsTrue(names.Any(name => name.StartsWith("files/", StringComparison.Ordinal)), "The backup holds no managed file.");
        }

        Dictionary<string, string> after = Hashes(_root);
        after.Remove("out/" + Path.GetFileName(zip));
        CollectionAssert.AreEquivalent(before.ToList(), after.ToList(), "The backup changed the library it read.");
        Assert.AreEqual(Path.GetFullPath(zip), Directory.GetFiles(Path.Combine(_root, "out")).Single(), "Something besides the ZIP was left beside it.");
    }

    // The round trip: a library backed up, then replaced on disk by another,
    // then restored from the backup through the session, is the same library
    // byte for byte (its files and its managed folder), under a fixed clock
    // and fixed ids. An emergency ZIP of the library replaced is kept.
    [TestMethod]
    public async Task ARestoreRoundTripGivesBackTheSameBytes()
    {
        using var clock = new FixedClock(new DateTimeOffset(2026, 10, 16, 14, 5, 9, TimeSpan.Zero));
        Func<Guid> ids = PlatformServices.NewId;
        int next = 0;
        PlatformServices.NewId = () => new Guid(Interlocked.Increment(ref next), 0, 0, new byte[8]);
        try
        {
            LargeLibraryFixture.Create(_root, 5);
            Dictionary<string, string> original = LibraryHashes(_root);
            string zip = Path.Combine(_root, "out", "round-trip.zip");
            Directory.CreateDirectory(Path.GetDirectoryName(zip)!);
            using (DiskLibrarySession first = Open(_root, LibraryKind.Example))
            {
                Assert.IsTrue(await first.LoadAsync(CancellationToken.None));
                Assert.AreEqual(ArchiveOutcomeKind.Done, (await first.BackupAsync(zip, CancellationToken.None)).Kind);
            }

            // Another library in the same folders: fewer manuscripts, other files.
            Directory.Delete(Path.Combine(_root, "library"), recursive: true);
            LargeLibraryFixture.Create(_root, 2);
            Assert.AreNotEqual(string.Join(";", original), string.Join(";", LibraryHashes(_root)), "The second library is the first.");

            using DiskLibrarySession second = Open(_root, LibraryKind.Example);
            Assert.IsTrue(await second.LoadAsync(CancellationToken.None));
            ArchiveOutcome<BackupInspection> read = await second.InspectBackupAsync(zip, CancellationToken.None);
            Assert.AreEqual(5, read.Value?.ManuscriptCount, read.Message);
            ArchiveOutcome<RestoreResult> restored = await second.RestoreAsync(zip, CancellationToken.None);

            Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
            Assert.AreEqual(5, restored.Value!.ManuscriptCount);
            Assert.IsTrue(File.Exists(restored.Value.EmergencyBackupPath), "No emergency ZIP of the library replaced.");
            Dictionary<string, string> back = LibraryHashes(_root);
            CollectionAssert.AreEquivalent(original.ToList(), back.ToList(),
                "The restored library differs from the one backed up:" + Environment.NewLine +
                string.Join(Environment.NewLine, original.Keys.Union(back.Keys).Where(key => original.GetValueOrDefault(key) != back.GetValueOrDefault(key))));

            // The library in memory is the replaced one: nothing more is written.
            Assert.AreEqual(SaveOutcome.Refused, await second.SaveAsync(CancellationToken.None));
            Assert.AreEqual(ArchiveOutcomeKind.Refused, (await second.BackupAsync(Path.Combine(_root, "out", "after.zip"), CancellationToken.None)).Kind);
            Assert.AreEqual(ArchiveOutcomeKind.Refused, (await second.RestoreAsync(zip, CancellationToken.None)).Kind);
        }
        finally
        {
            PlatformServices.NewId = ids;
        }
    }

    // #413: a restore on a system with no Documents folder, where the
    // managed folder's parent does not exist yet: the restore makes it and
    // puts the managed files there.
    [TestMethod]
    public async Task ARestoreMakesAMissingDocumentsFolder()
    {
        string source = Path.Combine(_root, "source");
        LargeLibraryFixture.Create(source, 3);
        string zip = Path.Combine(_root, "backup.zip");
        using (DiskLibrarySession from = Open(source, LibraryKind.Example))
        {
            Assert.IsTrue(await from.LoadAsync(CancellationToken.None));
            Assert.AreEqual(ArchiveOutcomeKind.Done, (await from.BackupAsync(zip, CancellationToken.None)).Kind);
        }

        string target = Path.Combine(_root, "home");
        string documents = Path.Combine(target, "Documents");
        string managed = Path.Combine(documents, "PaperRoute Library");
        Directory.CreateDirectory(Path.Combine(target, "data"));
        Assert.IsFalse(Directory.Exists(documents));
        using var session = new DiskLibrarySession(Path.Combine(target, "data"), managed, Path.Combine(target, "settings"), LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "An empty library did not load.");

        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        Assert.AreEqual(3, restored.Value!.ManuscriptCount);
        Assert.IsTrue(Directory.Exists(managed), "The managed folder was not made under the missing Documents folder.");
        Assert.AreEqual(
            Directory.GetFiles(Path.Combine(source, "library"), "*", SearchOption.AllDirectories).Length,
            Directory.GetFiles(managed, "*", SearchOption.AllDirectories).Length,
            "The managed files were not all restored.");
        Assert.IsTrue(File.Exists(Path.Combine(target, "data", "manuscripts.json")));
    }

    // A person's own library is saved (since 1.1.0-preview.1 lifted its
    // guard), backed up and restored, as 1.0.x and the start-up recovery
    // window restore it (it was restored while its saves were refused until
    // the Preview; a snapshot's restore is refused, below).
    [TestMethod]
    public async Task AnOwnLibraryIsSavedBackedUpAndRestored()
    {
        string source = Path.Combine(_root, "source");
        LargeLibraryFixture.Create(source, 2);
        string zip = Path.Combine(_root, "backup.zip");
        using (DiskLibrarySession from = Open(source, LibraryKind.Example))
        {
            Assert.IsTrue(await from.LoadAsync(CancellationToken.None));
            Assert.AreEqual(ArchiveOutcomeKind.Done, (await from.BackupAsync(zip, CancellationToken.None)).Kind);
        }

        string own = Path.Combine(_root, "own");
        LargeLibraryFixture.Create(own, 4);
        using var session = new DiskLibrarySession(Path.Combine(own, "data"), Path.Combine(own, "library"), own, LibraryKind.Own, LargeLibraryFixture.Today, prepare: null, snapshot: null);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        Assert.IsTrue(!session.IsReadOnly && session.CanRestore);
        SaveOutcome saved = await session.SaveAsync(CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, "The own library did not save: " + saved.Message);
        ArchiveOutcome<string> copy = await session.BackupAsync(Path.Combine(_root, "own-before.zip"), CancellationToken.None);
        Assert.AreEqual(ArchiveOutcomeKind.Done, copy.Kind, "The own library was not backed up: " + copy.Message);

        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        Assert.AreEqual(2, restored.Value!.ManuscriptCount);
        StringAssert.StartsWith(restored.Value.EmergencyBackupPath, Path.Combine(own, "data", "backups"));
        StringAssert.Contains(Path.GetFileName(restored.Value.EmergencyBackupPath), "PaperRoute_PreRestore_");
    }

    // A snapshot never changes: the session itself refuses a restore of a
    // good backup, raises nothing, and no file changes, in the copy or the
    // folder copied (the page's Restore is off there too, ImportExportModelTests).
    [TestMethod]
    public async Task ASnapshotRefusesARestoreAndChangesNoFile()
    {
        string source = Path.Combine(_root, "Lab library");
        LargeLibraryFixture.WriteExample(source);
        string zip = Path.Combine(_root, "backup.zip");
        using (DiskLibrarySession from = Open(source, LibraryKind.Example))
        {
            Assert.IsTrue(await from.LoadAsync(CancellationToken.None));
            Assert.AreEqual(ArchiveOutcomeKind.Done, (await from.BackupAsync(zip, CancellationToken.None)).Kind);
        }

        string sessionFolder = Path.Combine(_root, "session");
        SnapshotCopy copy = ReadOnlySnapshot.Copy(source, Path.Combine(sessionFolder, "current-data"), sessionFolder);
        using var snapshot = new DiskLibrarySession(copy, Path.Combine(sessionFolder, "managed-library"), LargeLibraryFixture.Today);
        Assert.IsTrue(await snapshot.LoadAsync(CancellationToken.None));
        Dictionary<string, string> before = Hashes(_root);
        int events = 0;
        snapshot.StateChanged += (_, _) => events++;
        snapshot.LibraryChanged += (_, _) => events++;

        ArchiveOutcome<RestoreResult> restored = await snapshot.RestoreAsync(zip, CancellationToken.None);

        Assert.IsFalse(snapshot.CanRestore, "A snapshot may be restored over.");
        Assert.AreEqual(ArchiveOutcomeKind.Refused, restored.Kind, restored.Message);
        Assert.AreEqual(0, events, "A refused restore raised an event.");
        CollectionAssert.AreEquivalent(before.ToList(), Hashes(_root).ToList(), "A snapshot's refused restore changed a file.");
    }

    // Before a load has read the library, nothing runs; a backup that cannot
    // be read fails with the core's reason and changes nothing.
    [TestMethod]
    public async Task ArchiveWorkIsRefusedBeforeALoadAndABadBackupFails()
    {
        LargeLibraryFixture.Create(_root, 2);
        using DiskLibrarySession session = Open(_root, LibraryKind.Example);
        string zip = Path.Combine(_root, "not-a-backup.zip");
        Assert.AreEqual(ArchiveOutcomeKind.Refused, (await session.BackupAsync(Path.Combine(_root, "early.zip"), CancellationToken.None)).Kind);
        Assert.AreEqual(ArchiveOutcomeKind.Refused, (await session.InspectBackupAsync(zip, CancellationToken.None)).Kind);
        Assert.AreEqual(ArchiveOutcomeKind.Refused, (await session.RestoreAsync(zip, CancellationToken.None)).Kind);
        Assert.IsFalse(File.Exists(Path.Combine(_root, "early.zip")));

        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        Dictionary<string, string> before = Hashes(_root);
        await File.WriteAllTextAsync(zip, "not a ZIP");
        ArchiveOutcome<BackupInspection> read = await session.InspectBackupAsync(zip, CancellationToken.None);
        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Failed, read.Kind);
        Assert.IsFalse(string.IsNullOrWhiteSpace(read.Message));
        Assert.AreEqual(ArchiveOutcomeKind.Failed, restored.Kind);
        Assert.IsFalse(restored.Explained, "A restore refused before the swap was reported as one undone during it.");
        Dictionary<string, string> after = Hashes(_root);
        after.Remove("not-a-backup.zip");
        CollectionAssert.AreEquivalent(before.ToList(), after.ToList(), "A failed restore changed the library.");
    }

    private static DiskLibrarySession Open(string root, LibraryKind kind) =>
        new(Path.Combine(root, "data"), Path.Combine(root, "library"), Path.Combine(root, "settings"), kind, LargeLibraryFixture.Today);

    // The library's files and its managed folder, by path from the root with
    // "/" between parts, and their SHA-256: the data folder's library files
    // (the safety copies and the backups folder, which a save and a restore
    // add, left out) and every managed file.
    private static Dictionary<string, string> LibraryHashes(string root)
    {
        var hashes = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (string name in new[] { "manuscripts.json", "authors.json", "citations.json" })
        {
            string path = Path.Combine(root, "data", name);
            if (File.Exists(path))
            {
                hashes["data/" + name] = Hash(path);
            }
        }

        string managed = Path.Combine(root, "library");
        foreach (string path in Directory.GetFiles(managed, "*", SearchOption.AllDirectories))
        {
            hashes["library/" + Path.GetRelativePath(managed, path).Replace('\\', '/')] = Hash(path);
        }

        return hashes;
    }

    // Every file under the root, by path from it with "/", and its SHA-256.
    private static Dictionary<string, string> Hashes(string root) =>
        Directory.GetFiles(root, "*", SearchOption.AllDirectories)
            .ToDictionary(path => Path.GetRelativePath(root, path).Replace('\\', '/'), Hash, StringComparer.Ordinal);

    private static string Hash(string path) => Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path)));
}
