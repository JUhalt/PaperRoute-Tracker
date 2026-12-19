using System.IO.Compression;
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

    private static Task<ManuscriptSaveResult> PageSave(DiskLibrarySession session, string title)
    {
        var copy = new WorkingCopy();
        copy.Load(session.Manuscripts[0], session.ReadAuthorLibrary());
        copy.Edit(working => working.Title = title);
        SaveAttempt attempt = copy.BuildCandidate(CoreClock.Now);
        Assert.IsTrue(attempt.IsReady, $"The page would not save: {attempt.Refusal} {attempt.Requirement}");
        return session.SaveManuscriptAsync(attempt.Candidate!, copy.Delta, CancellationToken.None);
    }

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
