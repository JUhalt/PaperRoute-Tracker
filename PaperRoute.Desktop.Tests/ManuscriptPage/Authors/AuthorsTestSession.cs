using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.ManuscriptPage.Authors;

// A library in memory that saves through the store in memory
// (FakeManuscriptStore), so the manuscript page made by the shell's catalog
// row (ManuscriptEditorViewModel.ForShell) saves, and says when library work
// starts and ends (StateChanged), as a session does. Nothing touches a disk.
internal sealed class AuthorsTestSession : ILibrarySession, IManuscriptStore
{
    private readonly MemorySession _inner;

    public AuthorsTestSession(IEnumerable<Manuscript> manuscripts, AuthorLibraryData authorFile)
    {
        Store = new FakeManuscriptStore(manuscripts, authorFile);
        _inner = new MemorySession(Store.Manuscripts, Papers.Today, authorLibrary: authorFile) { IsReadOnly = false };
    }

    public FakeManuscriptStore Store { get; }

    public event EventHandler? LibraryChanged
    {
        add => Store.LibraryChanged += value;
        remove => Store.LibraryChanged -= value;
    }

    public event EventHandler? StateChanged;

    public event EventHandler? SaveStateChanged
    {
        add => Store.SaveStateChanged += value;
        remove => Store.SaveStateChanged -= value;
    }

    public bool CanSave => Store.CanSave;

    public bool IsBusy => Store.IsBusy || IsWorking;

    public bool LastLibrarySaveFailed => Store.LastLibrarySaveFailed;

    public LibraryKind Kind => LibraryKind.Example;

    public bool IsReadOnly => !Store.CanSave;

    public DateTime Today => _inner.Today;

    public LibrarySnapshot? Snapshot => null;

    public IReadOnlyList<Manuscript> Manuscripts => Store.Manuscripts;

    public AuthorLibraryData? AuthorLibrary => Store.AuthorFile;

    public AuthorLibrarySearchIndex SearchIndex => _inner.SearchIndex;

    public AppSettings Settings => _inner.Settings;

    public string StartupNotice => string.Empty;

    public bool IsWorking { get; private set; }

    public bool SaveFailed => false;

    // Library work (a backup, another page's save) begins or ends.
    public void SetWorking(bool working)
    {
        IsWorking = working;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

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

    public void Dispose() => _inner.Dispose();
}
