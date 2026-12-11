using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// ManuscriptEditorViewModel.ShowSection, for a section that asks for another
// (or itself) to be shown, as a request that names the section does: it
// selects the section the page has, says whether it had it, and reads or
// saves nothing.
[TestClass]
public sealed class ShowSectionTests
{
    [TestMethod]
    public void ShowSectionSelectsASectionThePageHasAndNothingElse()
    {
        var paper = new Manuscript { Title = "A Study of Tests", CurrentStage = PaperStage.Draft, StageEnteredDate = Papers.Today };
        var store = new FakeManuscriptStore([paper], new AuthorLibraryData());
        var overview = new StandInSection("Overview");
        var authors = new StandInSection("Authors");
        var frame = new ManuscriptEditorViewModel(store, new NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), [overview, authors]);
        Assert.IsTrue(frame.Open(paper.Id), "The page did not open its record.");
        int writes = store.Writes;

        Assert.IsTrue(frame.ShowSection("Authors"));
        Assert.AreSame(authors, frame.SelectedSection);
        Assert.IsFalse(frame.ShowSection("Versions"), "The page has no such section.");
        Assert.AreSame(authors, frame.SelectedSection, "A section the page lacks leaves the one shown.");
        Assert.IsTrue(frame.ShowSection("Overview"));
        Assert.AreSame(overview, frame.SelectedSection);
        Assert.IsFalse(frame.HasUnsavedWork, "Showing a section changes nothing.");
        Assert.AreEqual(writes, store.Writes, "Showing a section writes nothing.");
    }
}
