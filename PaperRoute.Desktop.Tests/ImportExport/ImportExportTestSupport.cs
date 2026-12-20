using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.ImportExport;

// A library in memory for the Import & Export page: its archive work answers
// as a test says and is recorded, and its library work is held open while a
// test says so, raised as the real session raises it (StateChanged), so the
// shell's LibraryBusy follows it. Nothing is written.
internal sealed class ArchiveSession : ILibrarySession
{
    public ArchiveSession(LibraryKind kind = LibraryKind.Example, int manuscripts = 3)
    {
        Kind = kind;
        Library = [.. Enumerable.Range(1, manuscripts).Select(index => Papers.Paper("Paper " + index))];
    }

    public LibraryKind Kind { get; }

    public bool IsReadOnly { get; set; } = true;

    public DateTime Today => Papers.Today;

    public LibrarySnapshot? Snapshot => null;

    public List<Manuscript> Library { get; }

    public IReadOnlyList<Manuscript> Manuscripts => Library;

    public AuthorLibraryData? AuthorLibrary => null;

    public AuthorLibrarySearchIndex SearchIndex { get; } = new(null);

    public AppSettings Settings { get; } = new();

    public string StartupNotice => string.Empty;

    public event EventHandler? LibraryChanged;

    public event EventHandler? StateChanged;

    public bool IsWorking { get; private set; }

    public bool SaveFailed => false;

    public bool CanRestore => Kind is LibraryKind.Own or LibraryKind.Example;

    // What a library save answers, and how many were asked for.
    public SaveOutcome SaveAnswer { get; set; } = SaveOutcome.Saved(null);

    public int Saves { get; private set; }

    // What each piece of archive work answers.
    public ArchiveOutcome<string>? BackupAnswer { get; set; }

    public ArchiveOutcome<BackupInspection> InspectAnswer { get; set; } =
        ArchiveOutcome<BackupInspection>.Done(new BackupInspection { ManuscriptCount = 2, SubmissionCount = 4, ManagedFileCount = 1, AppVersion = "1.0.1" });

    public ArchiveOutcome<RestoreResult> RestoreAnswer { get; set; } =
        ArchiveOutcome<RestoreResult>.Done(new RestoreResult { ManuscriptCount = 2, EmergencyBackupPath = "backups/PaperRoute_PreRestore.zip" });

    // Every call, in order: "save", "backup <path>", "inspect <path>", "restore <path>", each with whether library work ran then.
    public List<string> Calls { get; } = [];

    public void SetWorking(bool working)
    {
        IsWorking = working;
        StateChanged?.Invoke(this, EventArgs.Empty);
    }

    public void RaiseChanged() => LibraryChanged?.Invoke(this, EventArgs.Empty);

    public Task<bool> LoadAsync(CancellationToken cancel) => Task.FromResult(true);

    public Task<bool> SaveSettingsAsync() => Task.FromResult(false);

    public Task<SaveOutcome> SaveAsync(CancellationToken cancel)
    {
        Saves++;
        Calls.Add("save" + Busy());
        return Task.FromResult(SaveAnswer);
    }

    public Task<ArchiveOutcome<string>> BackupAsync(string destinationZipPath, CancellationToken cancel)
    {
        Calls.Add("backup " + destinationZipPath + Busy());
        return Task.FromResult(BackupAnswer ?? ArchiveOutcome<string>.Done(destinationZipPath));
    }

    public Task<ArchiveOutcome<BackupInspection>> InspectBackupAsync(string backupZipPath, CancellationToken cancel)
    {
        Calls.Add("inspect " + backupZipPath + Busy());
        return Task.FromResult(InspectAnswer);
    }

    public Task<ArchiveOutcome<RestoreResult>> RestoreAsync(string backupZipPath, CancellationToken cancel)
    {
        Calls.Add("restore " + backupZipPath + Busy());
        return Task.FromResult(RestoreAnswer);
    }

    public bool WaitForWork() => false;

    public void Dispose()
    {
        LibraryChanged = null;
        StateChanged = null;
    }

    private string Busy() => IsWorking ? " while working" : string.Empty;
}

// The window's dialogs answered as a test says: the picked paths, and the
// confirmation's Yes with a typed word. Each is recorded as asked.
internal sealed class ScriptedDialogs : IWindowDialogs
{
    public string? Destination { get; set; } = "backups/chosen.zip";

    public string? BackupToRestore { get; set; } = "backups/chosen.zip";

    // What is typed in the confirmation's box before Yes; null presses No.
    public string? Typed { get; set; } = "RESTORE";

    // Runs while the confirmation shows, before it answers.
    public Action? WhileConfirming { get; set; }

    public List<string> SuggestedNames { get; } = [];

    public List<RestoreConfirmationViewModel> Confirmations { get; } = [];

    public int RestorePicks { get; private set; }

    public Task<string?> ChooseBackupDestinationAsync(string suggestedName)
    {
        SuggestedNames.Add(suggestedName);
        return Task.FromResult(Destination);
    }

    public Task<string?> ChooseBackupToRestoreAsync()
    {
        RestorePicks++;
        return Task.FromResult(BackupToRestore);
    }

    public Task<bool> ConfirmRestoreAsync(RestoreConfirmationViewModel confirmation)
    {
        Confirmations.Add(confirmation);
        WhileConfirming?.Invoke();
        if (Typed is null)
        {
            return Task.FromResult(false);
        }

        confirmation.TypedText = Typed;
        return Task.FromResult(confirmation.TryConfirm());
    }
}

// The status line, the notices shown in the strip and the window's dialogs, recorded.
internal sealed class DialogLog(IWindowDialogs dialogs) : IInteractions
{
    public List<string> Notices { get; } = [];

    public List<StandingNotice> Shown { get; } = [];

    public IWindowDialogs Dialogs { get; } = dialogs;

    public string Last => Notices.Count > 0 ? Notices[^1] : string.Empty;

    public void Notice(string text) => Notices.Add(text);

    public void Show(StandingNotice notice) => Shown.Add(notice);

    public void Withdraw(string key)
    {
    }
}

// The Import & Export page as the shell makes it: from the standard
// catalog's row, through a navigator over the session, after the Board.
internal sealed class ImportExportHarness
{
    public ImportExportHarness(ILibrarySession session, IWindowDialogs? dialogs = null)
    {
        Session = session;
        Dialogs = dialogs ?? new ScriptedDialogs();
        Log = new DialogLog(Dialogs);
        Navigator = new Navigator(PageCatalog.Standard, session, Log, Dispatcher, new ManualDebouncer());
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The Board did not show.");
        Assert.IsTrue(Navigator.GoAsync(new PageRequest(PageKey.ImportExport)).GetAwaiter().GetResult(), "Import & Export did not show.");
        Page = Navigator.CurrentPage as ImportExportViewModel
            ?? throw new AssertFailedException($"The catalog made {Navigator.CurrentPage?.GetType().Name}, not the Import & Export page.");
    }

    public ILibrarySession Session { get; }

    public IWindowDialogs Dialogs { get; }

    public DialogLog Log { get; }

    public QueuedUiDispatcher Dispatcher { get; } = new();

    public Navigator Navigator { get; }

    public ImportExportViewModel Page { get; }
}

// The page made over a library, shown, as the surface catalog makes it.
internal static class ImportExportSurfaces
{
    public static ImportExportViewModel Model(ILibrarySession session)
    {
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        var page = new ImportExportViewModel(navigator.Services);
        page.Shown(new PageRequest(PageKey.ImportExport));
        return page;
    }

    public static Desktop.ImportExport.ImportExportView View(ILibrarySession? session) =>
        new() { DataContext = Model(session ?? throw new InvalidOperationException("The Import & Export page needs a library.")) };
}
