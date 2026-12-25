using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// The ORCID import's two saves on a library in this test's own folder in the
// temporary folder (#430, build 15, LIBORCID), when one of them cannot go
// through: what is on the disk then, read by a second session, and that what
// the door says is what is there (today's ApplyOrcidChanges,
// AuthorLibraryForm.vb:713-823). The whole flow with both saves good is in
// AuthorsOrcidViewTests.
[TestClass]
public sealed class AuthorImportDoorDiskTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialOrcidDoor-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.WriteExample(_root);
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

    // The author file cannot be written: the works are on the disk with the
    // copy kept before them, the author and the affiliations are as they
    // were in memory and on the disk, and the line says which is which. The
    // next Apply Selected saves the rest and adds no work twice.
    [TestMethod]
    public async Task WorksOnTheDiskWithoutTheRestAreSaidAndTheNextTrySavesTheRest()
    {
        using DiskLibrarySession session = Open();
        AuthorRecord author = session.AuthorLibrary!.Authors[1];
        (string?, DateTime?, string?) before = (author.Orcid, author.OrcidLastCheckedUtc, author.DisplayNameOverride);
        int places = session.AuthorLibrary.Affiliations.Count;
        int papers = session.Manuscripts.Count;
        string authorsFile = File.ReadAllText(DataFile("authors.json"));
        var door = new AuthorImportDoor(session, new DialogLog(new ScriptedDialogs()));
        var options = new OrcidApplyOptions { ApplyCreditName = true, AddAffiliations = true, ImportDatedWorksAsPublished = true, SelectedWorkPutCodes = [12, 13] };

        string blocker = DataFile("authors.json.tmp");
        Directory.CreateDirectory(blocker);
        StageOutcome outcome = await door.ApplyAsync(author.Id, FakeOrcid.Record(), options);

        Assert.AreEqual(StageOutcomeKind.Failed, outcome.Kind, outcome.Message);
        Assert.StartsWith("PaperRoute imported the selected works but could not save the other ORCID changes. Works imported as Idea manuscripts: 2. ", outcome.Message);
        Assert.Contains("Choose Apply Selected again to save them. Works already imported are skipped as duplicates.", outcome.Message);
        Assert.Contains(AuthorImportDoor.CopyIsIn + Path.Combine(_root, "data", "backups"), outcome.Message);
        AuthorRecord held = session.AuthorLibrary.Authors.Single(person => person.Id == author.Id);
        Assert.AreEqual(before, (held.Orcid, held.OrcidLastCheckedUtc, held.DisplayNameOverride), "The author kept in memory what was not saved.");
        Assert.HasCount(places, session.AuthorLibrary.Affiliations);
        Assert.HasCount(papers + 2, session.Manuscripts);
        Assert.IsFalse(session.IsWorking);
        Assert.AreEqual(authorsFile, File.ReadAllText(DataFile("authors.json")), "The author file changed.");

        Directory.Delete(blocker);
        using (DiskLibrarySession onDisk = Open())
        {
            Assert.HasCount(papers + 2, onDisk.Manuscripts, "The works said to be imported are not on the disk.");
            Assert.AreEqual(author.Id, onDisk.Manuscripts.Single(paper => paper.Title == "A Newer Article").Authors.Single().AuthorId);
        }

        outcome = await door.ApplyAsync(author.Id, FakeOrcid.Record(), options);
        Assert.AreEqual("ORCID changes applied. Affiliations added: 2. Works imported as Idea manuscripts: 0. Duplicate works skipped: 2.", outcome.Message);
        using DiskLibrarySession again = Open();
        AuthorRecord saved = again.AuthorLibrary!.Authors.Single(person => person.Id == author.Id);
        Assert.AreEqual((FakeOrcid.Id, "A. Q. Example"), (saved.Orcid, saved.DisplayNameOverride));
        Assert.HasCount(places + 2, again.AuthorLibrary.Affiliations);
        Assert.HasCount(papers + 2, again.Manuscripts, "A work was added twice, or left.");
    }

    // The library file cannot be written: nothing is changed, in memory or
    // on the disk, and the author file is not written after it.
    [TestMethod]
    public async Task WorksThatCannotBeWrittenLeaveTheDiskAsItWas()
    {
        using DiskLibrarySession session = Open();
        AuthorRecord author = session.AuthorLibrary!.Authors[1];
        (string?, DateTime?, string?) before = (author.Orcid, author.OrcidLastCheckedUtc, author.DisplayNameOverride);
        int papers = session.Manuscripts.Count;
        string library = File.ReadAllText(DataFile("manuscripts.json"));
        string authorsFile = File.ReadAllText(DataFile("authors.json"));
        Directory.CreateDirectory(DataFile("manuscripts.tmp"));

        StageOutcome outcome = await new AuthorImportDoor(session, new DialogLog(new ScriptedDialogs()))
            .ApplyAsync(author.Id, FakeOrcid.Record(), new OrcidApplyOptions { ApplyCreditName = true, SelectedWorkPutCodes = [13] });

        Assert.AreEqual(StageOutcomeKind.Failed, outcome.Kind, outcome.Message);
        Assert.StartsWith("PaperRoute could not save the selected ORCID changes. ", outcome.Message);
        Assert.AreEqual(before, (author.Orcid, author.OrcidLastCheckedUtc, author.DisplayNameOverride));
        Assert.HasCount(papers, session.Manuscripts);
        Assert.IsFalse(session.SaveFailed, "Memory is what the disk holds, so nothing waits to be saved.");
        Assert.AreEqual(library, File.ReadAllText(DataFile("manuscripts.json")));
        Assert.AreEqual(authorsFile, File.ReadAllText(DataFile("authors.json")));
    }

    private string DataFile(string name) => Path.Combine(_root, "data", name);

    private DiskLibrarySession Open()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(Task.Run(() => session.LoadAsync(CancellationToken.None)).GetAwaiter().GetResult(), "The library did not load.");
        return session;
    }
}
