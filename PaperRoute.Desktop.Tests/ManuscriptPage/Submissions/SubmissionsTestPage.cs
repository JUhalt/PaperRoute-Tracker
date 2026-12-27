using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Submissions;

// The page's questions as the tests answer them: Delete's confirmation from
// a queue (No when it is empty), the save question from a queue (Cancel when
// empty), and opening a link, recorded, with the answer given. WhileAsking
// runs while Delete's question is open, as something the person could do
// meanwhile.
internal sealed class SubmissionsInteractions : IPageInteractions
{
    public Queue<bool> DeleteAnswers { get; } = new();

    public List<string> DeleteQuestions { get; } = [];

    public Queue<SaveChoice> SaveAnswers { get; } = new();

    public List<Uri> Opened { get; } = [];

    public bool OpenAnswer { get; set; } = true;

    public Func<Task>? WhileAsking { get; set; }

    public Task<SaveChoice> AskToSaveAsync(string title, string hint) =>
        Task.FromResult(SaveAnswers.Count > 0 ? SaveAnswers.Dequeue() : SaveChoice.Cancel);

    public async Task<bool> ConfirmDeleteSubmissionAsync(string question)
    {
        DeleteQuestions.Add(question);
        if (WhileAsking is { } meanwhile)
        {
            await meanwhile();
        }

        return DeleteAnswers.Count > 0 && DeleteAnswers.Dequeue();
    }

    public Task<bool> OpenLinkAsync(Uri address)
    {
        Opened.Add(address);
        return Task.FromResult(OpenAnswer);
    }

    // Delete Decision's question (DECISIONS): from its own queue, No when it
    // is empty; WhileAsking runs meanwhile, as for a submission.
    public Queue<bool> DecisionAnswers { get; } = new();

    public List<string> DecisionQuestions { get; } = [];

    public async Task<bool> ConfirmDeleteDecisionAsync(string question)
    {
        DecisionQuestions.Add(question);
        if (WhileAsking is { } meanwhile)
        {
            await meanwhile();
        }

        return DecisionAnswers.Count > 0 && DecisionAnswers.Dequeue();
    }
}

// The shell's manuscript page at the paper's Submissions section, over a
// library in memory that saves through the store in memory
// (AuthorsTestSession, FakeManuscriptStore). Nothing touches a disk.
internal sealed class SubmissionsTestPage
{
    private SubmissionsTestPage(AuthorsTestSession session, ManuscriptEditorViewModel frame)
    {
        Session = session;
        Frame = frame;
        Section = frame.Sections.OfType<SubmissionsSection>().Single();
        Section.FocusRequested += (_, part) => Focus.Add(part);
        frame.PageInteractions = Questions;
    }

    public AuthorsTestSession Session { get; }

    public FakeManuscriptStore Store => Session.Store;

    public ManuscriptEditorViewModel Frame { get; }

    public SubmissionsSection Section { get; }

    public OverviewSection Overview => Frame.Sections.OfType<OverviewSection>().Single();

    public SubmissionsInteractions Questions { get; } = new();

    public List<SubmissionFocus> Focus { get; } = [];

    // The session's own record, which only a save changes.
    public Manuscript Saved => Store.Manuscripts.Single();

    public Manuscript Working => Frame.Copy.Working;

    public static async Task<SubmissionsTestPage> Open(Manuscript paper, AuthorLibraryData? library = null, bool canSave = true)
    {
        var session = new AuthorsTestSession([paper], library ?? new AuthorLibraryData());
        session.Store.CanSave = canSave;
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, SubmissionsSection.SectionKey)), "The navigator did not show the manuscript page.");
        var frame = navigator.CurrentPage as ManuscriptEditorViewModel
            ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
        Assert.AreEqual(SubmissionsSection.SectionKey, frame.SelectedSection?.Key, "The page did not open at Submissions.");
        return new SubmissionsTestPage(session, frame);
    }

    // The stage list's choice, as a person makes it on the Overview.
    public void ChooseStage(PaperStage stage) =>
        Overview.SelectedStage = Overview.Stages.Single(choice => choice.Stage == stage);
}
