using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Errors;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell;

// The members the third wave builds on (wave 3 groundwork): the sections'
// keys, the frame's one way elsewhere, the change-and-save of FILING and
// DEADLINES, the journal library's save report, and the one RecoveryDrafts.
[TestClass]
public sealed class WaveThreeGroundTests
{
    private static readonly DateTime s_now = new(2026, 12, 11, 15, 4, 0);

    // The strip's order, a key spelled once, and the sections the frame gets
    // in that order.
    [TestMethod]
    public void TheSectionKeysFollowTheStripsOrder()
    {
        CollectionAssert.AreEqual(new[] { "Overview", "Authors", "Versions", "Submissions", "Readiness", "Route" }, ManuscriptSectionKeys.StripOrder.ToArray());

        var session = new MemorySession([], Papers.Today);
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        ManuscriptEditorViewModel frame = ManuscriptEditorViewModel.ForShell(navigator.Services);
        string[] given = [.. frame.Sections.Select(section => section.Key)];
        string[] inOrder = [.. ManuscriptSectionKeys.StripOrder.Where(given.Contains)];
        CollectionAssert.AreEqual(inOrder, given, "The sections are given in the strip's order, each by its key.");
    }

    [TestMethod]
    public void PageRequestsForAPageAndForASection()
    {
        Guid id = Guid.NewGuid();
        Assert.AreEqual(new PageRequest(PageKey.Journals), PageRequest.ForPage(PageKey.Journals));
        Assert.AreEqual(new PageRequest(PageKey.Manuscript, id, ManuscriptSectionKeys.Route), PageRequest.ManuscriptAt(id, ManuscriptSectionKeys.Route));
        Assert.IsNull(PageRequest.ManuscriptAt(id).Section);
    }

    // Through the shell's navigator, and refused while library work runs.
    [TestMethod]
    public async Task TheFramesGoAsyncMovesThroughTheNavigatorAndIsRefusedWhileTheLibraryWorks()
    {
        var paper = new Manuscript { Title = "A Study of Tests", CurrentStage = PaperStage.Draft, StageEnteredDate = Papers.Today };
        var session = new MemorySession([paper], Papers.Today);
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        ManuscriptEditorViewModel frame = ManuscriptEditorViewModel.ForShell(navigator.Services);

        Assert.IsTrue(await frame.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Authors)));
        Assert.AreEqual(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Authors), navigator.Current);

        session.SetWorking(true);
        Assert.IsFalse(await frame.GoAsync(PageRequest.ForPage(PageKey.Library)), "No move while library work runs.");
        Assert.AreEqual(PageKey.Manuscript, navigator.Current?.Page);

        session.SetWorking(false);
        Assert.IsTrue(await frame.GoAsync(PageRequest.ForPage(PageKey.Library)));
        Assert.AreEqual(PageKey.Library, navigator.Current?.Page);
    }

    // A frame with no shell shows a section of its own record and refuses the rest.
    [TestMethod]
    public async Task AFrameWithNoShellShowsItsOwnSectionsOnly()
    {
        var paper = new Manuscript { Title = "A Study of Tests", CurrentStage = PaperStage.Draft, StageEnteredDate = Papers.Today };
        var store = new FakeManuscriptStore([paper], new AuthorLibraryData());
        var overview = new StandInSection("Overview");
        var authors = new StandInSection("Authors");
        var frame = new ManuscriptEditorViewModel(store, new NoticeLog(), new ScriptedInteractions(), new ManualDebouncer(), [overview, authors]);
        Assert.IsTrue(frame.Open(paper.Id));

        Assert.IsTrue(await frame.GoAsync(PageRequest.ManuscriptAt(paper.Id, ManuscriptSectionKeys.Authors)));
        Assert.AreSame(authors, frame.SelectedSection);
        Assert.IsFalse(await frame.GoAsync(PageRequest.ForPage(PageKey.Journals)));
        Assert.IsFalse(await frame.GoAsync(PageRequest.ManuscriptAt(Guid.NewGuid(), ManuscriptSectionKeys.Overview)));
        Assert.AreSame(authors, frame.SelectedSection);
    }

    // Refused, changing nothing, where the read-only rule says no now.
    [TestMethod]
    [DataRow(true, false, DisplayName = "read only")]
    [DataRow(false, true, DisplayName = "library work runs")]
    public async Task ChangeAndSaveIsRefusedWhereTheLibraryCannotBeWrittenNow(bool readOnly, bool working)
    {
        var session = new MemorySession([], Papers.Today) { SaveAnswer = SaveOutcome.Saved(null) }.Writable(!readOnly);
        session.IsWorking = working;
        var notices = new NoticeLog();
        int changes = 0;

        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(session, notices, () =>
        {
            changes++;
            return () => changes--;
        }, CancellationToken.None, () => s_now);

        Assert.AreEqual(SaveOutcomeKind.Refused, outcome.Kind);
        Assert.AreEqual(0, changes, "Nothing was changed.");
        Assert.AreEqual(0, session.SavesAsked, "Nothing was saved.");
        Assert.IsEmpty(notices.Notices);
    }

    // Saved and Failed keep the change and show the save's line; Refused
    // takes it back and shows nothing.
    [TestMethod]
    [DataRow(SaveOutcomeKind.Saved, 1, "Saved locally - ", DisplayName = "saved")]
    [DataRow(SaveOutcomeKind.Failed, 1, "PaperRoute could not save your data: disk full", DisplayName = "failed")]
    [DataRow(SaveOutcomeKind.Refused, 0, null, DisplayName = "refused")]
    public async Task ChangeAndSaveKeepsOrTakesBackTheChange(SaveOutcomeKind kind, int kept, string? line)
    {
        SaveOutcome answer = kind switch
        {
            SaveOutcomeKind.Saved => SaveOutcome.Saved(null),
            SaveOutcomeKind.Failed => SaveOutcome.Failed("disk full"),
            _ => SaveOutcome.Refused,
        };
        var session = new MemorySession([], Papers.Today) { SaveAnswer = answer }.Writable();
        var notices = new NoticeLog();
        int changes = 0;

        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(session, notices, () =>
        {
            changes++;
            return () => changes--;
        }, CancellationToken.None, () => s_now);

        Assert.AreEqual(kind, outcome.Kind);
        Assert.AreEqual(kept, changes);
        Assert.AreEqual(1, session.SavesAsked);
        if (line is null)
        {
            Assert.IsEmpty(notices.Notices);
        }
        else
        {
            Assert.HasCount(1, notices.Notices);
            StringAssert.StartsWith(notices.Notices[0], line);
        }
    }

    // A change that changed nothing saves nothing.
    [TestMethod]
    public async Task ChangeAndSaveSavesNothingWhenNothingChanged()
    {
        var session = new MemorySession([], Papers.Today) { SaveAnswer = SaveOutcome.Saved(null) }.Writable();
        SaveOutcome outcome = await LibrarySaveReport.ChangeAndSaveAsync(session, new NoticeLog(), () => null, CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Refused, outcome.Kind);
        Assert.AreEqual(0, session.SavesAsked);
    }

    // A memory session refuses the journal library's save unless the test
    // sets its SaveAnswer, as it does SaveAsync, and a refused save shows
    // nothing.
    [TestMethod]
    public async Task AMemorySessionRefusesTheJournalLibrarysSaveByDefault()
    {
        var session = new MemorySession([], Papers.Today).Writable();
        var notices = new NoticeLog();
        SaveOutcome outcome = await LibrarySaveReport.SaveAuthorLibraryAndReportAsync(session, notices, CancellationToken.None);
        Assert.AreEqual(SaveOutcomeKind.Refused, outcome.Kind);
        Assert.IsEmpty(notices.Notices);
    }

    // One RecoveryDrafts: none for a session in memory, the shell's over a
    // session on disk, and the error path's scene names the shell's.
    [TestMethod]
    public void TheShellsOneRecoveryDraftsReachesTheErrorPath()
    {
        var memory = new MemorySession([], Papers.Today);
        Assert.IsNull(App.RecoveryFor(memory));
        var board = new BoardViewModel(memory, new ManualDebouncer(), new QueuedUiDispatcher());
        var bare = new ShellViewModel(memory, board, PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsNull(bare.Services.Recovery);
        Assert.IsNull(InterfaceErrors.SceneOf(bare, memory, null).Drafts);

        string root = Path.Combine(Path.GetTempPath(), "PaperRoute-Drafts-" + Guid.NewGuid().ToString("N")[..8]);
        using (var disk = new DiskLibrarySession(Path.Combine(root, "data"), Path.Combine(root, "library"), root, LibraryKind.Example, Papers.Today))
        {
            Assert.AreEqual(Path.Combine(root, "data"), disk.DataFolder);
            Assert.IsNotNull(App.RecoveryFor(disk), "A session on disk gets the one RecoveryDrafts.");
        }

        Assert.IsFalse(Directory.Exists(root), "Making the drafts wrote nothing.");
        var drafts = new ViewModels.Recovery.RecoveryDrafts(Path.Combine(root, "data"));
        var shell = new ShellViewModel(memory, board, PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer(), recovery: drafts);
        Assert.AreSame(drafts, shell.Services.Recovery);
        ErrorScene scene = InterfaceErrors.SceneOf(shell, memory, Path.GetTempPath());
        Assert.AreSame(drafts, scene.Drafts, "The error path writes through the shell's drafts.");
    }
}
