using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Insights;

// The session's two members of Your Citations (#433, build 18, CITATIONS),
// over the example written to the test's own folder: what a read gives, a
// save written to the disk and read back by another session, a file that
// cannot be read, and the refusal before a load.
[TestClass]
public sealed class CitationsSessionTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-TrialCitations-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
        LargeLibraryFixture.SyntheticLibrary example = LargeLibraryFixture.WriteExample(_root);

        // The example's own figures, as its start writes them beside its records (ExampleLibraryService.Seed).
        new CitationStore(Path.Combine(_root, "data")).Save(ExampleLibraryService.CreateCitations(LargeLibraryFixture.Today, example.Manuscripts));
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

    private string CitationsFile => Path.Combine(_root, "data", CitationStore.FileName);

    [TestMethod]
    public async Task ASaveIsWrittenAsLibraryWorkAndReadBackFromTheDisk()
    {
        using DiskLibrarySession session = await OpenAsync();
        CitationSnapshot example = session.ReadCitations().Snapshot ?? throw new AssertFailedException("The example's figures were not read.");
        Assert.AreEqual(("Example", 6), (example.Source, example.Works.Count));

        var snapshot = new CitationSnapshot { Orcid = "  " + CitationAnswers.Orcid + " ", Source = "OpenAlex", RetrievedUtc = CitationAnswers.Retrieved };
        snapshot.Works.Add(CitationAnswers.Mine);
        snapshot.Excluded.AddRange(["doi:" + CitationAnswers.OtherDoi, "DOI:" + CitationAnswers.OtherDoi]);
        int changed = 0;
        var working = new List<bool>();
        session.LibraryChanged += (_, _) => changed++;
        session.StateChanged += (_, _) => working.Add(session.IsWorking);

        SaveOutcome outcome = await session.SaveCitationsAsync(snapshot, CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Saved, outcome.Kind, outcome.Message);
        Assert.AreEqual(1, changed, "The library did not say it changed, once.");
        CollectionAssert.AreEqual(new[] { true, false }, working.ToArray(), "The save was not library work.");
        Assert.IsFalse(session.SaveFailed);
        Assert.AreEqual("  " + CitationAnswers.Orcid + " ", snapshot.Orcid, "The snapshot given was changed by the store.");
        Assert.HasCount(2, snapshot.Excluded);

        using DiskLibrarySession again = await OpenAsync();
        CitationSnapshot read = again.ReadCitations().Snapshot!;
        Assert.AreEqual((CitationAnswers.Orcid, "OpenAlex", CitationAnswers.Retrieved), (read.Orcid, read.Source, read.RetrievedUtc!.Value.ToUniversalTime()));
        Assert.AreEqual((CitationAnswers.MineDoi, 12), (read.Works.Single().Doi, read.Works.Single().CitedByCount));
        CollectionAssert.AreEqual(new[] { "doi:" + CitationAnswers.OtherDoi }, read.Excluded.ToArray());
    }

    [TestMethod]
    public async Task AFileThatCannotBeReadIsSaidAndNothingIsReadBeforeALoad()
    {
        byte[] before = File.ReadAllBytes(CitationsFile);
        using (var unread = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today))
        {
            Assert.AreSame(SavedCitations.None, unread.ReadCitations(), "The figures were read before the library was.");
            SaveOutcome refused = await unread.SaveCitationsAsync(new CitationSnapshot(), CancellationToken.None);
            Assert.AreEqual(SaveOutcomeKind.Refused, refused.Kind, "A session that has read nothing wrote the figures.");
            CollectionAssert.AreEqual(before, File.ReadAllBytes(CitationsFile));
        }

        File.WriteAllText(CitationsFile, "{ not a citations file");
        File.Delete(Path.Combine(_root, "data", "citations.bak"));
        using DiskLibrarySession session = await OpenAsync();
        SavedCitations read = session.ReadCitations();
        Assert.IsTrue(read.Unreadable && read.Snapshot is null);

        // Updating again replaces the file.
        var snapshot = new CitationSnapshot { Orcid = CitationAnswers.Orcid, Source = "OpenAlex", RetrievedUtc = CitationAnswers.Retrieved };
        Assert.AreEqual(SaveOutcomeKind.Saved, (await session.SaveCitationsAsync(snapshot, CancellationToken.None)).Kind);
        Assert.IsFalse(session.ReadCitations().Unreadable);

        File.Delete(CitationsFile);
        File.Delete(Path.Combine(_root, "data", "citations.bak"));
        Assert.AreSame(SavedCitations.None, session.ReadCitations(), "A library with no citations file reads something.");
    }

    private async Task<DiskLibrarySession> OpenAsync()
    {
        var session = new DiskLibrarySession(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);
        await session.LoadAsync(CancellationToken.None);
        return session;
    }
}
