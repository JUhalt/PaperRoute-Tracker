using System.Runtime.CompilerServices;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Stage;

// A library in memory that notes every read a Stage run must not make (build
// 7's design, rule 12): any member read off the thread that made it (the
// test's interface thread), and Manuscripts read while its save runs. Its
// save stands for another host's library save: it marks itself working,
// changes each record in place on a worker, as the repository's save
// normalises records (ManuscriptRepository.vb:1058-1076), and then waits
// until the test lets it end.
internal sealed class WatchedSession : ILibrarySession
{
    private readonly int _owner = Environment.CurrentManagedThreadId;
    private readonly List<Manuscript> _library;
    private readonly List<string> _violations = [];
    private readonly TaskCompletionSource _endSave = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private readonly ManualResetEventSlim _normalised = new();
    private bool _isWorking;

    public WatchedSession(IEnumerable<Manuscript> manuscripts)
    {
        _library = [.. manuscripts];
    }

    public IReadOnlyList<string> Violations
    {
        get
        {
            lock (_violations)
            {
                return [.. _violations];
            }
        }
    }

    public LibraryKind Kind => LibraryKind.Example;

    public bool IsReadOnly => Read(false);

    public DateTime Today => Read(new DateTime(2026, 12, 4));

    public LibrarySnapshot? Snapshot => Read<LibrarySnapshot?>(null);

    public IReadOnlyList<Manuscript> Manuscripts
    {
        get
        {
            if (Volatile.Read(ref _isWorking))
            {
                Note("Manuscripts was read while a library save ran");
            }

            return Read(_library);
        }
    }

    public AuthorLibraryData? AuthorLibrary => Read<AuthorLibraryData?>(null);

    public AuthorLibrarySearchIndex SearchIndex => Read(new AuthorLibrarySearchIndex(null));

    public AppSettings Settings => Read(new AppSettings());

    public string StartupNotice => Read(string.Empty);

    public event EventHandler? LibraryChanged;

    public bool IsWorking => Read(Volatile.Read(ref _isWorking));

    public bool SaveFailed => Read(false);

    public event EventHandler? StateChanged;

    // The save's worker has changed every record in place.
    public bool WaitUntilNormalised(TimeSpan limit) => _normalised.Wait(limit);

    public void EndSave() => _endSave.TrySetResult();

    public async Task<SaveOutcome> SaveAsync(CancellationToken cancel)
    {
        Read(0);
        Volatile.Write(ref _isWorking, true);
        StateChanged?.Invoke(this, EventArgs.Empty);
        List<Manuscript> library = _library;
        await Task.Run(async () =>
        {
            foreach (Manuscript manuscript in library)
            {
                manuscript.Title = manuscript.Title.ToUpperInvariant() + " (normalised)";
            }

            _normalised.Set();
            await _endSave.Task.ConfigureAwait(false);
        });
        Volatile.Write(ref _isWorking, false);
        StateChanged?.Invoke(this, EventArgs.Empty);
        LibraryChanged?.Invoke(this, EventArgs.Empty);
        return SaveOutcome.Saved(null);
    }

    public Task<bool> LoadAsync(CancellationToken cancel) => Task.FromResult(Read(true));

    public Task<bool> SaveSettingsAsync() => Task.FromResult(Read(false));

    public bool WaitForWork() => Read(false);

    public void Dispose()
    {
        LibraryChanged = null;
        StateChanged = null;
    }

    private T Read<T>(T value, [CallerMemberName] string member = "")
    {
        if (Environment.CurrentManagedThreadId != _owner)
        {
            Note($"{member} was read on a thread other than the interface thread");
        }

        return value;
    }

    private void Note(string violation)
    {
        lock (_violations)
        {
            _violations.Add(violation);
        }
    }
}
