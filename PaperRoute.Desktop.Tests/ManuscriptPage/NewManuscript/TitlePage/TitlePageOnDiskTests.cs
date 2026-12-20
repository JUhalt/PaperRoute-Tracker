using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using static PaperRoute.Desktop.Tests.LibrarySaveTests;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript.TitlePage;

// TITLEPAGE (#425, build 10) on disk: the new page of the shell's own
// catalog over DiskLibrarySession, on a library each test writes in a
// temporary folder of its own. A pasted title page fills the copy and
// writes nothing; Discard and No on leaving leave every file byte for byte
// as it was, so no new person reaches the author file; Save writes the new
// people and affiliations and the manuscript that names them, which a new
// session reads back whole (the maintainer's answer 1(a): new people only
// at Save).
[TestClass]
public sealed class TitlePageOnDiskTests : StorageCheckedTests
{
    private string _root = string.Empty;

    private string DataDirectory => Path.Combine(_root, "data");

    private string ManagedDirectory => Path.Combine(_root, "library");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TitlePage-" + Guid.NewGuid().ToString("N"));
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

    [TestMethod]
    public async Task APastedPageCreatesPeopleOnlyAtSave()
    {
        WriteLibrary();
        IReadOnlyDictionary<string, string> before = FileState(_root);
        using DiskLibrarySession session = await LoadedSession();
        NewPageShell shell = await NewPageShell.Start(session);

        // Use: the copy is filled, and not a byte is written.
        ManuscriptEditorViewModel page = await shell.Add();
        UsePasted(shell);
        Assert.HasCount(3, page.Copy.Working.Authors);
        Assert.IsEmpty(Changed(before, FileState(_root)), "Use These Details wrote a file.");

        // Discard: no new person on disk.
        page.DiscardCommand.Execute(null);
        Assert.IsEmpty(Changed(before, FileState(_root)), "Discard after a pasted title page wrote a file.");
        Assert.IsTrue(page.Copy.Delta.IsEmpty);

        // No on leaving: the same.
        UsePasted(shell);
        shell.Questions.Answers.Enqueue(SaveChoice.No);
        await shell.Go(PageKey.Settings);
        Assert.IsEmpty(Changed(before, FileState(_root)), "No on leaving after a pasted title page wrote a file.");
        Assert.HasCount(1, new AuthorLibraryRepository(DataDirectory).Load().Authors, "A new person reached the author file before Save.");

        // Save: the people and the manuscript, read back by a new session.
        page = await shell.Add();
        Guid id = page.Copy.Working.Id;
        UsePasted(shell);
        Assert.IsTrue(await page.SaveAsync(), "The new manuscript was not saved.");

        using DiskLibrarySession reread = await LoadedSession();
        AuthorLibraryData authors = new AuthorLibraryRepository(DataDirectory).Load();
        CollectionAssert.AreEquivalent(
            new[] { "Lena Marsh", "Dana Whitfield", "Rui Okafor" },
            authors.Authors.Select(person => person.DisplayName).ToArray(),
            "The author file does not hold each person once.");
        CollectionAssert.AreEquivalent(
            new[] { TitlePageModelTests.Nursing, TitlePageModelTests.Psychology },
            authors.Affiliations.Select(place => place.Institution).ToArray());
        Manuscript created = reread.Manuscripts.Single(manuscript => manuscript.Id == id);
        Assert.AreEqual(TitlePageModelTests.Title, created.Title);
        string[] names = [.. created.Authors.Select(link => authors.Authors.Single(person => person.Id == link.AuthorId).DisplayName)];
        CollectionAssert.AreEqual(new[] { "Dana Whitfield", "Rui Okafor", "Lena Marsh" }, names);
        Assert.IsTrue(created.Authors[1].IsCorrespondingAuthor);
        string[] okafor = [.. created.Authors[1].AffiliationIds.Select(place => authors.Affiliations.Single(item => item.Id == place).Institution)];
        CollectionAssert.AreEqual(new[] { TitlePageModelTests.Psychology, TitlePageModelTests.Nursing }, okafor);
        StringAssert.StartsWith(created.Metadata.AbstractText, "Anchoring is among");
        CollectionAssert.AreEqual(new[] { "anchoring", "clinical judgment", "replication" }, created.Metadata.Keywords);
    }

    private static void UsePasted(NewPageShell shell)
    {
        TitlePagePanel panel = shell.Overview.TitlePage;
        panel.OpenCommand.Execute(null);
        panel.SourceText = TitlePageModelTests.WordTitlePage;
        Assert.IsTrue(panel.UseCommand.CanExecute(null), "Use These Details is off.");
        panel.UseCommand.Execute(null);
    }

    private async Task<DiskLibrarySession> LoadedSession()
    {
        var session = new DiskLibrarySession(DataDirectory, ManagedDirectory, _root, LibraryKind.Example, PaperRoute.TestFixtures.LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        return session;
    }

    // One saved manuscript, and an author file that holds Lena Marsh and
    // the nursing school, written by the core's own repositories.
    private void WriteLibrary()
    {
        Directory.CreateDirectory(DataDirectory);
        Directory.CreateDirectory(ManagedDirectory);
        new AuthorLibraryRepository(DataDirectory).Save(TitlePageModelTests.Library());
        new ManuscriptRepository(DataDirectory, ManagedDirectory).Save(
        [
            new Manuscript
            {
                Id = Guid.NewGuid(),
                Title = "A Study Already Saved",
                CurrentStage = PaperStage.Draft,
                StageEnteredDate = new DateTime(2026, 3, 2),
            },
        ]);
    }
}
