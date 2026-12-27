using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Shortlist;

// The page's questions as the shortlist's tests answer them: Remove from
// Shortlist's question from a queue (No when it is empty), the save question
// from a queue (Cancel when empty), and opening a link, recorded, with the
// answer given.
internal sealed class ShortlistInteractions : IPageInteractions
{
    public Queue<bool> RemoveAnswers { get; } = new();

    public List<string> RemoveQuestions { get; } = [];

    public Queue<SaveChoice> SaveAnswers { get; } = new();

    public List<Uri> Opened { get; } = [];

    public bool OpenAnswer { get; set; } = true;

    public Task<SaveChoice> AskToSaveAsync(string title, string hint) =>
        Task.FromResult(SaveAnswers.Count > 0 ? SaveAnswers.Dequeue() : SaveChoice.Cancel);

    public Task<bool> ConfirmRemoveFromShortlistAsync(string question)
    {
        RemoveQuestions.Add(question);
        return Task.FromResult(RemoveAnswers.Count > 0 && RemoveAnswers.Dequeue());
    }

    public Task<bool> OpenLinkAsync(Uri address)
    {
        Opened.Add(address);
        return Task.FromResult(OpenAnswer);
    }
}

// The shell's manuscript page at the paper's Overview, over a library in
// memory that saves through the store in memory (AuthorsTestSession,
// FakeManuscriptStore). Nothing touches a disk.
internal sealed class ShortlistTestPage
{
    private ShortlistTestPage(AuthorsTestSession session, ManuscriptEditorViewModel frame, Guid paperId)
    {
        Session = session;
        Frame = frame;
        PaperId = paperId;
        frame.PageInteractions = Questions;
        Card.FocusRequested += (_, request) => Focus.Add(request);
    }

    public AuthorsTestSession Session { get; }

    public FakeManuscriptStore Store => Session.Store;

    public ManuscriptEditorViewModel Frame { get; }

    public Guid PaperId { get; }

    public OverviewSection Overview => Frame.Sections.OfType<OverviewSection>().Single();

    public JournalShortlist Card => Overview.Shortlist;

    public ShortlistInteractions Questions { get; } = new();

    public List<ShortlistFocusRequest> Focus { get; } = [];

    // The session's own record, which only a save changes.
    public Manuscript Saved => Store.Manuscripts.Single(item => item.Id == PaperId);

    public Manuscript Working => Frame.Copy.Working;

    public static async Task<ShortlistTestPage> Open(Manuscript paper, AuthorLibraryData? library = null, IEnumerable<Manuscript>? others = null, bool canSave = true)
    {
        var session = new AuthorsTestSession([paper, .. others ?? []], library ?? new AuthorLibraryData());
        session.Store.CanSave = canSave;
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, OverviewSection.SectionKey)), "The navigator did not show the manuscript page.");
        var frame = navigator.CurrentPage as ManuscriptEditorViewModel
            ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
        return new ShortlistTestPage(session, frame, paper.Id);
    }

    // The row of that journal.
    public ShortlistRow Row(string journal) =>
        Card.Rows.SingleOrDefault(row => row.JournalName == journal) ?? throw new AssertFailedException($"No row shows {journal}.");

    public CandidateEditor Editor => Card.Editor ?? throw new AssertFailedException("No editor is open.");
}
