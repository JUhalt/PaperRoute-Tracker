using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Recovery;
using PaperRoute.ViewModels.Errors;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Recovery;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Errors;

// The error path's stand-ins (build 6 E1): reports kept in memory, windows
// that record what was shown and asked and answer when the test says, a
// session whose work and failed save a test sets, and a page with unsaved
// work that gives a draft. Nothing here resolves a storage root or opens a window.
internal sealed class RecordingReports : IErrorReports
{
    public List<(Exception Failure, string Where)> Written { get; } = [];

    public string LogFolder { get; set; } = Path.Combine(Path.GetTempPath(), "PaperRoute-ErrorsTest-logs");

    // Every write throws, as a report service that broke would.
    public bool Throws { get; set; }

    public string Write(Exception failure, string where)
    {
        if (Throws)
        {
            throw new IOException("The reports could not be written.");
        }

        Written.Add((failure, where));
        return "report-" + Written.Count;
    }
}

internal sealed class RecordingWindows : IErrorWindows
{
    private readonly List<TaskCompletionSource<ErrorChoice>> _answers = [];

    public bool HasMainWindow { get; set; } = true;

    // Showing the window throws this, as a window that cannot be made would.
    public Exception? ShowThrows { get; set; }

    // What the fallback question answers.
    public ErrorChoice AskAnswer { get; set; } = ErrorChoice.KeepWorking;

    public List<UnexpectedErrorViewModel> Shown { get; } = [];

    public List<string> Asked { get; } = [];

    public List<string> Told { get; } = [];

    public int Closes { get; private set; }

    public int Ends { get; private set; }

    public Task<ErrorChoice> ShowAsync(UnexpectedErrorViewModel model)
    {
        if (ShowThrows is not null)
        {
            throw ShowThrows;
        }

        Shown.Add(model);
        var answer = new TaskCompletionSource<ErrorChoice>();
        _answers.Add(answer);
        return answer.Task;
    }

    // The last window shown is answered.
    public void Answer(ErrorChoice choice) => _answers[^1].SetResult(choice);

    public ErrorChoice AskInstead(string question)
    {
        Asked.Add(question);
        return AskAnswer;
    }

    public void Tell(string message) => Told.Add(message);

    public void CloseMainWindow() => Closes++;

    public void EndApp() => Ends++;
}

// A session that raises StateChanged when a test ends its work, and whose
// failed save a test sets. Nothing is read or written.
internal sealed class ErrorTestSession : ILibrarySession
{
    private bool _isWorking;

    public LibraryKind Kind { get; set; } = LibraryKind.Example;

    public bool IsReadOnly { get; set; }

    public DateTime Today => new(2026, 10, 16);

    public LibrarySnapshot? Snapshot => null;

    public IReadOnlyList<Manuscript> Manuscripts => [];

    public AuthorLibraryData? AuthorLibrary => null;

    public AuthorLibrarySearchIndex SearchIndex { get; } = new(null);

    public AppSettings Settings { get; } = new();

    public string StartupNotice => string.Empty;

    public bool SaveFailed { get; set; }

    public bool IsWorking
    {
        get => _isWorking;
        set
        {
            _isWorking = value;
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    public event EventHandler? LibraryChanged
    {
        add { }
        remove { }
    }

    public event EventHandler? StateChanged;

    public Task<SaveOutcome> SaveAsync(CancellationToken cancel) => Task.FromResult(SaveOutcome.Refused);

    public Task<bool> LoadAsync(CancellationToken cancel) => Task.FromResult(true);

    public Task<bool> SaveSettingsAsync() => Task.FromResult(false);

    public bool WaitForWork() => false;

    public void Dispose()
    {
    }
}

// A page with unsaved work (the manuscript page's guard), which gives a
// draft of one manuscript, nothing, or throws (TestDraftPage).
internal sealed class UnsavedTestPage(Guid id, string title) : IPage, IPageGuard, IDraftSource
{
    private readonly TestDraftPage _draft = new(id, title, new DateTime(2026, 12, 11, 9, 30, 0, DateTimeKind.Utc));

    public string Title => "Manuscript";

    public bool HasUnsavedWork { get; set; } = true;

    public Exception? DraftThrows
    {
        get => _draft.Throws;
        set => _draft.Throws = value;
    }

    public IReadOnlyList<string> Reasons => _draft.Reasons;

    public RecoveryDraft? DraftForRecovery(string reason)
    {
        _draft.NothingUnsaved = !HasUnsavedWork;
        return _draft.DraftForRecovery(reason);
    }

    public Task<bool> ConfirmLeaveAsync(LeaveKind kind) => Task.FromResult(true);

    public Task<bool> SaveAsync() => Task.FromResult(true);

    public void Abandon()
    {
    }
}
