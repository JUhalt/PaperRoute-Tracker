using System.IO.Compression;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using ManuscriptPipeline;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Fixtures.Recovery;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup.OwnLibrary;

namespace PaperRoute.Desktop.Tests.Startup.OwnLibrary;

// The one backup before this version's first save to a person's own library
// (1.1.0-preview.1, PREVIEW1): made by the session before the first write of
// the library's files, with the Backup command's service, into 1.0.x's
// backups folder in the library's data folder, named so a person can tell it
// apart; recorded per library and per version in the app's own state (the
// data root, beside settings.json), never in the library; once per version.
// A backup that cannot be made refuses the write, says why in one sentence,
// changes nothing, and the next save tries again. Every library here is an
// OwnLibraryFolder in the temporary folder: no default root is resolved.
[TestClass]
public sealed class FirstSaveBackupTests : StorageCheckedTests
{
    private const string Preview1 = "1.1.0-preview.1";
    private const string Preview2 = "1.1.0-preview.2";

    // Before the first write, the library as it was; once, whatever writes
    // follow; and the backup opens with the core's restore inspection.
    [TestMethod]
    public async Task TheFirstSaveBacksUpTheLibraryAsItWasOnceAndTheBackupOpens()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string backups = Path.Combine(folder.DataFolder, FirstSaveBackup.BackupsFolderName);
        Assert.IsFalse(Directory.Exists(backups), "The library had a backups folder before its first save.");
        string kept = OwnLibraryFolder.Titles[0];
        using (DiskLibrarySession unread = folder.Open(folder.Ready()))
        {
            Assert.AreEqual(AboutVersion(), unread.AppVersion, "A session's version is not the one About shows.");
        }

        string zip;
        using (DiskLibrarySession session = Open(folder, Preview1))
        {
            session.Manuscripts.Single(manuscript => manuscript.Title == kept).Title = "Changed after the backup";
            SaveOutcome saved = await session.SaveAsync(CancellationToken.None);
            Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, saved.Message);

            zip = Directory.GetFiles(backups).Single();
            StringAssert.StartsWith(Path.GetFileName(zip), "Before PaperRoute " + Preview1 + " ");
            StringAssert.EndsWith(zip, ".zip");
            string inside = Entry(zip, "manuscripts.json");
            StringAssert.Contains(inside, kept, "The backup does not hold the library as it was.");
            Assert.IsFalse(inside.Contains("Changed after the backup", StringComparison.Ordinal), "The backup was made after the write.");
            StringAssert.Contains(File.ReadAllText(folder.LibraryFile), "Changed after the backup", "The save did not reach the library file.");

            // Every later write of this session, of each kind, makes none.
            session.Manuscripts[0].Title = "Changed again";
            Assert.AreEqual(SaveOutcomeKind.Saved, (await session.SaveAsync(CancellationToken.None)).Kind);
            Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await PageSave(session, "Saved by the page")).Outcome);
            Assert.AreEqual(SaveOutcomeKind.Saved, (await session.SaveAuthorLibraryAsync(CancellationToken.None)).Kind);
            Assert.AreEqual(ManuscriptSaveOutcome.Saved, (await session.DeleteManuscriptAsync(session.Manuscripts[1].Id, CancellationToken.None)).Outcome);
            CollectionAssert.AreEqual(new[] { zip }, Directory.GetFiles(backups), "A later write made another backup.");

            ArchiveOutcome<BackupInspection> inspected = await session.InspectBackupAsync(zip, CancellationToken.None);
            Assert.AreEqual(ArchiveOutcomeKind.Done, inspected.Kind, inspected.Message);
            Assert.AreEqual(OwnLibraryFolder.Titles.Length, inspected.Value!.ManuscriptCount, "The backup does not hold the library's manuscripts.");
        }

        // The record: the app's own state, in the data root, not the library.
        Assert.IsFalse(File.Exists(Path.Combine(folder.DataFolder, FirstSaveBackup.RecordFileName)), "The record is inside the library.");
        FirstSaveEntry entry = Record(folder).Single();
        Assert.AreEqual((Path.GetFullPath(folder.DataFolder), Preview1, zip), (entry.Library, entry.Version, entry.Backup));

        // A later session of the same version makes none.
        using (DiskLibrarySession again = Open(folder, Preview1))
        {
            again.Manuscripts[0].Title = "Saved by a later session";
            Assert.AreEqual(SaveOutcomeKind.Saved, (await again.SaveAsync(CancellationToken.None)).Kind);
        }

        CollectionAssert.AreEqual(new[] { zip }, Directory.GetFiles(backups), "A later session of the same version made another backup.");
        Assert.AreEqual(OwnLibraryGuard.SchemaOf1_0, JsonDocument.Parse(folder.SchemaText()).RootElement.GetProperty("SchemaVersion").GetInt32(), "The storage marker moved.");
    }

    // A new version makes a new backup, once, beside the first, and records it.
    [TestMethod]
    public async Task ANewVersionMakesANewBackup()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string backups = Path.Combine(folder.DataFolder, FirstSaveBackup.BackupsFolderName);
        foreach ((string version, string title) in new[] { (Preview1, "By the first Preview"), (Preview2, "By the second Preview"), (Preview2, "By the second Preview again") })
        {
            using DiskLibrarySession session = Open(folder, version);
            session.Manuscripts[0].Title = title;
            SaveOutcome saved = await session.SaveAsync(CancellationToken.None);
            Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, saved.Message);
        }

        string[] made = [.. Directory.GetFiles(backups).Select(path => Path.GetFileName(path)).Order(StringComparer.Ordinal)];
        Assert.HasCount(2, made, string.Join(", ", made));
        StringAssert.StartsWith(made[0], "Before PaperRoute " + Preview1 + " ");
        StringAssert.StartsWith(made[1], "Before PaperRoute " + Preview2 + " ");
        StringAssert.Contains(Entry(Path.Combine(backups, made[1]), "manuscripts.json"), "By the first Preview", "The second version's backup is not the library as the first left it.");
        CollectionAssert.AreEquivalent(new[] { Preview1, Preview2 }, Record(folder).Select(entry => entry.Version).ToArray());
    }

    // A backup that cannot be made (here a file stands where the backups
    // folder goes) refuses the write: the library save and the page save
    // fail with one sentence naming why and saying nothing was changed, and
    // every file is the same by hash. The next save tries again and goes
    // through once the backup can be made.
    [TestMethod]
    public async Task AFailedBackupRefusesTheWriteChangesNothingAndTheNextSaveRetries()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        using DiskLibrarySession session = Open(folder, Preview1);
        string blocker = Path.Combine(folder.DataFolder, FirstSaveBackup.BackupsFolderName);
        File.WriteAllText(blocker, "a file where the backups folder goes");
        SortedDictionary<string, string> before = folder.Hashes();
        session.Manuscripts[0].Title = "Never written";

        SaveOutcome failed = await session.SaveAsync(CancellationToken.None);
        ManuscriptSaveResult page = await PageSave(session, "Never written by the page");

        const string Said = "PaperRoute could not save your data: the backup PaperRoute makes once before this version's first save could not be written"
            + " because the backups folder in your library's data folder could not be written, so nothing in your library was changed.";
        Assert.AreEqual(SaveOutcomeKind.Failed, failed.Kind);
        Assert.AreEqual(Said, LibrarySaveReport.CouldNotSave(failed.Message));
        Assert.IsTrue(session.SaveFailed, "A refused save does not stand as failed.");
        Assert.AreEqual(ManuscriptSaveOutcome.Failed, page.Outcome);
        Assert.AreEqual(Said, LibrarySaveReport.CouldNotSave(page.Message));
        StorageFixture.AssertSame(before, folder.Hashes(), "A write went on without its backup.");

        File.Delete(blocker);
        SaveOutcome retried = await session.SaveAsync(CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Saved, retried.Kind, retried.Message);
        Assert.HasCount(1, Directory.GetFiles(blocker), "The retry made no backup.");
        StringAssert.Contains(File.ReadAllText(folder.LibraryFile), "Never written", "The retried save did not reach the library file.");
    }

    // A library 1.0.x's Author Library or Journals window saved before any
    // manuscript holds authors.json and no manuscripts.json, which the core's
    // backup needs. Its first Journals save keeps a plain copy of its files
    // first, with the author file byte for byte, recorded as the backup is;
    // once, whatever follows.
    [TestMethod]
    public async Task AJournalsSaveToALibraryWithNoManuscriptsKeepsAPlainCopyFirst()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.AuthorsOnly();
        byte[] original = File.ReadAllBytes(folder.AuthorsFile);
        using DiskLibrarySession session = Open(folder, Preview1);
        Assert.IsFalse(File.Exists(folder.LibraryFile), "The library has a manuscripts.json.");

        session.AuthorLibrary!.Journals.Add(new JournalRecord { Name = "Journal of Later Changes" });
        SaveOutcome saved = await session.SaveAuthorLibraryAsync(CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, saved.Message);

        AssertPlainCopyFirst(folder, original, "Journal of Later Changes");
        Assert.AreEqual(SaveOutcomeKind.Saved, (await session.SaveAuthorLibraryAsync(CancellationToken.None)).Kind);
        Assert.HasCount(1, Directory.GetFiles(Backups(folder)), "A later write made another copy.");
    }

    // The same library's first page save that adds a person (the author
    // file is written first) keeps the plain copy first too.
    [TestMethod]
    public async Task APageSaveAddingAPersonToALibraryWithNoManuscriptsKeepsAPlainCopyFirst()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.AuthorsOnly();
        byte[] original = File.ReadAllBytes(folder.AuthorsFile);
        using DiskLibrarySession session = Open(folder, Preview1);
        Assert.IsFalse(File.Exists(folder.LibraryFile), "The library has a manuscripts.json.");

        var delta = new LibraryChanges();
        delta.Authors.Add(new AuthorRecord { GivenName = "Robin", FamilyName = "Newcomer" });
        ManuscriptSaveResult saved = await session.SaveManuscriptAsync(new Manuscript { Title = "The first manuscript" }, delta, CancellationToken.None);
        Assert.AreEqual(ManuscriptSaveOutcome.Saved, saved.Outcome, saved.Message);

        AssertPlainCopyFirst(folder, original, "Newcomer");
        StringAssert.Contains(File.ReadAllText(folder.LibraryFile), "The first manuscript", "The page save did not reach the library file.");
    }

    // A stored file the library names, removed by hand: the core's backup
    // cannot prove itself without it, so the first save keeps a partial copy
    // of the files that are there, recorded as partial, and goes through. A
    // backups folder that cannot be written still refuses the save first.
    [TestMethod]
    public async Task AMissingStoredFileKeepsAPartialCopyAndTheSaveGoesThrough()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithStoredVersion();
        File.Delete(folder.StoredVersionFile);
        byte[] library = File.ReadAllBytes(folder.LibraryFile);
        byte[] authors = File.ReadAllBytes(folder.AuthorsFile);
        using DiskLibrarySession session = Open(folder, Preview1);
        string blocker = Backups(folder);
        File.WriteAllText(blocker, "a file where the backups folder goes");
        SortedDictionary<string, string> before = folder.Hashes();
        session.Manuscripts[1].Title = "Saved after the partial copy";

        SaveOutcome refused = await session.SaveAsync(CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Failed, refused.Kind, "A save went on when its copy could not be written.");
        StorageFixture.AssertSame(before, folder.Hashes(), "A write went on without its copy.");

        File.Delete(blocker);
        SaveOutcome saved = await session.SaveAsync(CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, saved.Message);
        StringAssert.Contains(File.ReadAllText(folder.LibraryFile), "Saved after the partial copy", "The save did not reach the library file.");

        string zip = Directory.GetFiles(Backups(folder)).Single();
        StringAssert.StartsWith(Path.GetFileName(zip), "Before PaperRoute " + Preview1 + " ");
        CollectionAssert.AreEqual(library, EntryBytes(zip, "manuscripts.json"), "The copy does not hold the library file as it was.");
        CollectionAssert.AreEqual(authors, EntryBytes(zip, "authors.json"), "The copy does not hold the author file as it was.");
        StringAssert.Contains(Entry(zip, FirstSaveBackup.AboutFileName), "was missing", "The copy does not say it is partial.");
        Assert.AreEqual(FirstSaveBackup.PartialCopy, Record(folder).Single().Copy, "The record does not say the copy is partial.");
    }

    // A library 1.0.x left with a record marked as stored that has no file in
    // its own folder (#582), a letter whose file was cleared or a version that
    // names another record's file: the first save keeps a partial copy, goes
    // through and puts the record right, and Backup Library... then makes a
    // backup that opens. Nothing is written before that save.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public async Task ALibraryWithAStoredRecordOutOfPlaceIsPutRightByItsFirstSaveAndBacksUp(bool cleared)
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithStoredVersion();
        List<Manuscript> library = new ManuscriptRepository(folder.DataFolder, folder.ManagedLibraryRoot).Load();
        Manuscript other = library.Single(manuscript => manuscript.Title == OwnLibraryFolder.Titles[1]);
        if (cleared)
        {
            var submission = new JournalSubmission { JournalName = "Journal of Coastal Notes", SubmittedDate = new DateTime(2026, 6, 1) };
            submission.Correspondence.Add(new CorrespondenceItem { Title = "A cleared letter", ItemDate = new DateTime(2026, 7, 1), IsManagedCopy = true });
            other.Submissions.Add(submission);
        }
        else
        {
            other.Versions.Add(new ManuscriptVersion { Label = "From another manuscript", IsManagedCopy = true, LocalFilePath = folder.StoredVersionFile });
        }

        // The library file as 1.0.x wrote it: no repository of this version
        // saves the state any more.
        var options = new JsonSerializerOptions { WriteIndented = true, IgnoreReadOnlyProperties = true };
        options.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
        File.WriteAllText(folder.LibraryFile, JsonSerializer.Serialize(library, options));

        using DiskLibrarySession session = Open(folder, Preview1);
        SortedDictionary<string, string> before = folder.Hashes();
        string zip = Path.Combine(folder.Root, "library-backup.zip");
        Assert.AreEqual(ArchiveOutcomeKind.Failed, (await session.BackupAsync(zip, CancellationToken.None)).Kind, "The state no longer stops a backup: this test shows nothing.");
        StorageFixture.AssertSame(before, folder.Hashes(), "A refused backup wrote to the library.");

        SaveOutcome saved = await session.SaveAsync(CancellationToken.None);

        Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, saved.Message);
        Assert.AreEqual(string.Empty, saved.Warning);
        Assert.AreEqual(FirstSaveBackup.PartialCopy, Record(folder).Single().Copy);
        ArchiveOutcome<string> backup = await session.BackupAsync(zip, CancellationToken.None);
        Assert.AreEqual(ArchiveOutcomeKind.Done, backup.Kind, backup.Message);
        ArchiveOutcome<BackupInspection> inspected = await session.InspectBackupAsync(zip, CancellationToken.None);
        Assert.AreEqual(cleared ? 1 : 2, inspected.Value!.ManagedFileCount);

        Manuscript right = session.Manuscripts.Single(manuscript => manuscript.Id == other.Id);
        if (cleared)
        {
            Assert.IsFalse(right.Submissions.Single().Correspondence.Single().IsManagedCopy, "A letter with no file is still marked as stored.");
        }
        else
        {
            ManuscriptVersion copied = right.Versions.Single();
            Assert.AreEqual(Path.Combine(folder.ManagedLibraryRoot, other.Id.ToString("N"), "versions", copied.Id.ToString("N")), Path.GetDirectoryName(copied.LocalFilePath));
            CollectionAssert.AreEqual(File.ReadAllBytes(folder.StoredVersionFile), File.ReadAllBytes(copied.LocalFilePath), "The copy is not the file it was made from.");
        }
    }

    // Whatever the first write of a session is, the backup comes first: a
    // page save that adds a person (the author file is written first), a
    // Journals save, a delete. Each in a library of its own, whose backup
    // holds the library file and the author file as they were.
    [TestMethod]
    public async Task EachKindOfFirstWriteLeavesTheBackupFirst()
    {
        (string Kind, Func<DiskLibrarySession, Task<string>> Write, Func<OwnLibraryFolder, bool> Written)[] firstWrites =
        [
            ("a page save that adds a person",
                async session => (await PageSave(session, "Saved with a new person", Person("Newcomer"))).Message,
                folder => File.ReadAllText(folder.AuthorsFile).Contains("Newcomer", StringComparison.Ordinal)
                    && File.ReadAllText(folder.LibraryFile).Contains("Saved with a new person", StringComparison.Ordinal)),
            ("a Journals save",
                async session =>
                {
                    session.AuthorLibrary!.Journals.Add(new JournalRecord { Name = "Journal of Later Changes" });
                    SaveOutcome saved = await session.SaveAuthorLibraryAsync(CancellationToken.None);
                    return saved.Kind == SaveOutcomeKind.Saved ? string.Empty : "not saved: " + saved.Message;
                },
                folder => File.ReadAllText(folder.AuthorsFile).Contains("Journal of Later Changes", StringComparison.Ordinal)),
            ("a delete",
                async session => (await session.DeleteManuscriptAsync(session.Manuscripts.Single(manuscript => manuscript.Title == OwnLibraryFolder.Titles[1]).Id, CancellationToken.None)).Message,
                folder => !File.ReadAllText(folder.LibraryFile).Contains(OwnLibraryFolder.Titles[1], StringComparison.Ordinal)),
        ];

        foreach ((string kind, Func<DiskLibrarySession, Task<string>> write, Func<OwnLibraryFolder, bool> written) in firstWrites)
        {
            using OwnLibraryFolder folder = OwnLibraryFolder.WithStoredVersion();
            byte[] library = File.ReadAllBytes(folder.LibraryFile);
            byte[] authors = File.ReadAllBytes(folder.AuthorsFile);
            using DiskLibrarySession session = Open(folder, Preview1);

            string failure = await write(session);
            Assert.IsTrue(written(folder), $"{kind} did not reach the library: {failure}");
            string zip = Directory.GetFiles(Backups(folder)).Single();
            CollectionAssert.AreEqual(library, EntryBytes(zip, "manuscripts.json"), $"The backup before {kind} does not hold the library file as it was.");
            CollectionAssert.AreEqual(authors, EntryBytes(zip, "authors.json"), $"The backup before {kind} does not hold the author file as it was.");
            Assert.IsNull(Record(folder).Single().Copy, $"The backup before {kind} is not the core's backup.");
        }
    }

    // A backup that cannot be made refuses the writes of the author file
    // too, a page save that adds a person and a Journals save, and leaves
    // the author file, and every other file, the same by hash.
    [TestMethod]
    public async Task AFailedBackupRefusesTheAuthorWritesAndLeavesTheAuthorFileUnchanged()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithStoredVersion();
        using DiskLibrarySession session = Open(folder, Preview1);
        File.WriteAllText(Backups(folder), "a file where the backups folder goes");
        string authors = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(folder.AuthorsFile)));
        SortedDictionary<string, string> before = folder.Hashes();

        ManuscriptSaveResult page = await PageSave(session, "Never written by the page", Person("Never Written"));
        session.AuthorLibrary!.Journals.Add(new JournalRecord { Name = "Journal Never Written" });
        SaveOutcome journals = await session.SaveAuthorLibraryAsync(CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Failed, page.Outcome);
        StringAssert.Contains(page.Message, "could not be written because the backups folder");
        Assert.AreEqual(SaveOutcomeKind.Failed, journals.Kind);
        StringAssert.Contains(journals.Message, "could not be written because the backups folder");
        Assert.AreEqual(authors, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(folder.AuthorsFile))), "The author file changed without its backup.");
        StorageFixture.AssertSame(before, folder.Hashes(), "A write went on without its backup.");
    }

    // The backup of a library with a stored version holds the library file,
    // the author file, the saved citations and the stored file itself.
    [TestMethod]
    public async Task TheBackupHoldsTheRecordFilesAndTheStoredFiles()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithStoredVersion();
        byte[] library = File.ReadAllBytes(folder.LibraryFile);
        byte[] authors = File.ReadAllBytes(folder.AuthorsFile);
        byte[] stored = File.ReadAllBytes(folder.StoredVersionFile);
        using DiskLibrarySession session = Open(folder, Preview1);
        session.Manuscripts[0].Title = "Changed after the backup";
        SaveOutcome saved = await session.SaveAsync(CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Saved, saved.Kind, saved.Message);

        string zip = Directory.GetFiles(Backups(folder)).Single();
        CollectionAssert.AreEqual(library, EntryBytes(zip, "manuscripts.json"), "The backup does not hold the library file as it was.");
        CollectionAssert.AreEqual(authors, EntryBytes(zip, "authors.json"), "The backup does not hold the author file.");
        StringAssert.Contains(Entry(zip, CitationStore.FileName), "0000-0002-1825-0097", "The backup does not hold the saved citations.");
        CollectionAssert.AreEqual(stored, EntryBytes(zip, StoredEntry(folder)), "The backup does not hold the stored file.");
    }

    // The backup, restored with the core's restore into a fresh temporary
    // folder, gives every record file and the stored file back byte for
    // byte; the library file names the stored file at its new place, as
    // Restore writes it for the computer it restores on, and nothing else in
    // it changes.
    [TestMethod]
    public async Task RestoringTheBackupGivesEveryRecordFileBack()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithStoredVersion();
        Dictionary<string, byte[]> records = FirstSaveBackup.RecordFiles.ToDictionary(name => name, name => File.ReadAllBytes(Path.Combine(folder.DataFolder, name)));
        byte[] stored = File.ReadAllBytes(folder.StoredVersionFile);
        string storedEntry = StoredEntry(folder);
        using DiskLibrarySession session = Open(folder, Preview1);
        session.Manuscripts[0].Title = "Changed after the backup";
        Assert.AreEqual(SaveOutcomeKind.Saved, (await session.SaveAsync(CancellationToken.None)).Kind);
        string zip = Directory.GetFiles(Backups(folder)).Single();

        string fresh = Path.Combine(Path.GetTempPath(), "PaperRoute-FirstSaveRestore-" + Guid.NewGuid().ToString("N"));
        try
        {
            string data = Path.Combine(fresh, "data");
            string managed = Path.Combine(fresh, "PaperRoute Library");
            new PortableRestoreService(managed).RestoreBackup(zip, [], new ManuscriptRepository(data, managed));

            string library = Encoding.UTF8.GetString(records["manuscripts.json"]).Replace(Json(folder.ManagedLibraryRoot), Json(managed), StringComparison.Ordinal);
            CollectionAssert.AreEqual(Encoding.UTF8.GetBytes(library), File.ReadAllBytes(Path.Combine(data, "manuscripts.json")), "The library file did not come back.");
            foreach (string name in FirstSaveBackup.RecordFiles.Where(name => name != "manuscripts.json"))
            {
                CollectionAssert.AreEqual(records[name], File.ReadAllBytes(Path.Combine(data, name)), $"{name} did not come back byte for byte.");
            }

            CollectionAssert.AreEqual(stored, File.ReadAllBytes(Path.Combine(managed, storedEntry["files/".Length..])), "The stored file did not come back.");
        }
        finally
        {
            try
            {
                Directory.Delete(fresh, recursive: true);
            }
            catch (IOException)
            {
                // Left for the system's temporary-file clean-up.
            }
        }
    }

    // A typed RESTORE over a library with people and journals but no
    // manuscripts.json, whose emergency ZIP the core skips: the session
    // keeps a plain copy first, in the same backups folder, under a name a
    // person tells apart, holding every storage file as it was byte for
    // byte (the author file and the saved citations among them), and the
    // result names it. It does not stand as this version's first-save
    // backup.
    [TestMethod]
    public async Task ARestoreOverALibraryWithNoManuscriptsKeepsAPlainCopyFirst()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.AuthorsOnly();
        new CitationStore(folder.DataFolder).Save(new CitationSnapshot { Orcid = "0000-0002-1825-0097", Source = "Example" });
        string zip = BackupOfAnotherLibrary(folder);
        Dictionary<string, byte[]> original = FirstSaveBackup.StorageFiles
            .Where(name => File.Exists(Path.Combine(folder.DataFolder, name)))
            .ToDictionary(name => name, name => File.ReadAllBytes(Path.Combine(folder.DataFolder, name)));
        CollectionAssert.IsSubsetOf(new[] { "authors.json", CitationStore.FileName }, original.Keys.ToArray(), "The library does not hold its people and citations.");
        using DiskLibrarySession session = Open(folder, Preview1);
        Assert.IsFalse(File.Exists(folder.LibraryFile), "The library has a manuscripts.json.");

        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        Assert.IsTrue(File.Exists(folder.LibraryFile), "The restore did not reach the library.");
        CollectionAssert.AreNotEqual(original["authors.json"], File.ReadAllBytes(folder.AuthorsFile), "The restore did not replace the author file.");
        string copy = Directory.GetFiles(Backups(folder)).Single();
        StringAssert.StartsWith(Path.GetFileName(copy), "Before Restore ");
        StringAssert.EndsWith(copy, ".zip");
        Assert.AreEqual(copy, restored.Value!.EmergencyBackupPath, "The result does not name the copy.");
        foreach ((string name, byte[] bytes) in original)
        {
            CollectionAssert.AreEqual(bytes, EntryBytes(copy, name), $"The copy does not hold {name} as it was.");
        }

        StringAssert.Contains(Entry(copy, FirstSaveBackup.AboutFileName), "before a restore replaced it", "The copy does not say what it is.");
        Assert.IsEmpty(Record(folder), "The copy before the restore stands as this version's first-save backup.");
    }

    // A copy that cannot be kept (a file stands where the backups folder
    // goes) refuses the restore: one sentence says why and that nothing was
    // changed, and every file is the same by hash. Once the copy can be
    // kept, the restore goes through.
    [TestMethod]
    public async Task ARestoreWhoseCopyCannotBeKeptChangesNothing()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.AuthorsOnly();
        string zip = BackupOfAnotherLibrary(folder);
        using DiskLibrarySession session = Open(folder, Preview1);
        string blocker = Backups(folder);
        File.WriteAllText(blocker, "a file where the backups folder goes");
        SortedDictionary<string, string> before = folder.Hashes();

        ArchiveOutcome<RestoreResult> refused = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Failed, refused.Kind, "A restore went on when its copy could not be kept.");
        Assert.IsTrue(refused.Explained, "The page would add its own words to the sentence.");
        Assert.AreEqual(
            "PaperRoute did not restore the backup: the copy of your library it keeps before a restore could not be written"
            + " because the backups folder in your library's data folder could not be written, so nothing in your library was changed.",
            refused.Message);
        StorageFixture.AssertSame(before, folder.Hashes(), "A restore went on without its copy.");

        File.Delete(blocker);
        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);
        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        StringAssert.StartsWith(Path.GetFileName(Directory.GetFiles(blocker).Single()), "Before Restore ");
    }

    // A data folder with no record file while the managed library still holds
    // a stored file (a data folder lost or reset): the core skips its
    // emergency ZIP and the restore replaces the managed library, so the
    // session keeps its plain copy first, holding the stored file byte for
    // byte under "files", and the result names it.
    [TestMethod]
    public async Task ARestoreOverStoredFilesAloneKeepsAPlainCopyFirst()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.StoredFilesOnly();
        byte[] stored = File.ReadAllBytes(folder.StoredVersionFile);
        string zip = BackupOfAnotherLibrary(folder);
        using DiskLibrarySession session = Open(folder, Preview1);
        Assert.IsFalse(FirstSaveBackup.HoldsRecords(folder.DataFolder), "The data folder holds a record file.");

        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        Assert.IsFalse(File.Exists(folder.StoredVersionFile), "The restore did not replace the managed library.");
        string copy = Directory.GetFiles(Backups(folder)).Single();
        StringAssert.StartsWith(Path.GetFileName(copy), "Before Restore ");
        Assert.AreEqual(copy, restored.Value!.EmergencyBackupPath, "The result does not name the copy.");
        CollectionAssert.AreEqual(stored, EntryBytes(copy, StoredEntry(folder)), "The copy does not hold the stored file as it was.");
        StringAssert.Contains(Entry(copy, FirstSaveBackup.AboutFileName), "files in the PaperRoute Library folder", "The copy does not say what it holds.");
    }

    // A data folder that holds only the previous save of the saved citations
    // (citations.bak, which the open does not repair and a restore with
    // citations overwrites): the session keeps its plain copy first, holding
    // that file byte for byte.
    [TestMethod]
    public async Task ARestoreOverAPreviousSaveAloneKeepsAPlainCopyFirst()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        folder.Ready();
        string previous = Path.Combine(folder.DataFolder, "citations.bak");
        File.WriteAllText(previous, "{\"Orcid\":\"0000-0002-1825-0097\",\"Source\":\"An earlier save\"}");
        byte[] original = File.ReadAllBytes(previous);
        string zip = BackupOfAnotherLibrary(folder);
        using DiskLibrarySession session = Open(folder, Preview1);
        Assert.IsFalse(FirstSaveBackup.HoldsRecords(folder.DataFolder), "The data folder holds a record file.");

        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        string copy = Directory.GetFiles(Backups(folder)).Single();
        StringAssert.StartsWith(Path.GetFileName(copy), "Before Restore ");
        Assert.AreEqual(copy, restored.Value!.EmergencyBackupPath, "The result does not name the copy.");
        CollectionAssert.AreEqual(original, EntryBytes(copy, "citations.bak"), "The copy does not hold the previous save as it was.");
    }

    // A library with nothing in it (the storage marker alone, no stored
    // file) has nothing a restore replaces: no copy.
    [TestMethod]
    public async Task ARestoreOverAnEmptyLibraryKeepsNoCopy()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.Empty();
        string zip = BackupOfAnotherLibrary(folder);
        using DiskLibrarySession session = Open(folder, Preview1);

        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        Assert.IsTrue(File.Exists(folder.LibraryFile), "The restore did not reach the library.");
        Assert.IsFalse(
            Directory.Exists(Backups(folder)) && Directory.GetFiles(Backups(folder)).Length > 0,
            "A restore over an empty library kept a copy of nothing.");
        Assert.IsTrue(string.IsNullOrEmpty(restored.Value!.EmergencyBackupPath), "The result names a copy.");
    }

    // A restore that fails during the swap after the copy was kept (a folder
    // stands where manuscripts.json goes, so the swap's last step fails and
    // the core puts the library back): the core's own account, which names
    // no ZIP of its own here, also says where the copy is, shown as it
    // stands; the stored file is back in its place.
    [TestMethod]
    public async Task ARestoreThatFailsAfterTheCopyNamesTheCopy()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.StoredFilesOnly();
        byte[] stored = File.ReadAllBytes(folder.StoredVersionFile);
        string zip = BackupOfAnotherLibrary(folder);
        using DiskLibrarySession session = Open(folder, Preview1);
        Directory.CreateDirectory(folder.LibraryFile);

        ArchiveOutcome<RestoreResult> failed = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Failed, failed.Kind, "The restore went through.");
        Assert.IsTrue(failed.Explained, "The page would add its own words to the account.");
        StringAssert.StartsWith(failed.Message, "PaperRoute could not restore the backup.");
        StringAssert.Contains(failed.Message, "Your library was put back as it was.");
        string copy = Directory.GetFiles(Backups(folder)).Single();
        StringAssert.StartsWith(Path.GetFileName(copy), "Before Restore ");
        StringAssert.EndsWith(failed.Message, "A copy of your library from just before the restore is at:" + Environment.NewLine + copy);
        CollectionAssert.AreEqual(stored, EntryBytes(copy, StoredEntry(folder)), "The copy does not hold the stored file as it was.");
        CollectionAssert.AreEqual(stored, File.ReadAllBytes(folder.StoredVersionFile), "The stored file is not back in its place.");
    }

    // A save to a library whose data folder holds no record file makes no
    // backup, and needs none: it leaves the stored files and a previous
    // save it finds as they were, by hash.
    [TestMethod]
    public async Task ASaveOverStoredFilesAloneLeavesThemAsTheyWere()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.StoredFilesOnly();
        string previous = Path.Combine(folder.DataFolder, "citations.bak");
        File.WriteAllText(previous, "{\"Orcid\":\"0000-0002-1825-0097\",\"Source\":\"An earlier save\"}");
        string storedHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(folder.StoredVersionFile)));
        string previousHash = Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(previous)));
        using DiskLibrarySession session = Open(folder, Preview1);

        var delta = new LibraryChanges();
        delta.Authors.Add(new AuthorRecord { GivenName = "Robin", FamilyName = "Newcomer" });
        ManuscriptSaveResult saved = await session.SaveManuscriptAsync(new Manuscript { Title = "The first manuscript" }, delta, CancellationToken.None);

        Assert.AreEqual(ManuscriptSaveOutcome.Saved, saved.Outcome, saved.Message);
        StringAssert.Contains(File.ReadAllText(folder.LibraryFile), "The first manuscript", "The save did not reach the library file.");
        Assert.AreEqual(storedHash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(folder.StoredVersionFile))), "The save changed a stored file.");
        Assert.AreEqual(previousHash, Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(previous))), "The save changed a previous save.");
        Assert.IsFalse(Directory.Exists(Backups(folder)), "A save with nothing to keep made a backup.");
    }

    // A library with manuscripts.json keeps the core's emergency ZIP, as
    // before: the session adds no copy of its own.
    [TestMethod]
    public async Task ARestoreOverALibraryWithManuscriptsKeepsTheCoresEmergencyZip()
    {
        using OwnLibraryFolder folder = OwnLibraryFolder.WithLibrary();
        string zip = BackupOfAnotherLibrary(folder);
        using DiskLibrarySession session = Open(folder, Preview1);

        ArchiveOutcome<RestoreResult> restored = await session.RestoreAsync(zip, CancellationToken.None);

        Assert.AreEqual(ArchiveOutcomeKind.Done, restored.Kind, restored.Message);
        string emergency = Directory.GetFiles(Backups(folder)).Single();
        StringAssert.StartsWith(Path.GetFileName(emergency), "PaperRoute_PreRestore_");
        Assert.AreEqual(emergency, restored.Value!.EmergencyBackupPath, "The result does not name the core's emergency ZIP.");
        StringAssert.Contains(Entry(emergency, "manuscripts.json"), OwnLibraryFolder.Titles[0], "The emergency ZIP does not hold the library replaced.");
    }

    // The sentence names the reason a person can act on.
    [TestMethod]
    public void TheFailureSaysWhyInOneSentence()
    {
        IOException full = new("There is not enough space on the disk.", unchecked((int)0x80070070));
        Assert.AreEqual(
            "the backup PaperRoute makes once before this version's first save could not be written because the disk is full, so nothing in your library was changed.",
            FirstSaveBackup.FailureSentence(full));
        StringAssert.Contains(FirstSaveBackup.FailureSentence(new UnauthorizedAccessException()), "because PaperRoute may not write to the backups folder");
        StringAssert.Contains(FirstSaveBackup.FailureSentence(new IOException("in use", unchecked((int)0x80070020))), "because a file of your library is in use by another program");
        StringAssert.Contains(FirstSaveBackup.FailureSentence(new InvalidDataException()), "because the backup did not pass its own check");
        foreach (Exception failure in new Exception[] { full, new UnauthorizedAccessException(), new InvalidOperationException() })
        {
            string sentence = FirstSaveBackup.FailureSentence(failure);
            Assert.AreEqual(1, sentence.Count(character => character == '.'), sentence);
            StringAssert.EndsWith(sentence, ", so nothing in your library was changed.");
        }
    }

    // Only a person's own library gets it: the example's save makes none.
    [TestMethod]
    public async Task TheExampleMakesNoSuchBackup()
    {
        string root = Path.Combine(Path.GetTempPath(), "PaperRoute-FirstSaveExample-" + Guid.NewGuid().ToString("N"));
        try
        {
            LargeLibraryFixture.WriteExample(root);
            using var session = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, LargeLibraryFixture.Today);
            Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
            session.Manuscripts[0].Title = "Saved in the example";
            Assert.AreEqual(SaveOutcomeKind.Saved, (await session.SaveAsync(CancellationToken.None)).Kind);
            Assert.IsFalse(Directory.Exists(Path.Combine(root, "data", FirstSaveBackup.BackupsFolderName)), "The example made a backup.");
            Assert.IsFalse(File.Exists(Path.Combine(root, FirstSaveBackup.RecordFileName)), "The example made a record.");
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
        }
    }

    private static DiskLibrarySession Open(OwnLibraryFolder folder, string version)
    {
        DiskLibrarySession session = folder.Open(folder.Ready());
        session.AppVersion = version;
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The own library did not load.");
        return session;
    }

    // A backup of another library, made by the Backup command of an example
    // session in the folder's own root (in the temporary folder).
    private static string BackupOfAnotherLibrary(OwnLibraryFolder folder)
    {
        string source = Path.Combine(folder.Root, "another-library");
        LargeLibraryFixture.Create(source, 2);
        string zip = Path.Combine(folder.Root, "another-library.zip");
        using var session = new DiskLibrarySession(Path.Combine(source, "data"), Path.Combine(source, "library"), Path.Combine(source, "settings"), LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The other library did not load.");
        ArchiveOutcome<string> made = session.BackupAsync(zip, CancellationToken.None).GetAwaiter().GetResult();
        Assert.AreEqual(ArchiveOutcomeKind.Done, made.Kind, made.Message);
        return zip;
    }

    private static Task<ManuscriptSaveResult> PageSave(DiskLibrarySession session, string title, LibraryChanges? added = null)
    {
        var copy = new WorkingCopy();
        copy.Load(session.Manuscripts[0], session.ReadAuthorLibrary());
        copy.Edit(working => working.Title = title);
        SaveAttempt attempt = copy.BuildCandidate(CoreClock.Now);
        Assert.IsTrue(attempt.IsReady, $"The page would not save: {attempt.Refusal} {attempt.Requirement}");
        return session.SaveManuscriptAsync(attempt.Candidate!, added ?? copy.Delta, CancellationToken.None);
    }

    // A delta that adds one person, as the page's Authors section makes it.
    private static LibraryChanges Person(string familyName)
    {
        var added = new LibraryChanges();
        added.Authors.Add(new AuthorRecord { GivenName = "Robin", FamilyName = familyName });
        return added;
    }

    // The stored file's entry in a backup: under "files", as in the managed library.
    private static string StoredEntry(OwnLibraryFolder folder) =>
        "files/" + Path.GetRelativePath(folder.ManagedLibraryRoot, folder.StoredVersionFile).Replace(Path.DirectorySeparatorChar, '/');

    // A path as the library file writes it, inside a JSON string.
    private static string Json(string path) => JsonSerializer.Serialize(path)[1..^1];

    // The save reached the author file, after one plain copy that holds the
    // author file as it was and no manuscripts.json, recorded as a plain copy.
    private static void AssertPlainCopyFirst(OwnLibraryFolder folder, byte[] original, string written)
    {
        StringAssert.Contains(File.ReadAllText(folder.AuthorsFile), written, "The save did not reach the author file.");
        string zip = Directory.GetFiles(Backups(folder)).Single();
        StringAssert.StartsWith(Path.GetFileName(zip), "Before PaperRoute " + Preview1 + " ");
        CollectionAssert.AreEqual(original, EntryBytes(zip, "authors.json"), "The copy does not hold the author file as it was.");
        using (ZipArchive archive = ZipFile.OpenRead(zip))
        {
            Assert.IsNull(archive.GetEntry("manuscripts.json"), "The copy holds a library file the library did not have.");
            Assert.IsNotNull(archive.GetEntry(FirstSaveBackup.AboutFileName), "The copy does not say what it is.");
        }

        FirstSaveEntry entry = Record(folder).Single();
        Assert.AreEqual((Path.GetFullPath(folder.DataFolder), Preview1, zip, FirstSaveBackup.PlainCopy), (entry.Library, entry.Version, entry.Backup, entry.Copy));
    }

    private static string Backups(OwnLibraryFolder folder) => Path.Combine(folder.DataFolder, FirstSaveBackup.BackupsFolderName);

    private static byte[] EntryBytes(string zip, string name)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new AssertFailedException($"The backup holds no {name}.");
        using Stream stream = entry.Open();
        using var bytes = new MemoryStream();
        stream.CopyTo(bytes);
        return bytes.ToArray();
    }

    private static IReadOnlyList<FirstSaveEntry> Record(OwnLibraryFolder folder) => FirstSaveBackup.Read(folder.DataRoot);

    private static string AboutVersion() => PaperRoute.ViewModels.Settings.About.AboutSectionViewModel.ProgramVersion();

    private static string Entry(string zip, string name)
    {
        using ZipArchive archive = ZipFile.OpenRead(zip);
        ZipArchiveEntry entry = archive.GetEntry(name) ?? throw new AssertFailedException($"The backup holds no {name}.");
        using var reader = new StreamReader(entry.Open());
        return reader.ReadToEnd();
    }
}
