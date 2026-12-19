using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Journals;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Journals;

// The journal library's save (#431), SaveAuthorLibraryAsync, on the trial's
// session over the example written to this test's own temporary folder: an
// edit on the Journals page saved and read back from the disk, the people
// kept; refused, writing nothing, on a snapshot and while other library
// work runs; a failure that keeps the session's library as it was.
[TestClass]
public sealed class JournalsSessionTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialJournals-" + Guid.NewGuid().ToString("N"));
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

    // The round trip: a journal edited and one added on the page, saved
    // through the session, read back from authors.json by a fresh session;
    // the example's people (This is me among them) are kept.
    [TestMethod]
    public void AJournalSavedOnThePageIsOnTheDiskWithThePeopleKept()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root, LibraryKind.Example);
        int people = session.AuthorLibrary!.Authors.Count;
        Assert.IsGreaterThan(0, people);
        var harness = new JournalsHarness(session);

        harness.Select("Fictional Assessment Quarterly");
        harness.Page.Editor.Publisher = "Fictional Society Press";
        harness.Page.Editor.HomepageUrl = "https://assessment.example";
        harness.Save();
        harness.Page.AddCommand.Execute(null);
        harness.Page.Editor.Name = "Fictional Methods Letters";
        harness.Page.Editor.IsFavorite = true;
        harness.Save();

        Assert.AreEqual(2, harness.Notices.Notices.Count(line => line.StartsWith("Saved locally - ", StringComparison.Ordinal)));
        Assert.AreEqual("★ Fictional Methods Letters", harness.Names[0]);
        Assert.IsFalse(session.SaveFailed);

        using DiskLibrarySession again = Open(root, LibraryKind.Example);
        AuthorLibraryData read = again.AuthorLibrary!;
        JournalRecord edited = read.Journals.Single(journal => journal.Name == "Fictional Assessment Quarterly");
        Assert.AreEqual("Fictional Society Press", edited.Publisher);
        Assert.AreEqual("https://assessment.example", edited.HomepageUrl);
        Assert.IsTrue(read.Journals.Single(journal => journal.Name == "Fictional Methods Letters").IsFavorite);
        Assert.HasCount(5, read.Journals);
        Assert.HasCount(people, read.Authors, "The people are kept.");
        Assert.IsTrue(read.Authors.Any(author => author.IsMe), "This is me is kept.");
        Assert.AreEqual(session.Manuscripts.Count, again.Manuscripts.Count);
    }

    // A delete on the page, confirmed, is gone from the disk too.
    [TestMethod]
    public void AJournalDeletedOnThePageIsGoneFromTheDisk()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root, LibraryKind.Example);
        Assert.IsTrue(session.AuthorLibrary!.Journals.All(journal => JournalRules.IsInUse(session.Manuscripts, journal.Id)), "The example uses each of its journals.");
        var harness = new JournalsHarness(session);
        harness.Notices.Answer = 0;
        harness.Page.AddCommand.Execute(null);
        harness.Page.Editor.Name = "Fictional Unused Review";
        harness.Save();
        Guid added = harness.Page.SelectedRow!.Id;

        harness.Delete();

        using DiskLibrarySession again = Open(root, LibraryKind.Example);
        Assert.IsFalse(again.AuthorLibrary!.Journals.Any(journal => journal.Id == added));
        Assert.HasCount(4, again.AuthorLibrary.Journals);
        Assert.HasCount(1, harness.Notices.Asked);
    }

    // A snapshot cannot be saved: the save is refused, says nothing, and the
    // file is left byte for byte.
    [TestMethod]
    public void ASnapshotRefusesTheJournalLibrarysSave()
    {
        string source = WriteExample();
        string sessionRoot = Path.Combine(_root, "session");
        Directory.CreateDirectory(sessionRoot);
        SnapshotCopy copy = ReadOnlySnapshot.Copy(source, Path.Combine(sessionRoot, "current-data"), sessionRoot);
        using var session = new DiskLibrarySession(copy, Path.Combine(sessionRoot, "managed-library"), LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult());
        string before = Contents(_root);
        var notices = new JournalNotices();

        session.AuthorLibrary!.Journals[0].Name = "Changed in memory";
        SaveOutcome outcome = LibrarySaveReport.SaveAuthorLibraryAndReportAsync(session, notices, CancellationToken.None).GetAwaiter().GetResult();

        Assert.AreEqual(SaveOutcomeKind.Refused, outcome.Kind);
        Assert.IsEmpty(notices.Notices);
        Assert.AreEqual(before, Contents(_root), "Nothing on the disk changed.");
    }

    // While another piece of library work runs, the save is refused at once
    // and writes nothing; once it ends, the save goes through.
    [TestMethod]
    public void TheSaveIsRefusedWhileOtherLibraryWorkRuns()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root, LibraryKind.Example);
        session.AuthorLibrary!.Journals[0].Notes = "First";
        Task<SaveOutcome> first;
        using (var hold = new LibrarySaveTests.HeldWork(session))
        {
            first = session.SaveAuthorLibraryAsync(CancellationToken.None);
            hold.WaitUntilHeld();
            Assert.IsTrue(session.IsWorking);

            SaveOutcome second = session.SaveAuthorLibraryAsync(CancellationToken.None).GetAwaiter().GetResult();
            Assert.AreEqual(SaveOutcomeKind.Refused, second.Kind);
            hold.Release();
        }

        Assert.AreEqual(SaveOutcomeKind.Saved, first.GetAwaiter().GetResult().Kind);
        Assert.IsFalse(session.IsWorking);
        using DiskLibrarySession again = Open(root, LibraryKind.Example);
        Assert.AreEqual("First", again.AuthorLibrary!.Journals[0].Notes);
    }

    // A write that fails: Failed with its message, the session's library as
    // it was, and SaveFailed (the manuscripts' flag) left alone.
    [TestMethod]
    public void AFailedWriteKeepsTheSessionsLibrary()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root, LibraryKind.Example);
        AuthorLibraryData held = session.AuthorLibrary!;
        Directory.CreateDirectory(Path.Combine(root, "data", "authors.json.tmp"));
        int changes = 0;
        session.LibraryChanged += (_, _) => changes++;

        SaveOutcome outcome = session.SaveAuthorLibraryAsync(CancellationToken.None).GetAwaiter().GetResult();

        Assert.AreEqual(SaveOutcomeKind.Failed, outcome.Kind);
        Assert.IsFalse(string.IsNullOrWhiteSpace(outcome.Message));
        Assert.AreSame(held, session.AuthorLibrary);
        Assert.IsFalse(session.SaveFailed);
        Assert.IsFalse(session.IsWorking);
        Assert.AreEqual(1, changes, "The work's end is raised as every write's is.");
    }

    // Once saved, the session holds the library as written: a copy, not the
    // records the page changed.
    [TestMethod]
    public void ASavedLibraryIsTheCopyWritten()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root, LibraryKind.Example);
        AuthorLibraryData held = session.AuthorLibrary!;
        held.Journals[0].Publisher = "  Spaced Press  ";

        SaveOutcome outcome = session.SaveAuthorLibraryAsync(CancellationToken.None).GetAwaiter().GetResult();

        Assert.AreEqual(SaveOutcomeKind.Saved, outcome.Kind);
        Assert.AreNotSame(held, session.AuthorLibrary);
        Assert.AreEqual(held.Journals[0].Id, session.AuthorLibrary!.Journals[0].Id);
        Assert.HasCount(held.Authors.Count, session.AuthorLibrary.Authors);
    }

    // The two writers of the author file keep each other's records: a person
    // a manuscript page's save added with "This is me" (the delta, which
    // clears the mark on everyone else) is kept by a journal saved on the
    // page after it, and a manuscript page's save after that keeps the
    // journal's change, as SaveKeepingJournals guards today.
    [TestMethod]
    public void TheJournalSaveAndTheManuscriptPagesSaveKeepEachOthersRecords()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root, LibraryKind.Example);
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        var me = new AuthorRecord { GivenName = "Morgan", FamilyName = "Self", IsMe = true };
        var first = new PaperRoute.ViewModels.ManuscriptPage.LibraryChanges();
        first.Authors.Add(me);
        Assert.AreEqual(
            PaperRoute.ViewModels.ManuscriptPage.ManuscriptSaveOutcome.Saved,
            session.SaveManuscriptAsync(Cloned(paper), first, CancellationToken.None).GetAwaiter().GetResult().Outcome);

        var harness = new JournalsHarness(session);
        harness.Select("Fictional Assessment Quarterly");
        harness.Page.Editor.Notes = "Kept by the page's save.";
        harness.Save();
        Assert.IsFalse(harness.Page.Editor.IsEdited, "The journal's save did not go through.");

        var affiliation = new AffiliationRecord { Institution = "Fictional Institute" };
        var second = new PaperRoute.ViewModels.ManuscriptPage.LibraryChanges();
        second.Affiliations.Add(affiliation);
        Assert.AreEqual(
            PaperRoute.ViewModels.ManuscriptPage.ManuscriptSaveOutcome.Saved,
            session.SaveManuscriptAsync(Cloned(paper), second, CancellationToken.None).GetAwaiter().GetResult().Outcome);

        using DiskLibrarySession again = Open(root, LibraryKind.Example);
        AuthorLibraryData read = again.AuthorLibrary!;
        Assert.AreEqual(me.Id, read.Authors.Single(author => author.IsMe).Id, "This is me was not kept by the journal's save.");
        Assert.AreEqual("Kept by the page's save.", read.Journals.Single(journal => journal.Name == "Fictional Assessment Quarterly").Notes);
        Assert.IsTrue(read.Affiliations.Any(record => record.Id == affiliation.Id));
    }

    private static Manuscript Cloned(Manuscript manuscript) =>
        System.Text.Json.JsonSerializer.Deserialize<Manuscript>(System.Text.Json.JsonSerializer.Serialize(manuscript))
        ?? throw new AssertFailedException("The manuscript could not be copied.");

    private string WriteExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        return root;
    }

    // Every file under a folder, by path, with its bytes' hash.
    private static string Contents(string folder) => string.Join("\n",
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Order(StringComparer.Ordinal)
            .Select(file => file + " " + Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(File.ReadAllBytes(file)))));

    private static DiskLibrarySession Open(string root, LibraryKind kind)
    {
        var session = new DiskLibrarySession(
            Path.Combine(root, "data"),
            Path.Combine(root, "library"),
            root,
            kind,
            LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The example loaded.");
        Assert.IsNotNull(session.AuthorLibrary);
        return session;
    }
}
