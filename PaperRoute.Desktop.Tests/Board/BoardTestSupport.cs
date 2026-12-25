using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.Desktop.Tests.Board;

// A library held in memory: no folder, no repository, so a Board rule test
// touches no storage at all. Tests change the list and raise LibraryChanged,
// as today's pages change Form1's list and render.
internal sealed class MemorySession : ILibrarySession
{
    private AuthorLibraryData? _authorLibrary;

    public MemorySession(IEnumerable<Manuscript> manuscripts, DateTime today, AppSettings? settings = null, AuthorLibraryData? authorLibrary = null)
    {
        Library = manuscripts.ToList();
        Today = today.Date;
        Settings = settings ?? new AppSettings();
        AuthorLibrary = authorLibrary;
    }

    public List<Manuscript> Library { get; }

    // The example's unless a test names another kind.
    public LibraryKind Kind { get; set; } = LibraryKind.Example;

    public LibrarySnapshot? Snapshot => null;

    // Read-only, as nothing here writes, unless a test says otherwise to show
    // a control that writes when the read-only rule (LibraryWrites) allows it.
    public bool IsReadOnly { get; set; } = true;

    public DateTime Today { get; set; }

    public IReadOnlyList<Manuscript> Manuscripts => Library;

    public AuthorLibraryData? AuthorLibrary
    {
        get => _authorLibrary;
        set
        {
            _authorLibrary = value;
            SearchIndex = new AuthorLibrarySearchIndex(value);
        }
    }

    public AuthorLibrarySearchIndex SearchIndex { get; private set; } = new(null);

    public AppSettings Settings { get; set; }

    public string StartupNotice => string.Empty;

    public event EventHandler? LibraryChanged;

    public void RaiseChanged() => LibraryChanged?.Invoke(this, EventArgs.Empty);

    // How many handlers listen to LibraryChanged: a page that is left must
    // not stay among them (IPage.Hidden).
    public int ChangedHandlers => LibraryChanged?.GetInvocationList().Length ?? 0;

    public Task<bool> LoadAsync(CancellationToken cancel)
    {
        RaiseChanged();
        return Task.FromResult(true);
    }

    // Nothing is written: the library and its settings live in memory only.
    // What a settings save answers: refused unless a test lets it succeed.
    public bool SavesSettings { get; set; }

    public Task<bool> SaveSettingsAsync() => Task.FromResult(SavesSettings);

    // A library save runs: set by a test that shows what a page does then.
    // Setting it raises nothing; SetWorking also raises StateChanged, as a
    // real save's start and end do, so LibraryBusy and the pages hear it.
    public bool IsWorking { get; set; }

    public bool SaveFailed => false;

    // Raised only by SetWorking: nothing here saves on its own.
    public event EventHandler? StateChanged;

    public void SetWorking(bool working)
    {
        IsWorking = working;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    // The read-only rule's two cases in one call (LibraryWrites): a library
    // that may be written and is idle, or one that may not.
    public MemorySession Writable(bool writable = true)
    {
        IsReadOnly = !writable;
        return this;
    }

    // What a library save answers when the read-only rule lets it run (not
    // IsReadOnly, not IsWorking): Refused unless a test names another, so a
    // test of a writer sees its Saved, Failed or Refused path; and how many
    // saves were asked for, refused ones included.
    public SaveOutcome SaveAnswer { get; set; } = SaveOutcome.Refused;

    public int SavesAsked { get; private set; }

    public Task<SaveOutcome> SaveAsync(CancellationToken cancel)
    {
        SavesAsked++;
        return Task.FromResult(IsReadOnly || IsWorking ? SaveOutcome.Refused : SaveAnswer);
    }

    public bool WaitForWork() => false;

    // A build that adds a session member its tests need here adds it under
    // its own line.

    // == Finishing the library's work at shutdown (#422, build 7, SAVEEND) ==

    // == Deleting a manuscript record (#423, build 8, CARDMENU) ==
    // What a delete answers when the rule lets it run: Saved removes the
    // record (by reference) from the list; the records asked for, in order.
    public PaperRoute.ViewModels.ManuscriptPage.ManuscriptSaveResult DeleteAnswer { get; set; } = PaperRoute.ViewModels.ManuscriptPage.ManuscriptSaveResult.Saved;

    public List<Manuscript> DeletesAsked { get; } = [];

    public Task<PaperRoute.ViewModels.ManuscriptPage.ManuscriptSaveResult> DeleteManuscriptRecordAsync(Manuscript record, CancellationToken cancel)
    {
        DeletesAsked.Add(record);
        if (IsReadOnly || IsWorking || !Library.Any(item => ReferenceEquals(item, record)))
        {
            return Task.FromResult(PaperRoute.ViewModels.ManuscriptPage.ManuscriptSaveResult.Refused);
        }

        if (DeleteAnswer.Outcome == PaperRoute.ViewModels.ManuscriptPage.ManuscriptSaveOutcome.Saved)
        {
            Library.RemoveAll(item => ReferenceEquals(item, record));
            RaiseChanged();
        }

        return Task.FromResult(DeleteAnswer);
    }

    // == New manuscript (#425, build 10, NEWMS) ==

    // == Move to File Drawer and Restore to Pipeline (#423, build 8, FILING) ==

    // == The journal library's save (#431, build 16, JOURNALS) ==
    // Answers as SaveAsync does (SaveAnswer when the rule lets it run, else
    // Refused) and counts its own asks; nothing is written.
    public int AuthorLibrarySavesAsked { get; private set; }

    // What a save waits for before it answers, for a test of the page while
    // its save runs; none answers at once.
    public Task? AuthorLibrarySaveWaitsFor { get; set; }

    public async Task<SaveOutcome> SaveAuthorLibraryAsync(CancellationToken cancel)
    {
        AuthorLibrarySavesAsked++;
        if (IsReadOnly || IsWorking)
        {
            return SaveOutcome.Refused;
        }

        if (AuthorLibrarySaveWaitsFor is { } wait)
        {
            await wait;
        }

        return SaveAnswer;
    }

    // == Your Citations (#433, build 18, CITATIONS) ==
    // The saved figures, held in memory: what a read answers, and what a
    // save answers when the rule lets it run (SaveAnswer; Saved keeps the
    // snapshot and raises LibraryChanged, as the real save's end does), with
    // every snapshot asked for, refused ones included.
    public SavedCitations Citations { get; set; } = SavedCitations.None;

    public List<CitationSnapshot> CitationSavesAsked { get; } = [];

    public int CitationReads { get; private set; }

    public SavedCitations ReadCitations()
    {
        CitationReads++;
        return Citations;
    }

    public Task<SaveOutcome> SaveCitationsAsync(CitationSnapshot snapshot, CancellationToken cancel)
    {
        CitationSavesAsked.Add(snapshot);
        if (IsReadOnly || IsWorking)
        {
            return Task.FromResult(SaveOutcome.Refused);
        }

        if (SaveAnswer.Kind == SaveOutcomeKind.Saved)
        {
            Citations = new SavedCitations(snapshot, Unreadable: false);
            RaiseChanged();
        }

        return Task.FromResult(SaveAnswer);
    }

    // == Postpone and Mark Done (#432, build 17, DEADLINES) ==

    // == Backup and Restore (#434, build 19, IEBACKUP) ==

    // As DiskLibrarySession says it: a person's own library and the example
    // may be replaced by a backup; nothing is ever written here.
    public bool CanRestore => Kind is LibraryKind.Own or LibraryKind.Example;

    // == An import's one write (#434, build 19, IMPORTBIB) ==
    // Answers as SaveAsync does (SaveAnswer when the rule lets it run, else
    // Refused) and keeps what each ask brought; Saved adds the manuscripts to
    // the list and the people to the author library, as the real session
    // publishes them, and names ImportCopiesFolder. Nothing is written.
    public List<(IReadOnlyList<Manuscript> Manuscripts, IReadOnlyList<AuthorRecord> People)> ImportsAsked { get; } = [];

    public string ImportCopiesFolder { get; set; } = "data/backups";

    public Task<PaperRoute.ViewModels.ImportExport.ImportOutcome> ImportAsync(
        IReadOnlyList<Manuscript> manuscripts,
        PaperRoute.ViewModels.ManuscriptPage.LibraryChanges people,
        CancellationToken cancel)
    {
        ImportsAsked.Add(([.. manuscripts], [.. people.Authors]));
        if (IsReadOnly || IsWorking || manuscripts.Count == 0)
        {
            return Task.FromResult(PaperRoute.ViewModels.ImportExport.ImportOutcome.Refused);
        }

        if (SaveAnswer.Kind == SaveOutcomeKind.Saved)
        {
            Library.AddRange(manuscripts);
            if (AuthorLibrary is { } authors)
            {
                people.ApplyTo(authors);
                AuthorLibrary = authors;
            }

            RaiseChanged();
        }

        return Task.FromResult(new PaperRoute.ViewModels.ImportExport.ImportOutcome(SaveAnswer, SaveAnswer.Kind == SaveOutcomeKind.Refused ? string.Empty : ImportCopiesFolder));
    }

    // == ORCID works brought in as manuscripts (#430, build 15, LIBORCID) ==
    // What adding manuscripts answers when the rule lets it run: AddAnswer
    // where a test names one for it alone, else SaveAnswer. Saved puts the
    // records after the library's own, raises LibraryChanged and names
    // AddCopiesFolder; nothing is written. The records asked for, refused
    // ones included.
    public SaveOutcome? AddAnswer { get; set; }

    public string AddCopiesFolder { get; set; } = string.Empty;

    public List<IReadOnlyList<Manuscript>> AddsAsked { get; } = [];

    public Task<AddedManuscripts> AddManuscriptsAsync(IReadOnlyList<Manuscript> records, CancellationToken cancel)
    {
        AddsAsked.Add(records);
        if (IsReadOnly || IsWorking || records.Count == 0)
        {
            return Task.FromResult(AddedManuscripts.Refused);
        }

        SaveOutcome answer = AddAnswer ?? SaveAnswer;
        if (answer.Kind != SaveOutcomeKind.Saved)
        {
            return Task.FromResult(new AddedManuscripts(answer, string.Empty));
        }

        Library.AddRange(records);
        RaiseChanged();
        return Task.FromResult(new AddedManuscripts(answer, AddCopiesFolder));
    }

    public void Dispose()
    {
        LibraryChanged = null;
    }
}

// The search wait, fired by hand (d1 3.4): no test waits 200 ms.
internal sealed class ManualDebouncer : IDebouncer
{
    private Action? _pending;

    public TimeSpan Delay { get; private set; }

    public int Restarts { get; private set; }

    public bool IsPending => _pending is not null;

    public void Restart(TimeSpan delay, Action action)
    {
        Delay = delay;
        Restarts++;
        _pending = action;
    }

    public void Stop() => _pending = null;

    // Runs the pending action, as the timer's tick would. False if none.
    public bool Fire()
    {
        Action? action = _pending;
        _pending = null;
        action?.Invoke();
        return action is not null;
    }
}

// Manuscripts for the rule tests, with dates around a fixed day.
internal static class Papers
{
    public static readonly DateTime Today = new(2026, 10, 16);

    public static Manuscript Paper(
        string title,
        PaperStage stage = PaperStage.Draft,
        ManuscriptLocation location = ManuscriptLocation.Pipeline,
        string journal = "Journal",
        int stageDaysAgo = 10) => new()
        {
            Title = title,
            CurrentStage = stage,
            Location = location,
            TargetJournal = journal,
            StageEnteredDate = Today.AddDays(-stageDaysAgo),
        };

    public static JournalSubmission Submission(int daysAgo, params (EditorialDecision Decision, int DaysAgo, int? DeadlineInDays)[] decisions)
    {
        var submission = new JournalSubmission { JournalName = "Journal", SubmittedDate = Today.AddDays(-daysAgo) };
        foreach ((EditorialDecision decision, int decidedDaysAgo, int? deadline) in decisions)
        {
            submission.Decisions.Add(new EditorialDecisionEvent
            {
                Decision = decision,
                DecisionDate = Today.AddDays(-decidedDaysAgo),
                RevisionDeadline = deadline.HasValue ? Today.AddDays(deadline.Value) : null,
            });
        }

        return submission;
    }

    public static Manuscript With(this Manuscript manuscript, params JournalSubmission[] submissions)
    {
        manuscript.Submissions.AddRange(submissions);
        return manuscript;
    }

    // A Pipeline revision whose deadline is days away (negative: past).
    public static Manuscript Revision(string title, int deadlineInDays, ManuscriptLocation location = ManuscriptLocation.Pipeline) =>
        Paper(title, PaperStage.Revision, location)
            .With(Submission(60, (EditorialDecision.MajorRevision, 30, deadlineInDays)));

    // Under review, submitted days ago, no decision.
    public static Manuscript Waiting(string title, int submittedDaysAgo, ManuscriptLocation location = ManuscriptLocation.Pipeline) =>
        Paper(title, PaperStage.UnderReview, location).With(Submission(submittedDaysAgo));

    // A draft whose latest submission was rejected days ago.
    public static Manuscript Rejected(string title, int rejectedDaysAgo, ManuscriptLocation location = ManuscriptLocation.Pipeline) =>
        Paper(title, PaperStage.Draft, location).With(Submission(rejectedDaysAgo + 40, (EditorialDecision.Rejected, rejectedDaysAgo, null)));

    // A draft with this many submissions, each rejected long ago.
    public static Manuscript RejectedTimes(string title, int rejections, ManuscriptLocation location = ManuscriptLocation.Pipeline, string journal = "Journal")
    {
        Manuscript manuscript = Paper(title, PaperStage.Draft, location, journal);
        for (int index = 0; index < rejections; index++)
        {
            int submitted = 400 - (index * 100);
            manuscript.Submissions.Add(Submission(submitted, (EditorialDecision.Rejected, submitted - 50, null)));
        }

        return manuscript;
    }
}

// A Board over a memory session, with its hand-fired search wait and its
// posted work run by hand.
internal sealed class BoardHarness
{
    public BoardHarness(IEnumerable<Manuscript> manuscripts, AppSettings? settings = null, AuthorLibraryData? authorLibrary = null, DateTime? today = null)
    {
        Session = new MemorySession(manuscripts, today ?? Papers.Today, settings, authorLibrary);
        Debouncer = new ManualDebouncer();
        Posts = new QueuedUiDispatcher();
        Board = new BoardViewModel(Session, Debouncer, Posts);
        Board.Render();
    }

    public MemorySession Session { get; }

    public ManualDebouncer Debouncer { get; }

    public QueuedUiDispatcher Posts { get; }

    public BoardViewModel Board { get; }

    public ShelfViewModel Pipeline => Board.Shelves[0];

    public ShelfViewModel Published => Board.Shelves[1];

    public ShelfViewModel FileDrawer => Board.Shelves[2];

    // Types a search and lets its wait end.
    public void Search(string text)
    {
        Board.SearchText = text;
        if (!Debouncer.Fire())
        {
            // The same text again starts no wait; render as a tick would.
            Board.Render();
        }
    }

    public ChipViewModel Chip(AttentionFilter filter) => Board.Chips.Single(chip => chip.Filter == filter);

    public CardViewModel Card(string title) =>
        Board.Shelves.SelectMany(shelf => shelf.Cards).Single(card => card.Title == title);

    public static List<string> Titles(ShelfViewModel shelf) => shelf.Cards.Select(card => card.Title).ToList();
}

// Every Board test checks, as it ends, that no default storage root answered
// (d1 1.3 and 6.1); the assembly's storage guard points them all at a
// temporary folder before any test runs.
public abstract class StorageCheckedTests
{
    private int _usesAtStart;

    [TestInitialize]
    public void RecordDefaultRootUses()
    {
        Assert.IsNotNull(StorageEnvironment.RootOverride, "The storage guard has set a temporary root before any test.");
        _usesAtStart = StorageEnvironment.DefaultRootUses;
    }

    [TestCleanup]
    public void NoDefaultRootWasUsed()
    {
        Assert.AreEqual(_usesAtStart, StorageEnvironment.DefaultRootUses,
            "A default storage root was resolved: the test may have reached the user's own library.");
        Assert.AreEqual(0, StorageEnvironment.DefaultRootUses, "No default storage root has been resolved in this run.");
    }
}
