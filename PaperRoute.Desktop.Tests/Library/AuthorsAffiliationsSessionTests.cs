using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Library;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Library;

// The Authors & Affiliations view's saves (#430, build 15, LIBAUTHORS) on
// the trial's session over the example written to this test's own temporary
// folder: people and affiliations added, edited and deleted on the page,
// saved through the session and read back from authors.json by a fresh
// session, the journals and manuscripts kept; and a write that fails, which
// says so, keeps the panel's edit and leaves the file as it was.
[TestClass]
public sealed class AuthorsAffiliationsSessionTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialAuthors-" + Guid.NewGuid().ToString("N"));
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

    // The round trip: a person edited and one added with This is me, an
    // affiliation edited and one added, each saved as it was made, read back
    // from the disk; the example's journals and manuscripts are kept, and
    // the person who was me no longer is.
    [TestMethod]
    public void PeopleAndAffiliationsSavedOnThePageAreOnTheDisk()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        int journals = session.AuthorLibrary!.Journals.Count;
        var harness = new AuthorsHarness(session);
        CollectionAssert.AreEqual(new[] { "Avery Example  •  Me", "Jordan Sample", "Riley Placeholder" }, harness.People);

        harness.SelectPerson("Riley Placeholder");
        harness.View.EditAuthorCommand.Execute(null);
        harness.View.AuthorEditor.MiddleName = "Q.";
        harness.View.AuthorEditor.Orcid = "0000-0002-1825-0097";
        harness.View.AuthorEditor.Notes = "Edited on the Library page.";
        harness.SaveAuthor();
        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Morgan";
        harness.View.AuthorEditor.FamilyName = "Writer";
        harness.View.AuthorEditor.IsMe = true;
        harness.SaveAuthor();
        harness.View.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        harness.SelectPlace("Example University");
        harness.View.EditAffiliationCommand.Execute(null);
        harness.View.AffiliationEditor.Country = "Exampleland";
        harness.SaveAffiliation();
        harness.View.AddAffiliationCommand.Execute(null);
        harness.View.AffiliationEditor.Institution = "Fictional Institute";
        harness.SaveAffiliation();

        Assert.AreEqual(4, harness.Notices.Notices.Count(line => line.StartsWith("Saved locally - ", StringComparison.Ordinal)));
        Assert.IsFalse(session.SaveFailed);

        using DiskLibrarySession again = Open(root);
        AuthorLibraryData read = again.AuthorLibrary!;
        AuthorRecord riley = read.Authors.Single(author => author.GivenName == "Riley");
        Assert.AreEqual("Riley Q. Placeholder", riley.DisplayName);
        Assert.AreEqual("0000-0002-1825-0097", riley.Orcid);
        Assert.AreEqual("Edited on the Library page.", riley.Notes);
        Assert.AreEqual("Morgan Writer", read.Authors.Single(author => author.IsMe).DisplayName, "Only the new person is me.");
        Assert.HasCount(4, read.Authors);
        Assert.AreEqual("Department of Psychology — Example University — Exampleton, Exampleland", read.Affiliations.Single(affiliation => affiliation.Institution == "Example University").DisplayName);
        Assert.HasCount(2, read.Affiliations);
        Assert.HasCount(journals, read.Journals, "The journals are kept.");
        Assert.AreEqual(session.Manuscripts.Count, again.Manuscripts.Count);
    }

    // A person and an affiliation added and then deleted on the page are
    // gone from the disk too.
    [TestMethod]
    public void ADeleteOnThePageIsGoneFromTheDisk()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        var harness = new AuthorsHarness(session);
        harness.Notices.Answer = 0;
        harness.View.AddAuthorCommand.Execute(null);
        harness.View.AuthorEditor.GivenName = "Passing";
        harness.SaveAuthor();
        Guid added = harness.View.SelectedAuthor!.Id;

        harness.DeleteAuthor();

        using DiskLibrarySession again = Open(root);
        Assert.IsFalse(again.AuthorLibrary!.Authors.Any(author => author.Id == added));
        Assert.HasCount(3, again.AuthorLibrary.Authors);
        Assert.HasCount(1, harness.Notices.Asked);
    }

    // A write that fails: the line says so, the panel keeps its edit, the
    // session's library is as it was, and authors.json is left byte for
    // byte; once the write can go through, Save writes the kept edit.
    [TestMethod]
    public void AFailedWriteSaysSoKeepsTheEditAndLeavesTheFile()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        string file = Path.Combine(root, "data", "authors.json");
        byte[] before = File.ReadAllBytes(file);
        string blocker = Path.Combine(root, "data", "authors.json.tmp");
        Directory.CreateDirectory(blocker);
        var harness = new AuthorsHarness(session);

        harness.SelectPerson("Jordan Sample");
        harness.View.EditAuthorCommand.Execute(null);
        harness.View.AuthorEditor.FamilyName = "Renamed";
        harness.SaveAuthor();

        StringAssert.StartsWith(harness.Notices.Notices.Single(), "PaperRoute could not save your data");
        Assert.IsTrue(harness.View.IsAuthorOpen);
        Assert.AreEqual("Renamed", harness.View.AuthorEditor.FamilyName);
        Assert.AreEqual("Sample", session.AuthorLibrary!.Authors.Single(author => author.GivenName == "Jordan").FamilyName);
        CollectionAssert.AreEqual(before, File.ReadAllBytes(file), "The author library is not half-written.");

        Directory.Delete(blocker);
        harness.SaveAuthor();
        using DiskLibrarySession again = Open(root);
        Assert.AreEqual("Renamed", again.AuthorLibrary!.Authors.Single(author => author.GivenName == "Jordan").FamilyName);
    }

    // An affiliation added and then deleted on the page is gone from the
    // disk too, and the example's own affiliation and its people are kept.
    [TestMethod]
    public void AnAffiliationDeletedOnThePageIsGoneFromTheDisk()
    {
        string root = WriteExample();
        using DiskLibrarySession session = Open(root);
        var harness = new AuthorsHarness(session);
        harness.Notices.Answer = 0;
        harness.View.SelectedTabIndex = AuthorsAffiliationsViewModel.AffiliationsTab;
        harness.View.AddAffiliationCommand.Execute(null);
        harness.View.AffiliationEditor.Institution = "Passing College";
        harness.SaveAffiliation();
        Guid added = harness.View.SelectedAffiliation!.Id;
        Assert.IsTrue(session.AuthorLibrary!.Affiliations.Any(affiliation => affiliation.Id == added));

        harness.DeleteAffiliation();

        Assert.AreEqual("Delete the reusable affiliation 'Passing College'?", harness.Notices.Asked.Single().Text);
        using DiskLibrarySession again = Open(root);
        Assert.IsFalse(again.AuthorLibrary!.Affiliations.Any(affiliation => affiliation.Id == added));
        Assert.HasCount(1, again.AuthorLibrary.Affiliations);
        Assert.HasCount(3, again.AuthorLibrary.Authors);
    }

    private string WriteExample()
    {
        string root = Path.Combine(_root, "example-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(root);
        LargeLibraryFixture.WriteExample(root);
        return root;
    }

    private static DiskLibrarySession Open(string root)
    {
        var session = new DiskLibrarySession(
            Path.Combine(root, "data"),
            Path.Combine(root, "library"),
            root,
            LibraryKind.Example,
            LargeLibraryFixture.Today);
        Assert.IsTrue(session.LoadAsync(CancellationToken.None).GetAwaiter().GetResult(), "The example loaded.");
        Assert.IsNotNull(session.AuthorLibrary);
        return session;
    }
}
