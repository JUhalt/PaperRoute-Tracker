using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Authors;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Authors;

// The second wave's join (P5): a person added on the manuscript page with
// "This is me" is the only person marked so, as today's Add Author clears
// IsMe on everyone else (AuthorLibraryForm.vb:536-545). The delta carries the
// rule (LibraryChanges.ApplyTo), so the page's library and the author file
// the save writes agree. Over the example library written to a folder of the
// test's own, with one person already marked as me, and read back from disk.
[TestClass]
public sealed class ThisIsMeTests : StorageCheckedTests
{
    private string _root = string.Empty;

    private string DataDirectory => Path.Combine(_root, "data");

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-ThisIsMe-" + Guid.NewGuid().ToString("N"));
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
    public async Task ANewPersonMarkedAsMeIsTheOnlyOneOnDisk()
    {
        LargeLibraryFixture.WriteExample(_root);
        var authors = new AuthorLibraryRepository(DataDirectory);
        AuthorLibraryData file = authors.Load();
        Assert.IsGreaterThanOrEqualTo(2, file.Authors.Count, "The example has too few people for this test.");
        file.Authors[0].IsMe = true;
        authors.Save(file);
        Guid formerMe = file.Authors[0].Id;

        using var session = new DiskLibrarySession(DataDirectory, Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None));
        Manuscript paper = session.Manuscripts.First(manuscript => manuscript.Location == ManuscriptLocation.Pipeline);
        NewPageShell shell = await NewPageShell.Start(session);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, AuthorsSection.SectionKey)));
        ManuscriptEditorViewModel page = shell.Page;
        AuthorsSection section = page.Sections.OfType<AuthorsSection>().Single();

        section.AddAuthorCommand.Execute(null);
        AuthorEditor editor = section.Editor!;
        editor.StartNewPersonCommand.Execute(null);
        editor.NewPerson!.GivenName = "Morgan";
        editor.NewPerson.FamilyName = "Self";
        editor.NewPerson.IsMe = true;
        editor.NewPerson.AddCommand.Execute(null);
        Guid made = editor.SelectedPerson!.Id;
        bool onThePage = page.Copy.Library.Authors.Single(author => author.IsMe).Id == made;
        Assert.IsTrue(await page.SaveAsync(), "The save did not go through.");

        AuthorLibraryData back = new AuthorLibraryRepository(DataDirectory).Load();
        Assert.IsTrue(onThePage, "The page's library shows more than one person, or the wrong one, as me.");
        Assert.AreEqual(made, back.Authors.Single(author => author.IsMe).Id, "The author file does not hold exactly one person marked as me.");
        Assert.IsFalse(back.Authors.Single(author => author.Id == formerMe).IsMe);
    }
}
