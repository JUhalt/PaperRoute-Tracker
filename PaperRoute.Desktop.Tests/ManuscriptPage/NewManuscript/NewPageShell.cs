using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.NewManuscript;

// A library in memory whose page store is the fake store (FakeManuscriptStore),
// so the shell's own manuscript page (the catalog's row, ForShell) saves into
// it: its manuscripts are the store's, it is read-only while the store cannot
// save, and it works while the store is busy. Nothing touches a disk.
internal sealed class NewPageSession : ILibrarySession, IManuscriptStore
{
    private readonly MemorySession _inner = new([], Papers.Today);

    public NewPageSession(params Manuscript[] manuscripts)
    {
        Store = new FakeManuscriptStore(manuscripts);
    }

    // The same over an author file of its own (TITLEPAGE's tests).
    public NewPageSession(AuthorLibraryData authorFile, params Manuscript[] manuscripts)
    {
        Store = new FakeManuscriptStore(manuscripts, authorFile);
    }

    public FakeManuscriptStore Store { get; }

    public event EventHandler? LibraryChanged
    {
        add => Store.LibraryChanged += value;
        remove => Store.LibraryChanged -= value;
    }

    public event EventHandler? StateChanged
    {
        add => Store.SaveStateChanged += value;
        remove => Store.SaveStateChanged -= value;
    }

    public event EventHandler? SaveStateChanged
    {
        add => Store.SaveStateChanged += value;
        remove => Store.SaveStateChanged -= value;
    }

    public LibraryKind Kind { get; set; } = LibraryKind.Example;

    public bool IsReadOnly => !Store.CanSave;

    public DateTime Today => _inner.Today;

    public LibrarySnapshot? Snapshot => null;

    public IReadOnlyList<Manuscript> Manuscripts => Store.Manuscripts;

    public AuthorLibraryData? AuthorLibrary => _inner.AuthorLibrary;

    public AuthorLibrarySearchIndex SearchIndex => _inner.SearchIndex;

    public AppSettings Settings => _inner.Settings;

    public string StartupNotice => string.Empty;

    public bool IsWorking => Store.IsBusy;

    public bool SaveFailed => Store.LastLibrarySaveFailed;

    public bool CanSave => Store.CanSave;

    public bool IsBusy => Store.IsBusy;

    public bool LastLibrarySaveFailed => Store.LastLibrarySaveFailed;

    public Task<SaveOutcome> SaveAsync(CancellationToken cancel) => Task.FromResult(SaveOutcome.Refused);

    public Task<bool> LoadAsync(CancellationToken cancel) => Task.FromResult(true);

    public Task<bool> SaveSettingsAsync() => Task.FromResult(false);

    public bool WaitForWork() => false;

    public Manuscript? Find(Guid id) => Store.Find(id);

    public AuthorLibraryData ReadAuthorLibrary() => Store.ReadAuthorLibrary();

    public Task<ManuscriptSaveResult> SaveManuscriptAsync(Manuscript candidate, LibraryChanges delta, CancellationToken cancel) =>
        Store.SaveManuscriptAsync(candidate, delta, cancel);

    public Task<ManuscriptSaveResult> RetryLibrarySaveAsync(CancellationToken cancel) => Store.RetryLibrarySaveAsync(cancel);

    public Task<ManuscriptSaveResult> DeleteManuscriptAsync(Guid id, CancellationToken cancel) => Store.DeleteManuscriptAsync(id, cancel);

    public Task<ManuscriptSaveResult> DeleteManuscriptRecordAsync(Manuscript record, CancellationToken cancel) => Store.DeleteManuscriptRecordAsync(record, cancel);

    public void Dispose() => _inner.Dispose();
}

// The shell's navigator over the catalog: the manuscript page is the real
// one (the catalog's row, ForShell), every other page a fake that never
// refuses, and the Board's view model over the same library, its Add
// Manuscript going through this navigator.
internal sealed class NewPageShell
{
    public NewPageShell(ILibrarySession session)
    {
        Session = session;
        var catalog = new PageCatalog(PageCatalog.Standard.Rows.Select(row =>
            row.Key == PageKey.Manuscript ? row : row with { Make = _ => new FakePage(row.Key) }));
        Navigator = new Navigator(catalog, session, Notices, new QueuedUiDispatcher(), new ManualDebouncer());
        Board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher())
        {
            Interactions = Notices,
            Navigator = Navigator,
        };
    }

    public ILibrarySession Session { get; }

    public NoticeLog Notices { get; } = new();

    public Navigator Navigator { get; }

    public BoardViewModel Board { get; }

    public ScriptedInteractions Questions { get; } = new();

    public ManuscriptEditorViewModel Page =>
        Navigator.CurrentPage as ManuscriptEditorViewModel
        ?? throw new AssertFailedException($"The page shown is {Navigator.CurrentPage?.GetType().Name}, not the manuscript page.");

    public ViewModels.ManuscriptPage.Overview.OverviewSection Overview =>
        Page.Sections.OfType<ViewModels.ManuscriptPage.Overview.OverviewSection>().Single();

    // The Board first, as the window starts.
    public static async Task<NewPageShell> Start(ILibrarySession session)
    {
        var shell = new NewPageShell(session);
        Assert.IsTrue(await shell.Navigator.GoAsync(new PageRequest(PageKey.Board)), "The navigator did not show the Board.");
        return shell;
    }

    // Add Manuscript on the Board, as a press runs it; the page's question
    // is then the test's.
    public async Task<ManuscriptEditorViewModel> Add()
    {
        Assert.IsTrue(Board.AddManuscriptCommand.CanExecute(null), "Add Manuscript is off.");
        await Board.AddManuscriptCommand.ExecuteAsync(null);
        ManuscriptEditorViewModel page = Page;
        page.PageInteractions = Questions;
        return page;
    }

    public async Task Go(PageKey key) =>
        Assert.IsTrue(await Navigator.GoAsync(new PageRequest(key)), $"The navigator did not show {key}.");
}
