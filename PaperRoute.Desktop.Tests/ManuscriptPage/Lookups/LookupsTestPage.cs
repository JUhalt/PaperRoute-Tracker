using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.ManuscriptPage.Shortlist;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.Desktop.Tests.Stage;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Lookups;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;
using PaperRoute.ViewModels.Stage.Adapters;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Lookups;

// The shell's manuscript page at a paper's Overview with its two lookups
// (#422, build 7, FINDDOI), over a library in memory that saves through the
// store in memory (AuthorsTestSession, FakeManuscriptStore), on an interface
// thread the test drives. Crossref and OpenAlex are the fakes, the gate is
// the fake gate, and both clocks are moved by hand: nothing touches a disk,
// a key store or the network.
internal sealed class LookupsTestPage
{
    private LookupsTestPage(Manuscript paper, AuthorLibraryData? library, IEnumerable<Manuscript>? others, bool canSave, bool appGate)
    {
        Session = new AuthorsTestSession([paper, .. others ?? []], library ?? new AuthorLibraryData());
        Session.Store.CanSave = canSave;
        PaperId = paper.Id;
        Navigator = new Navigator(PageCatalog.Standard, Session, Notices, new QueuedUiDispatcher(), new ManualDebouncer());
        Task<bool> shown = Ui.Enter(() => Navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, OverviewSection.SectionKey)));
        Assert.IsTrue(Ui.RunUntil(() => shown.IsCompleted, StageMachineTests.Limit) && shown.Result, "The navigator did not show the manuscript page.");
        Frame = Navigator.CurrentPage as ManuscriptEditorViewModel
            ?? throw new AssertFailedException($"The page shown is {Navigator.CurrentPage?.GetType().Name}.");
        Frame.PageInteractions = Questions;
        if (!appGate)
        {
            Lookups.Online = Online;
        }

        Lookups.PublicationSource = () => Crossref;
        Lookups.JournalsSource = () => Journals;
        Lookups.WaitTicker = Wait;
        Lookups.Slot!.Ticker = new ManualTicker();
        Lookups.Slot.Closed += (_, e) =>
        {
            ClosedBy.Add(e.OpenedBy);
            KeyboardGivenBack.Add(Lookups.GivesTheKeyboardBack);
        };
        Lookups.PanelFocusRequested += (_, _) => PanelFocusAsked++;
    }

    public InterfaceThread Ui { get; } = new();

    public NoticeLog Notices { get; } = new();

    public FakeOnlineServices Online { get; } = new();

    public FakeCrossref Crossref { get; } = new();

    public FakeJournals Journals { get; } = new();

    public ManualTicker Wait { get; } = new();

    public ShortlistInteractions Questions { get; } = new();

    public List<string> ClosedBy { get; } = [];

    // For each panel closed, whether its button gets the keyboard.
    public List<bool> KeyboardGivenBack { get; } = [];

    public int PanelFocusAsked { get; private set; }

    public AuthorsTestSession Session { get; }

    public Navigator Navigator { get; }

    public ManuscriptEditorViewModel Frame { get; }

    public Guid PaperId { get; }

    public FakeManuscriptStore Store => Session.Store;

    public OverviewSection Overview => Frame.Sections.OfType<OverviewSection>().Single();

    public OverviewLookups Lookups => Overview.Lookups;

    public StageViewModel Panel => Lookups.Slot!.Panel ?? throw new AssertFailedException("No lookup's panel is open.");

    public CrossrefMetadataStage CrossrefStage => (CrossrefMetadataStage)Panel.Adapter;

    public FindJournalsStage JournalsStage => (FindJournalsStage)Panel.Adapter;

    // The session's own record, which only a save changes.
    public Manuscript Saved => Store.Manuscripts.Single(item => item.Id == PaperId);

    public Manuscript Working => Frame.Copy.Working;

    // appGate: the app's own gate over the core's (its words for a block and a
    // failure), in place of the fake gate. The sources stay the fakes.
    public static LookupsTestPage Open(Manuscript paper, AuthorLibraryData? library = null, IEnumerable<Manuscript>? others = null, bool canSave = true, bool appGate = false) =>
        new(paper, library, others, canSave, appGate);

    // The gate's settings change, as Settings > Online services saves them.
    public void ChangeGate(Action<OnlineServicesSettings> change)
    {
        change(Session.Settings.OnlineServices);
        Task<bool> saved = Ui.Enter(() => Navigator.Services.Online.SaveSettingsAsync());
        WaitFor(() => saved.IsCompleted, "The gate did not take the settings.");
    }

    public void Do(Action action) => Ui.Do(action);

    public void Press(System.Windows.Input.ICommand command) => Ui.Do(() =>
    {
        Assert.IsTrue(command.CanExecute(null), "The command pressed is off.");
        command.Execute(null);
    });

    public void WaitFor(Func<bool> state, string what) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), what);

    public void OpenCrossref(string? doi = null)
    {
        Press(Lookups.OpenCrossrefCommand);
        if (doi is not null)
        {
            Do(() => CrossrefStage.Input.Doi = doi);
        }
    }

    public void OpenFindJournals() => Press(Lookups.OpenFindJournalsCommand);

    public void RunToReview()
    {
        Press(Panel.RunCommand);
        WaitFor(() => Lookups.Slot!.Panel is { Step: StageStep.Review }, "The lookup did not reach its review: " + Lookups.Slot!.Panel?.StatusLine);
    }

    // Run, to a failure: back at the input, with its words.
    public string RunToFailure()
    {
        StageViewModel panel = Panel;
        Press(panel.RunCommand);
        WaitFor(() => panel is { Step: StageStep.Input, StatusLine.Length: > 0 }, "The lookup did not come back to its input with a line: step " + panel.Step);
        return panel.StatusLine;
    }

    public void Apply()
    {
        StageViewModel panel = Panel;
        Press(panel.ApplyCommand);
        WaitFor(() => !panel.IsOpen || panel.Step == StageStep.Review, "Apply neither closed the panel nor came back to its review.");
    }

    public bool Save()
    {
        Task<bool> saved = Ui.Enter(() => Frame.SaveAsync());
        WaitFor(() => saved.IsCompleted, "The save did not end.");
        return saved.Result;
    }

    public UseRow Row(string text) =>
        Panel.Review?.Rows.SingleOrDefault(row => row.Text == text) ?? throw new AssertFailedException($"No row reads {text}.");
}
