using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.ManuscriptPage.Authors;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.ManuscriptPage.Overview;
using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.TagsLinks;

// The page's questions as these tests answer them: the save question from a
// queue (Cancel when it is empty), and opening a link, recorded, with the
// answer given. No browser is started.
internal sealed class TagsLinksInteractions : IPageInteractions
{
    public Queue<SaveChoice> SaveAnswers { get; } = new();

    public List<Uri> Opened { get; } = [];

    public bool OpenAnswer { get; set; } = true;

    public Task<SaveChoice> AskToSaveAsync(string title, string hint) =>
        Task.FromResult(SaveAnswers.Count > 0 ? SaveAnswers.Dequeue() : SaveChoice.Cancel);

    public Task<bool> OpenLinkAsync(Uri address)
    {
        Opened.Add(address);
        return Task.FromResult(OpenAnswer);
    }
}

// The shell's manuscript page at the paper's Overview, over a library in
// memory that saves through the store in memory (AuthorsTestSession,
// FakeManuscriptStore). Nothing touches a disk.
internal sealed class TagsLinksTestPage
{
    private TagsLinksTestPage(AuthorsTestSession session, ManuscriptEditorViewModel frame, Guid paperId)
    {
        Session = session;
        Frame = frame;
        PaperId = paperId;
        frame.PageInteractions = Questions;
        Links.FocusRequested += (_, request) => Focus.Add(request);
        Tags.BoxFocusRequested += (_, _) => BoxFocus++;
    }

    public AuthorsTestSession Session { get; }

    public FakeManuscriptStore Store => Session.Store;

    public ManuscriptEditorViewModel Frame { get; }

    public Guid PaperId { get; }

    public OverviewSection Overview => Frame.Sections.OfType<OverviewSection>().Single();

    public TypeAndTags Tags => Overview.TypeAndTags;

    public ManuscriptLinks Links => Overview.Links;

    public TagsLinksInteractions Questions { get; } = new();

    // Where the Links card asked the keyboard to go, in order.
    public List<LinksFocusRequest> Focus { get; } = [];

    // How often the Type and tags card asked for the keyboard in its box.
    public int BoxFocus { get; private set; }

    // The session's own record, which only a save changes.
    public Manuscript Saved => Store.Manuscripts.Single(item => item.Id == PaperId);

    public Manuscript Working => Frame.Copy.Working;

    public LinkEditor Editor => Links.Editor ?? throw new AssertFailedException("No link editor is open.");

    public static async Task<TagsLinksTestPage> Open(Manuscript paper, AuthorLibraryData? library = null, IEnumerable<Manuscript>? others = null, bool canSave = true)
    {
        var session = new AuthorsTestSession([paper, .. others ?? []], library ?? new AuthorLibraryData());
        session.Store.CanSave = canSave;
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(await navigator.GoAsync(new PageRequest(PageKey.Manuscript, paper.Id, OverviewSection.SectionKey)), "The navigator did not show the manuscript page.");
        var frame = navigator.CurrentPage as ManuscriptEditorViewModel
            ?? throw new AssertFailedException($"The page shown is {navigator.CurrentPage?.GetType().Name}.");
        return new TagsLinksTestPage(session, frame, paper.Id);
    }

    // The chip of that tag.
    public TagChip Chip(string tag) =>
        Tags.Tags.SingleOrDefault(chip => chip.Text == tag) ?? throw new AssertFailedException($"No chip shows {tag}.");

    // The row of the link with that label.
    public LinkRow Row(string label) =>
        Links.Rows.SingleOrDefault(row => row.Text.StartsWith(label, StringComparison.Ordinal)) ?? throw new AssertFailedException($"No row shows {label}.");

    // Types a tag into the box and adds it, as Enter does.
    public bool AddTag(string typed)
    {
        Tags.TagText = typed;
        return Tags.AddTypedTag();
    }

    // Add Link, the three values typed, Done.
    public void AddLink(string label, string url, string notes = "")
    {
        Links.AddCommand.Execute(null);
        LinkEditor editor = Editor;
        editor.LabelText = label;
        editor.UrlText = url;
        editor.NotesText = notes;
        editor.DoneCommand.Execute(null);
    }
}
