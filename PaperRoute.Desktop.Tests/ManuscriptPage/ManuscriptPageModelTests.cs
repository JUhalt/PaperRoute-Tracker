using System.Globalization;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage;

// Build 9's V1a, the page's view model as the shell makes it: the frame
// itself is the manuscript page (IPage, ISavingPage), made by the catalog's
// row over the shell's services and shown through the navigator, with no
// window. The library is held in memory (MemorySession, which saves
// nothing, so the page reads it as a snapshot), or a session of the test's
// own that says when library work starts and ends (WorkingSession), and the
// frame's save outcomes over the store in memory (FakeManuscriptStore).
[TestClass]
public sealed class ManuscriptPageModelTests : StorageCheckedTests
{
    private const string FirstTitle = "A Study of Tests";
    private const string SecondTitle = "Another Study of Tests";

    // The catalog's row makes the frame, titled as its row, over a session
    // that is not a store: one built section, Overview, and nothing to save.
    [TestMethod]
    public async Task TheShellsManuscriptPageIsTheFrame()
    {
        Shell shell = Shell.Over(Paper(FirstTitle));

        ManuscriptEditorViewModel page = await shell.Open(shell.First.Id);

        Assert.AreEqual("Manuscript", page.Title);
        CollectionAssert.AreEqual(new[] { "Overview", "Authors", "Versions", "Submissions", "Readiness", "Route" }, page.Sections.Select(section => section.Key).ToArray(), "Only built sections are in the strip (D13).");
        Assert.IsInstanceOfType<OverviewSection>(page.SelectedSection);
        Assert.IsTrue(page.IsLoaded);
        Assert.AreEqual(FirstTitle, page.HeaderTitle);
        Assert.IsFalse(page.CanSave, "A library that saves nothing offered Save.");
        Assert.IsTrue(page.IsReadOnly);
        Assert.IsTrue(((OverviewSection)page.SelectedSection!).IsReadOnly, "The fields of a library that cannot be saved are not read-only.");
    }

    // The header's texts, today's (Form1.ManuscriptPage.vb:681-719, 1050-1073).
    [TestMethod]
    public async Task TheHeaderSaysWhatTodaysSays()
    {
        Manuscript paper = Paper(FirstTitle);
        paper.CurrentStage = PaperStage.UnderReview;
        paper.TargetJournal = "Journal of Tests";
        Manuscript bare = Paper(SecondTitle);
        bare.TargetJournal = "  ";
        bare.Location = ManuscriptLocation.FileDrawer;
        Shell shell = Shell.Over(paper, bare);

        ManuscriptEditorViewModel page = await shell.Open(paper.Id);
        string[] first = [page.BackText, page.BackName, page.ShelfText, page.ShelfName, page.StageText, page.StageName, page.StageClass, page.MetaText, page.SaveName];
        await shell.Open(bare.Id);

        CollectionAssert.AreEqual(
            new[]
            {
                "← Board", "Back to Board (Alt+Left)", "/  Pipeline", "Pipeline", "UNDER REVIEW", "Stage: Under Review", "stage-under-review",
                "Journal of Tests  ·  " + RouteSummaryService.Describe(paper).Text, "Save manuscript (Ctrl+S)",
            },
            first);
        Assert.AreEqual("/  File Drawer", page.ShelfText);
        Assert.AreEqual("No target journal  ·  " + RouteSummaryService.Describe(bare).Text, page.MetaText);
    }

    // Shown opens the manuscript asked for, at the section asked for; a
    // section the page does not have leaves the selection as it is.
    [TestMethod]
    public async Task ShownOpensTheManuscriptAtTheSectionAskedFor()
    {
        Manuscript first = Paper(FirstTitle);
        Manuscript second = Paper(SecondTitle);
        Shell shell = Shell.Over(first, second);

        ManuscriptEditorViewModel page = await shell.Open(first.Id, "Overview");
        IManuscriptSection? overview = page.SelectedSection;
        await shell.Open(second.Id, "NotASection");

        Assert.AreEqual("Overview", overview?.Key);
        Assert.AreSame(overview, page.SelectedSection);
        Assert.AreEqual(SecondTitle, page.Copy.Working.Title);
    }

    // The page listens to the library only while it is shown (IPage.Hidden).
    [TestMethod]
    public async Task HiddenLetsGoOfTheLibrary()
    {
        Shell shell = Shell.Over(Paper(FirstTitle));
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        int before = shell.Session.ChangedHandlers;

        await shell.Open(shell.First.Id);
        int shown = shell.Session.ChangedHandlers - before;
        await shell.Navigator.GoAsync(new PageRequest(PageKey.Board));
        int left = shell.Session.ChangedHandlers - before;
        await shell.Open(shell.First.Id);

        Assert.AreEqual((1, 0, 1), (shown, left, shell.Session.ChangedHandlers - before));
    }

    // A manuscript deleted while it shows, with nothing unsaved, shows the
    // missing state; one asked for that the library lacks does too.
    [TestMethod]
    public async Task AManuscriptGoneShowsTheMissingState()
    {
        Shell shell = Shell.Over(Paper(FirstTitle), Paper(SecondTitle));
        ManuscriptEditorViewModel page = await shell.Open(shell.First.Id);

        shell.Session.Library.RemoveAt(0);
        shell.Session.RaiseChanged();
        (bool loaded, string problem, bool header) = (page.IsLoaded, page.LoadProblem, page.ShowsHeader);
        await shell.Open(Guid.NewGuid());

        Assert.AreEqual((false, ManuscriptEditorViewModel.MissingManuscript, false), (loaded, problem, header));
        Assert.AreEqual(ManuscriptEditorViewModel.MissingManuscript, page.LoadProblem);
    }

    // Leaving with unsaved work asks, through the page's question; Cancel
    // stays, No leaves and drops the edits. Nothing unsaved leaves at once.
    [TestMethod]
    public async Task LeavingAsksOnlyWithUnsavedWork()
    {
        Shell shell = Shell.Over(Paper(FirstTitle));
        ManuscriptEditorViewModel page = await shell.Open(shell.First.Id);
        var questions = new ScriptedInteractions();
        page.PageInteractions = questions;

        bool plain = await page.CanLeaveAsync();
        Overview(page).TitleText.Text = "Typed";
        questions.Answers.Enqueue(SaveChoice.Cancel);
        bool cancelled = await shell.Navigator.GoAsync(new PageRequest(PageKey.Board));
        questions.Answers.Enqueue(SaveChoice.No);
        bool left = await shell.Navigator.GoAsync(new PageRequest(PageKey.Board));

        Assert.IsTrue(plain, "A page with nothing unsaved did not let go.");
        Assert.IsFalse(cancelled, "Cancel left the page.");
        Assert.IsTrue(left, "No did not leave the page.");
        CollectionAssert.AreEqual(
            new[] { new SaveQuestion(FirstTitle, "Choose No to discard them."), new SaveQuestion(FirstTitle, "Choose No to discard them.") },
            questions.Questions);
        Assert.AreEqual(FirstTitle, shell.First.Title, "The session's record changed.");
        Assert.IsFalse(page.HasUnsavedWork, "No kept the edits.");
    }

    // The shell's page with no window answers its question Cancel: the page
    // stays and nothing unsaved is lost.
    [TestMethod]
    public async Task WithNoWindowTheQuestionIsCancel()
    {
        Shell shell = Shell.Over(Paper(FirstTitle));
        ManuscriptEditorViewModel page = await shell.Open(shell.First.Id);
        Overview(page).TitleText.Text = "Typed";

        Assert.IsFalse(await shell.Navigator.GoAsync(new PageRequest(PageKey.Board)));
        Assert.AreEqual("Typed", page.Copy.Working.Title);
    }

    // While library work runs (MemorySession.IsWorking): input is blocked
    // by the one rule, Save and Copy Citation are off, nothing is read for
    // a manuscript asked for until the work has ended, and a page with
    // unsaved work stays with no question, one without may be left. The
    // navigator refuses the move itself while the work runs (library save
    // window design W-3), so the request is handed to the page as the
    // navigator hands it one.
    [TestMethod]
    public async Task WhileLibraryWorkRunsThePageReadsNothingAndBlocksInput()
    {
        Shell shell = Shell.Over(Paper(FirstTitle), Paper(SecondTitle));
        ManuscriptEditorViewModel page = await shell.Open(shell.First.Id);
        page.PageInteractions = new ScriptedInteractions();

        shell.Session.IsWorking = true;
        var second = new PageRequest(PageKey.Manuscript, shell.Session.Library[1].Id);
        Assert.IsFalse(await shell.Navigator.GoAsync(second), "The navigator moved while library work ran.");
        page.Shown(second);
        (bool blocked, bool loaded, bool header, string problem, bool canSave, bool copy) =
            (page.IsInputBlocked, page.IsLoaded, page.ShowsHeader, page.LoadProblem, page.CanSave, page.CopyCitationCommand.CanExecute(null));
        shell.Session.IsWorking = false;
        shell.Session.RaiseChanged();

        Assert.AreEqual((true, false, false, string.Empty, false, false), (blocked, loaded, header, problem, canSave, copy));
        Assert.IsTrue(page.IsLoaded, "The manuscript asked for was not read once the work ended.");
        Assert.AreEqual(SecondTitle, page.HeaderTitle);
        Assert.IsTrue(page.CopyCitationCommand.CanExecute(null));

        Overview(page).TitleText.Text = "Typed";
        shell.Session.IsWorking = true;
        Assert.IsFalse(await page.CanLeaveAsync(), "A page with unsaved work was left while library work ran.");
        Assert.IsEmpty(((ScriptedInteractions)page.PageInteractions).Questions, "A question was asked while library work ran.");
        shell.Session.IsWorking = false;
    }

    // The busy flag's changes reach the page as they happen: input blocks
    // and unblocks, and CanSaveChanged tells the shell that Save turned off
    // and on (the session here says when its work starts and ends).
    [TestMethod]
    public async Task TheBusyFlagBlocksInputAndTurnsSaveOffAndOn()
    {
        Manuscript paper = Paper(FirstTitle);
        using var session = new WorkingSession([paper]);
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id)));
        var page = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        var said = new List<string>();
        page.CanSaveChanged += (_, _) => said.Add("CanSave " + page.CanSave);
        page.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ManuscriptEditorViewModel.IsInputBlocked))
            {
                said.Add("blocked " + page.IsInputBlocked);
            }
        };
        Assert.IsTrue(page.CanSave, "A loaded page of a library that saves did not offer Save.");

        session.SetWorking(true);
        session.SetWorking(false);

        CollectionAssert.AreEqual(new[] { "blocked True", "CanSave False", "blocked False", "CanSave True" }, said);
    }

    // While library work runs, the bar's Save and Discard are off, as
    // today's disabled window (Form1.LibraryWork.vb:86-90), and a Discard
    // that comes anyway reads nothing and keeps the edits; both come back
    // once the work has ended.
    [TestMethod]
    public async Task SaveAndDiscardWaitForLibraryWork()
    {
        Manuscript paper = Paper(FirstTitle);
        using var session = new WorkingSession([paper]);
        var notices = new NoticeLog();
        var navigator = new Navigator(PageCatalog.Standard, session, notices, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id)));
        var page = (ManuscriptEditorViewModel)navigator.CurrentPage!;
        Overview(page).TitleText.Text = "Typed";
        int told = 0;
        page.DiscardCommand.CanExecuteChanged += (_, _) => told++;

        session.SetWorking(true);
        (bool save, bool discard) = (page.SaveCommand.CanExecute(null), page.DiscardCommand.CanExecute(null));
        page.Discard();
        string during = page.Copy.Working.Title;
        session.SetWorking(false);

        Assert.AreEqual((false, false, "Typed"), (save, discard, during));
        Assert.IsTrue(page.SaveCommand.CanExecute(null), "Save stayed off after the work ended.");
        Assert.IsTrue(page.DiscardCommand.CanExecute(null), "Discard stayed off after the work ended.");
        Assert.AreEqual(2, told, "Discard's button was not told when the work started and ended.");
        Assert.IsEmpty(notices.Notices, "A Discard ran while library work ran.");
    }

    // The status line after a save that went through: "Saved locally - "
    // and the time, then the store's warning when it has one.
    [TestMethod]
    public async Task ASaveSaysSavedLocallyWithTheTimeAndAnyWarning()
    {
        using var clock = new FixedClock(new DateTimeOffset(2031, 7, 4, 9, 15, 0, TimeSpan.Zero));
        Manuscript paper = Paper(FirstTitle);
        var store = new FakeManuscriptStore([paper]);
        var notices = new NoticeLog();
        var frame = new ManuscriptEditorViewModel(store, notices, new ScriptedInteractions(), new ManualDebouncer(), []);
        Assert.IsTrue(frame.Open(paper.Id));
        var title = new TypedText(frame.Copy, TypedField.Title);

        title.Text = "First";
        Assert.IsTrue(await frame.SaveAsync());
        title.Text = "Second";
        store.Results.Enqueue(ManuscriptSaveResult.SavedWith("A file in use kept its folder."));
        Assert.IsTrue(await frame.SaveAsync());

        string time = clock.Local.ToString("h:mm tt", CultureInfo.CurrentCulture);
        CollectionAssert.AreEqual(new[] { "Saved locally - " + time, "Saved locally - " + time + ". A file in use kept its folder." }, notices.Notices);
    }

    // Copy Citation puts the saved record's citation on the clipboard and
    // says so; a busy clipboard is said too.
    [TestMethod]
    public async Task CopyCitationCopiesTheSavedRecordsCitation()
    {
        Shell shell = Shell.Over(Paper(FirstTitle));
        ManuscriptEditorViewModel page = await shell.Open(shell.First.Id);
        var copied = new List<string>();
        page.CopyText = text =>
        {
            copied.Add(text);
            return Task.FromResult(copied.Count == 1);
        };
        Overview(page).TitleText.Text = "Typed, not saved";

        await page.CopyCitationCommand.ExecuteAsync(null);
        await page.CopyCitationCommand.ExecuteAsync(null);

        string citation = PublicationExportService.FormatCitation(shell.First, new AuthorLibraryData());
        CollectionAssert.AreEqual(new[] { citation, citation }, copied);
        Assert.IsTrue(citation.Contains(FirstTitle, StringComparison.Ordinal), citation);
        CollectionAssert.AreEqual(new[] { "Citation copied.", "The clipboard is busy; try Copy Citation again." }, shell.Notices.Notices);
    }

    // The stage list holds a stage for Save (D3), and choosing the record's
    // own stage clears it; StageMessage reaches the section.
    [TestMethod]
    public async Task TheStageListHoldsAStageForSave()
    {
        Shell shell = Shell.Over(Paper(FirstTitle));
        ManuscriptEditorViewModel page = await shell.Open(shell.First.Id);
        OverviewSection overview = Overview(page);

        CollectionAssert.AreEqual(
            new[] { "Idea", "Draft", "Submitted", "Under Review", "Revision", "Accepted", "In Press", "Published" },
            overview.Stages.Select(stage => stage.Name).ToArray());
        Assert.AreEqual(PaperStage.Draft, overview.SelectedStage?.Stage);
        overview.SelectedStage = overview.Stages.Single(stage => stage.Stage == PaperStage.Idea);
        (PaperStage? held, bool unsaved) = (page.Copy.HeldStage, page.HasUnsavedWork);
        overview.SelectedStage = overview.Stages.Single(stage => stage.Stage == PaperStage.Draft);

        Assert.AreEqual((PaperStage.Idea, true), (held, unsaved));
        Assert.IsNull(page.Copy.HeldStage);
        Assert.IsFalse(page.HasUnsavedWork);
    }

    private static OverviewSection Overview(ManuscriptEditorViewModel page) =>
        page.Sections.OfType<OverviewSection>().Single();

    private static Manuscript Paper(string title) => Papers.Paper(title);

    // The shell's navigator over a library in memory.
    private sealed class Shell
    {
        private Shell(MemorySession session)
        {
            Session = session;
            Navigator = new Navigator(PageCatalog.Standard, session, Notices, new QueuedUiDispatcher(), new ManualDebouncer());
        }

        public MemorySession Session { get; }

        public NoticeLog Notices { get; } = new();

        public Navigator Navigator { get; }

        public Manuscript First => Session.Library[0];

        public static Shell Over(params Manuscript[] manuscripts) => new(new MemorySession(manuscripts, Papers.Today));

        public async Task<ManuscriptEditorViewModel> Open(Guid id, string? section = null)
        {
            Assert.IsTrue(await Navigator.GoAsync(new PageRequest(PageKey.Manuscript, id, section)), "The navigator did not show the manuscript page.");
            return Navigator.CurrentPage as ManuscriptEditorViewModel
                ?? throw new AssertFailedException($"The manuscript page is {Navigator.CurrentPage?.GetType().Name}.");
        }
    }
}

// A library in memory that may be saved, and says when its work starts and
// ends (StateChanged), as a session does; its store refuses every write, so
// nothing is written.
internal sealed class WorkingSession(IEnumerable<Manuscript> manuscripts) : ILibrarySession, IManuscriptStore
{
    private readonly MemorySession _inner = new(manuscripts, Papers.Today);

    public event EventHandler? LibraryChanged
    {
        add => _inner.LibraryChanged += value;
        remove => _inner.LibraryChanged -= value;
    }

    public event EventHandler? StateChanged;

    public event EventHandler? SaveStateChanged
    {
        add => StateChanged += value;
        remove => StateChanged -= value;
    }

    public bool CanSave => true;

    public bool IsBusy => IsWorking;

    public bool LastLibrarySaveFailed => false;

    public LibraryKind Kind => LibraryKind.Example;

    public bool IsReadOnly => false;

    public DateTime Today => _inner.Today;

    public LibrarySnapshot? Snapshot => null;

    public IReadOnlyList<Manuscript> Manuscripts => _inner.Manuscripts;

    public AuthorLibraryData? AuthorLibrary => _inner.AuthorLibrary;

    public AuthorLibrarySearchIndex SearchIndex => _inner.SearchIndex;

    public AppSettings Settings => _inner.Settings;

    public string StartupNotice => string.Empty;

    public bool IsWorking { get; private set; }

    public bool SaveFailed => false;

    public void SetWorking(bool working)
    {
        IsWorking = working;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<SaveOutcome> SaveAsync(CancellationToken cancel) => Task.FromResult(SaveOutcome.Refused);

    public Task<bool> LoadAsync(CancellationToken cancel) => _inner.LoadAsync(cancel);

    public Task<bool> SaveSettingsAsync() => Task.FromResult(false);

    public bool WaitForWork() => false;

    public Manuscript? Find(Guid id) => _inner.Manuscripts.FirstOrDefault(manuscript => manuscript.Id == id);

    public AuthorLibraryData ReadAuthorLibrary() => new();

    public Task<ManuscriptSaveResult> SaveManuscriptAsync(Manuscript candidate, LibraryChanges delta, CancellationToken cancel) => Task.FromResult(ManuscriptSaveResult.Refused);

    public Task<ManuscriptSaveResult> RetryLibrarySaveAsync(CancellationToken cancel) => Task.FromResult(ManuscriptSaveResult.Refused);

    public Task<ManuscriptSaveResult> DeleteManuscriptAsync(Guid id, CancellationToken cancel) => Task.FromResult(ManuscriptSaveResult.Refused);

    public void Dispose() => _inner.Dispose();
}
