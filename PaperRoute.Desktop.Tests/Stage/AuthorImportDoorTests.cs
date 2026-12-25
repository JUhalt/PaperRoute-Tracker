using System.Text.Json;
using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ImportExport;
using PaperRoute.Desktop.Tests.Library;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Doors;

namespace PaperRoute.Desktop.Tests.Stage;

// The door of the ORCID import alone (#430, build 15, LIBORCID; build 7's
// design 4.4), beside today's ApplyOrcidChanges (AuthorLibraryForm.vb:
// 673-865): what it refuses before it changes anything, the order of its two
// saves, and what it says. Its failures through the panel are in
// OrcidImportStageTests.
[TestClass]
public sealed class AuthorImportDoorTests
{
    private static AuthorImportDoor Door(MemorySession session, out DialogLog log)
    {
        log = new DialogLog(new ScriptedDialogs());
        return new AuthorImportDoor(session, log);
    }

    private static MemorySession Books(out AuthorLibraryData library, out AuthorRecord jordan)
    {
        MemorySession session = AuthorBooks.Library(out library).Writable();
        session.SaveAnswer = SaveOutcome.Saved(null);
        session.ImportCopiesFolder = string.Empty;
        jordan = library.Authors.Single(person => person.GivenName == "Jordan");
        return session;
    }

    // An author library the load could not read is never written over.
    [TestMethod]
    public async Task AnUnreadableAuthorLibraryIsNeverWritten()
    {
        MemorySession session = Books(out _, out AuthorRecord jordan);
        session.AuthorLibrary = null;
        StageOutcome outcome = await Door(session, out _).ApplyAsync(jordan.Id, FakeOrcid.Record(), new OrcidApplyOptions());

        Assert.AreEqual(StageOutcomeKind.Refused, outcome.Kind);
        Assert.AreEqual(AuthorImportDoor.Unreadable, outcome.Message);
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked + session.ImportsAsked.Count);
    }

    // A record whose iD the core refuses changes nothing, and says so with
    // the core's own words after today's first line (:775-783).
    [TestMethod]
    public async Task ARecordWithoutAValidIdChangesNothing()
    {
        MemorySession session = Books(out AuthorLibraryData library, out AuthorRecord jordan);
        string before = JsonSerializer.Serialize(library);
        OrcidProfileSuggestion record = FakeOrcid.Record("not an id");
        StageOutcome outcome = await Door(session, out _).ApplyAsync(jordan.Id, record, new OrcidApplyOptions { ApplyName = true, AddAffiliations = true });

        Assert.AreEqual(StageOutcomeKind.Failed, outcome.Kind);
        Assert.StartsWith("PaperRoute could not save the selected ORCID changes. ", outcome.Message);
        Assert.AreEqual(before, JsonSerializer.Serialize(library));
        Assert.AreEqual(0, session.AuthorLibrarySavesAsked + session.ImportsAsked.Count);
    }

    // The works are saved before the author library (:713-737), and only the
    // new records are handed to the session, which adds them once saved.
    [TestMethod]
    public async Task TheWorksAreSavedBeforeTheAuthorLibrary()
    {
        MemorySession session = Books(out _, out AuthorRecord jordan);
        var order = new List<string>();
        session.LibraryChanged += (_, _) => order.Add("works: " + session.AuthorLibrarySavesAsked);
        int papers = session.Library.Count;
        StageOutcome outcome = await Door(session, out DialogLog log).ApplyAsync(
            jordan.Id,
            FakeOrcid.Record(),
            new OrcidApplyOptions { SelectedWorkPutCodes = [11, 13] });

        Assert.IsTrue(outcome.Succeeded, outcome.Message);
        Assert.AreEqual("ORCID changes applied. Affiliations added: 0. Works imported as Idea manuscripts: 2.", outcome.Message);
        CollectionAssert.AreEqual(new[] { "works: 0" }, order, "The author library was saved before the works.");
        Assert.AreEqual(1, session.AuthorLibrarySavesAsked);
        CollectionAssert.AreEquivalent(
            new[] { "An Older Article", "A Newer Article" },
            session.ImportsAsked.Single().Manuscripts.Select(paper => paper.Title).ToArray(),
            "More than the new records went to the session.");
        Assert.IsEmpty(session.ImportsAsked.Single().People, "A person went with the works: the author is in the library already.");
        Assert.AreEqual(papers + 2, session.Library.Count);
        Assert.IsTrue(log.Notices.Count > 0 && log.Notices.All(line => line.StartsWith("Saved locally - ", StringComparison.Ordinal)), "The author library's save did not say its line.");
    }

    // A save's warning follows the door's line, as every writer's does.
    [TestMethod]
    public async Task ASavesWarningFollowsTheLine()
    {
        MemorySession session = Books(out _, out AuthorRecord jordan);
        session.SaveAnswer = SaveOutcome.Saved("A folder could not be removed.");
        StageOutcome outcome = await Door(session, out _).ApplyAsync(jordan.Id, FakeOrcid.Record(), new OrcidApplyOptions());
        Assert.AreEqual("ORCID changes applied. Affiliations added: 0. Works imported as Idea manuscripts: 0. A folder could not be removed.", outcome.Message);
    }

    // A failed import is said in the window's line as well as in the panel,
    // whose own line can be scrolled out of sight above the buttons (today a
    // box over the window, :775-783).
    [TestMethod]
    public async Task AFailedImportIsSaidInTheWindowToo()
    {
        MemorySession session = Books(out _, out AuthorRecord jordan);
        session.ImportAnswer = SaveOutcome.Failed("The disk is full.");
        StageOutcome outcome = await Door(session, out DialogLog log).ApplyAsync(jordan.Id, FakeOrcid.Record(), new OrcidApplyOptions { SelectedWorkPutCodes = [11] });

        Assert.AreEqual("PaperRoute could not save the selected ORCID changes. The disk is full.", outcome.Message);
        CollectionAssert.AreEqual(new[] { outcome.Message }, log.Notices);
    }

    // The works' own save can warn too, and its warning is said whether the
    // author library's save after it went through or not.
    [TestMethod]
    [DataRow(true, DisplayName = "Both saves went through")]
    [DataRow(false, DisplayName = "The author library's did not")]
    public async Task TheWorksSavesWarningIsSaid(bool saved)
    {
        MemorySession session = Books(out _, out AuthorRecord jordan);
        session.ImportAnswer = SaveOutcome.Saved("A folder could not be removed.");
        session.SaveAnswer = saved ? SaveOutcome.Saved(null) : SaveOutcome.Failed("The disk is full.");
        StageOutcome outcome = await Door(session, out DialogLog log).ApplyAsync(jordan.Id, FakeOrcid.Record(), new OrcidApplyOptions { SelectedWorkPutCodes = [11] });

        Assert.AreEqual(!saved, log.Last == outcome.Message, "The window's last line does not say that the works were imported and the rest was not saved.");
        Assert.AreEqual(saved, outcome.Succeeded, outcome.Message);
        Assert.StartsWith(saved ? AuthorImportDoor.Applied : AuthorImportDoor.ImportedButNotTheRest, outcome.Message);
        Assert.EndsWith(" A folder could not be removed.", outcome.Message);
    }
}
