using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Shell;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Reminders;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Reminders;

// A person's own library held in memory under a fixed day, whose settings
// save answers as a test says and records the day each save found. Nothing
// is written. Its busy flag is raised as the real session raises it
// (StateChanged), so the shell's LibraryBusy and the navigator follow it.
internal sealed class ReminderSession : ILibrarySession
{
    public ReminderSession(IEnumerable<Manuscript> manuscripts, AppSettings settings)
    {
        Library = [.. manuscripts];
        Settings = settings;
    }

    public List<Manuscript> Library { get; }

    public LibraryKind Kind => LibraryKind.Own;

    public bool IsReadOnly { get; set; }

    public DateTime Today { get; set; } = ReminderPapers.Today;

    public LibrarySnapshot? Snapshot => null;

    public IReadOnlyList<Manuscript> Manuscripts => Library;

    public AuthorLibraryData? AuthorLibrary => null;

    public AuthorLibrarySearchIndex SearchIndex { get; } = new(null);

    public AppSettings Settings { get; set; }

    public string StartupNotice => string.Empty;

    // What SaveSettingsAsync answers when the kind may save.
    public bool SaveAnswer { get; set; } = true;

    // What SaveSettingsAsync throws at once, as the real session lets through
    // a fault that is not an IOException or UnauthorizedAccessException.
    public Exception? SaveFault { get; set; }

    // The day recorded in the settings as each save found it.
    public List<DateTime?> Saves { get; } = [];

    public event EventHandler? LibraryChanged;

    public event EventHandler? StateChanged;

    public bool IsWorking { get; private set; }

    public bool SaveFailed => false;

    public void SetWorking(bool working)
    {
        IsWorking = working;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public Task<bool> SaveSettingsAsync()
    {
        if (IsReadOnly)
        {
            return Task.FromResult(false);
        }

        Saves.Add(Settings.LastReminderNotificationDate);
        if (SaveFault is { } fault)
        {
            throw fault;
        }

        return Task.FromResult(SaveAnswer);
    }

    public Task<bool> LoadAsync(CancellationToken cancel)
    {
        LibraryChanged?.Invoke(this, EventArgs.Empty);
        return Task.FromResult(true);
    }

    public Task<SaveOutcome> SaveAsync(CancellationToken cancel) => Task.FromResult(SaveOutcome.Refused);

    public bool WaitForWork() => false;

    public void Dispose()
    {
        LibraryChanged = null;
        StateChanged = null;
    }
}

// A system notification that records each call and answers as a test says.
internal sealed class RecordingNotifier : INotifier
{
    public bool Answer { get; set; } = true;

    public List<(string Title, string Message)> Calls { get; } = [];

    // What TryShow throws after recording the call.
    public Exception? Fault { get; set; }

    public bool TryShow(string title, string message)
    {
        Calls.Add((title, message));
        if (Fault is { } fault)
        {
            throw fault;
        }

        return Answer;
    }
}

// Manuscripts with reminders around a fixed day: one overdue, one due that
// day, one in two days, one in five days, and one done that day, which is
// never due.
internal static class ReminderPapers
{
    public static readonly DateTime Today = new(2026, 8, 21);

    // 1.0.x's words for them with three days ahead (the default), as
    // ReminderService.CreateNotificationSummary gives them.
    public const string ThreeDaysWords = "1 overdue, 1 due today, 1 upcoming within 3 days. Open Deadlines in PaperRoute for details.";

    public static Manuscript Paper(string title = "Notification Paper", params (string Title, int InDays, bool Done)[] reminders)
    {
        var paper = new Manuscript { Title = title };
        foreach ((string name, int inDays, bool done) in reminders)
        {
            paper.Reminders.Add(new ManuscriptReminder { Title = name, DueDate = Today.AddDays(inDays), IsCompleted = done, CompletedDate = done ? Today : null });
        }

        return paper;
    }

    public static Manuscript Due() => Paper(
        "Notification Paper",
        ("Overdue", -1, false),
        ("Today", 0, false),
        ("Soon", 2, false),
        ("Later", 5, false),
        ("Finished", 0, true));

    // Turned on, three days ahead, never shown: what a 1.0.x person who
    // turned the reminder on has.
    public static AppSettings On(int daysAhead = 3, DateTime? lastShown = null) => new()
    {
        ReminderNotificationsEnabled = true,
        ReminderNotificationDaysAhead = daysAhead,
        LastReminderNotificationDate = lastShown,
    };
}

// The shell's services over a library, as the shell makes them: notices kept
// for the test to read, and the standard catalog's pages, the Board shown.
internal sealed class ReminderHarness
{
    public ReminderHarness(ILibrarySession session)
    {
        Session = session;
        Navigator = new Navigator(PageCatalog.Standard, session, Notices, new QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(Navigator.GoAsync(PageRequest.ForPage(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
    }

    public ILibrarySession Session { get; }

    public NoticeLog Notices { get; } = new();

    public Navigator Navigator { get; }

    public ShellServices Services => Navigator.Services;
}

// The start-up reminder in the window's notice strip over a library (the
// harness's catalog: Window/Main/StartReminder), with the words for what is
// due there: the example's start never reminds (WindowStartup), so the
// notice is shown as the start shows it.
internal static class StartReminderSurfaces
{
    public static NoticeStripView Strip(ILibrarySession session)
    {
        ShellViewModel shell = App.CreateShell(session);
        string summary = StartReminder.SummaryFor(session) ?? throw new InvalidOperationException("Nothing is due in the library.");
        _ = new StartReminder(shell.Services).Show(summary);
        return new NoticeStripView { DataContext = shell.NoticeStrip };
    }
}
