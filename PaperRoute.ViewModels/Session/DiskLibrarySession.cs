using System.Globalization;
using System.Text.Json;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Platform;
using PaperRoute.ViewModels.Settings.About;
using PaperRoute.ViewModels.Startup;
using PaperRoute.ViewModels.Startup.OwnLibrary;
using PaperRoute.ViewModels.Updates;

namespace PaperRoute.ViewModels.Session;

// The one ILibrarySession: a library read from explicit folders (d1 3.1).
// Every folder is given; nothing here resolves a default storage root, so a
// session over a test's temporary folder can never reach the user's library.
// It is also the manuscript page's store (IManuscriptStore; build 9's
// design 2.5): the page's save, retry and delete are library work under the
// same one state as the library save.
public sealed class DiskLibrarySession : ILibrarySession, IManuscriptStore
{
    // The kinds of library that may be saved (shell design 2.6), by a list of
    // those that may, never of those that may not: a kind added later refuses
    // every save until it is added here on purpose. The example lives in a
    // temporary session folder that is deleted at the end; a snapshot writes
    // nothing. The person's own library (start-up design W1a) is not on the
    // list: it saves through its one guard switch, lifted for
    // 1.1.0-preview.1 (OwnLibraryGuard.SavesThePersonsLibrary, PREVIEW1).
    private static readonly LibraryKind[] s_kindsThatMaySave = [LibraryKind.Example];

    private readonly string _dataDirectory;
    private readonly string _managedDirectory;
    private readonly string _settingsDirectory;

    // Whether this session made, or found already made, this version's one
    // backup of a person's own library before its first save to it
    // (FirstSaveBackup, PREVIEW1). Set on the worker, by one write at a time.
    private bool _firstSaveBackupDone;

    // Work done once, off the interface thread, before the first read: the
    // example's seed (TrialStartup). Null when there is none, or once done.
    private Action? _prepare;

    // One piece of library work at a time. _loading is true from the start of
    // a load until it has published on the caller's context; _worker is the
    // last worker task, a load's or a save's, which WaitForWork waits on.
    private readonly object _work = new();
    private bool _loading;
    private Task? _worker;

    // True from the start of a write (the library save, a page save or a
    // delete) until it has published on the caller's context (IsWorking).
    private bool _saving;

    // The library save whose end has not run (SaveAsync's worker): set
    // beside _worker as the save starts, and cleared under _work by whichever
    // end runs first, the save's own on the caller's context or the
    // shutdown's (FinishWorkForShutdown). The other end then does nothing.
    private Task<string>? _librarySave;

    // The repository whose load gave _manuscripts, kept so a save goes through
    // it (shell design 2.6 rule 2, critic M5): only that instance knows which
    // managed folders the library referenced. Null before a load, and after a
    // load that could not read the library, so nothing saves over a library
    // file that could not be read.
    private ManuscriptRepository? _repository;

    // The settings service whose Load gave Settings, kept so a save goes
    // through it (shell design 2.5, critic M5): only that instance knows that
    // settings.json could not be read and must be set aside. Null before a
    // load, and after a load whose settings read failed.
    private AppSettingsService? _settingsService;

    // A settings save asked for while a load runs, written once when it ends.
    private TaskCompletionSource<bool>? _heldSettingsSave;

    private IReadOnlyList<Manuscript> _manuscripts = [];
    private bool _disposed;

    public DiskLibrarySession(
        string dataDirectory,
        string managedDirectory,
        string settingsDirectory,
        LibraryKind kind,
        DateTime today)
        : this(dataDirectory, managedDirectory, settingsDirectory, RefuseOwn(kind), today, prepare: null, snapshot: null)
    {
        if (kind == LibraryKind.Snapshot)
        {
            throw new ArgumentException("A snapshot session is made over its copy (the SnapshotCopy constructor).", nameof(kind));
        }
    }

    // A person's own library, the one a plain start opens (start-up design
    // 2.4 step 12 and 2.6; build 6 W1a), in the folders the core's resolvers
    // name, as today's Form1 reads them (StorageLocations: the data folder
    // and the settings in the data root, and the managed library). Only with
    // the proof tokens: this copy's hold on that data root (single instance,
    // shared with PaperRoute 1.0.x on Windows) and a storage step that passed
    // in this process (StorageReady, which only StorageStep makes). It loads
    // as today's Form1 does, with the load's own repairs, and saves since its
    // guard was lifted for the Preview (OwnLibraryGuard).
    public static DiskLibrarySession OpenOwn(IInstanceHold hold, StorageReady ready, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(ready);
        return OpenOwn(hold, ready, StorageMigrationService.CurrentDataRoot(), StorageMigrationService.CurrentManagedLibraryRoot(), today,
            confineToTemporaryFolder: false);
    }

    // The same over folders the caller names (tests: a copy in the temporary
    // folder). With confineToTemporaryFolder the session is held to the
    // temporary folder, as every other kind is, so a test's own session can
    // never reach a folder outside it.
    internal static DiskLibrarySession OpenOwn(
        IInstanceHold hold,
        StorageReady ready,
        string dataRoot,
        string managedRoot,
        DateTime today,
        bool confineToTemporaryFolder)
    {
        ArgumentNullException.ThrowIfNull(hold);
        ArgumentNullException.ThrowIfNull(ready);
        if (s_coreSchema != OwnLibraryGuard.SchemaOf1_0)
        {
            throw new InvalidOperationException(OwnLibraryGuard.SchemaPinMessage);
        }

        if (!SameFolder(hold.DataRoot, dataRoot))
        {
            throw new ArgumentException("This copy's hold is on another library: a person's own library opens only with its own hold.", nameof(hold));
        }

        return new DiskLibrarySession(
            Path.Combine(dataRoot, "data"),
            managedRoot,
            dataRoot,
            LibraryKind.Own,
            today,
            prepare: null,
            snapshot: null,
            ownConfinedToTemporaryFolder: confineToTemporaryFolder);
    }

    // The schema the storage step brings a library to, read once: an own
    // library opens only while it is PaperRoute 1.0's, which 1.0.x can still
    // open (OwnLibraryGuard.SchemaOf1_0). Read into a field so the check is
    // made, not folded away.
    private static readonly int s_coreSchema = StorageMigrationService.CurrentSchemaVersion;

    private static LibraryKind RefuseOwn(LibraryKind kind) => kind == LibraryKind.Own
        ? throw new ArgumentException("A person's own library is opened only with its hold and a passed storage step (OpenOwn).", nameof(kind))
        : kind;

    private static bool SameFolder(string first, string second) =>
        !string.IsNullOrWhiteSpace(first) && !string.IsNullOrWhiteSpace(second) &&
        string.Equals(
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(first)),
            Path.TrimEndingDirectorySeparator(Path.GetFullPath(second)),
            ManuscriptPipeline.PathComparison.Comparison);

    // A snapshot over a copy already made (ReadOnlySnapshot.Copy): the copy's
    // own folder is read, never the folder it was copied from.
    public DiskLibrarySession(
        SnapshotCopy copy,
        string managedDirectory,
        DateTime today)
        : this(
            Path.Combine((copy ?? throw new ArgumentNullException(nameof(copy))).DestinationFolder, ReadOnlySnapshot.DataFolderName),
            managedDirectory,
            copy.DestinationFolder,
            LibraryKind.Snapshot,
            today,
            prepare: null,
            snapshot: new LibrarySnapshot(copy))
    {
    }

    internal DiskLibrarySession(
        string dataDirectory,
        string managedDirectory,
        string settingsDirectory,
        LibraryKind kind,
        DateTime today,
        Action? prepare,
        LibrarySnapshot? snapshot,
        bool ownConfinedToTemporaryFolder = false)
    {
        // The person's own folders lie outside the temporary folder; every
        // other kind, and an own session a test confined, is held inside it.
        bool confined = kind != LibraryKind.Own || ownConfinedToTemporaryFolder;
        _dataDirectory = FullPath(dataDirectory, nameof(dataDirectory), confined);
        _managedDirectory = FullPath(managedDirectory, nameof(managedDirectory), confined);
        _settingsDirectory = FullPath(settingsDirectory, nameof(settingsDirectory), confined);
        if ((kind == LibraryKind.Snapshot) != (snapshot is not null))
        {
            throw new ArgumentException("A snapshot session, and only one, names the folder it copies.", nameof(snapshot));
        }

        if (ownConfinedToTemporaryFolder && kind != LibraryKind.Own)
        {
            throw new ArgumentException("Only an own session is confined on request; every other kind always is.", nameof(ownConfinedToTemporaryFolder));
        }

        Kind = kind;
        Today = today.Date;
        _prepare = prepare;
        Snapshot = snapshot;
    }

    public LibraryKind Kind { get; }

    // The library's data folder (manuscripts.json and the rest), whose
    // recovery folder holds the drafts: the one RecoveryDrafts of the shell
    // is made over it (App.CreateShell; ShellServices.Recovery).
    public string DataFolder => _dataDirectory;

    public bool IsReadOnly => IsReadOnlyKind(Kind);

    // Why the last load could not open the library, as today's load says it
    // in the startup-failure window (Form1.vb:1412-1453, 1506-1541), or null.
    // A person's start shows that window in place of an empty Board (build 6
    // W1a); over a window already open (a snapshot's) the shell shows the
    // recovery panel (#421, build 6, LOADFAIL). A manuscripts file that
    // cannot be read is a failure for every kind; an author library that
    // cannot be read only for a person's own, and the example and a snapshot
    // go on without one, as before.
    public StartupFailure? LoadFailure { get; private set; }

    // == A library that could not be read (#421, build 6, LOADFAIL): ReadFailed ==
    public event EventHandler<StartupFailure>? ReadFailed;

    public IReadOnlyList<LibraryWarning> LoadWarnings { get; private set; } = [];

    public event EventHandler<LibraryWarning>? ReadWarned;

    public bool IsWorking
    {
        get
        {
            lock (_work)
            {
                return _saving;
            }
        }
    }

    public bool SaveFailed { get; private set; }

    // == Settings that could not be read (#435, build 20, SETTINGSONLINE) ==
    public bool SettingsWereUnreadable => _settingsService is { LoadFailed: true };

    // Tests only: run on the worker's thread at the start of each piece of
    // library work, a load or a save, so a test can hold one there.
    internal Action? WorkerStarting { get; set; }

    // Whether a kind of library cannot be saved: every kind not on the list,
    // and the person's own library while its guard is down (lifted for
    // 1.1.0-preview.1, so an own library saves).
    internal static bool IsReadOnlyKind(LibraryKind kind) => kind == LibraryKind.Own
        ? !OwnLibraryGuard.SavesThePersonsLibrary
        : !s_kindsThatMaySave.Contains(kind);

    public DateTime Today { get; }

    public LibrarySnapshot? Snapshot { get; }

    public IReadOnlyList<Manuscript> Manuscripts => _manuscripts;

    public AuthorLibraryData? AuthorLibrary { get; private set; }

    public AuthorLibrarySearchIndex SearchIndex { get; private set; } = new(null);

    public AppSettings Settings { get; private set; } = new();

    public string StartupNotice { get; private set; } = string.Empty;

    public event EventHandler? LibraryChanged;

    public event EventHandler? StateChanged;

    public async Task<bool> LoadAsync(CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);

        // Off the interface thread (d1 3.4); the await comes back on the
        // caller's context, where the results are published.
        Task<LoadResult> worker;
        lock (_work)
        {
            if (_loading || _saving)
            {
                return false;
            }

            _loading = true;
            worker = Task.Run(() => Read(cancel), cancel);
            _worker = worker;
        }

        try
        {
            LoadResult result = await worker;

            _manuscripts = result.Manuscripts;
            _repository = result.Repository;
            AuthorLibrary = result.AuthorLibrary;
            SearchIndex = new AuthorLibrarySearchIndex(result.AuthorLibrary);
            Settings = result.Settings;
            _settingsService = result.SettingsService;
            StartupNotice = result.Notice;
            LoadFailure = result.Failure;
            LoadWarnings = result.Warnings ?? [];
            LibraryChanged?.Invoke(this, EventArgs.Empty);
            return true;
        }
        finally
        {
            TaskCompletionSource<bool>? held;
            lock (_work)
            {
                _loading = false;
                held = _heldSettingsSave;
                _heldSettingsSave = null;
            }

            // On the caller's context, as every settings save is. A fault
            // WriteSettings does not catch goes to the held callers, so none
            // waits forever and the load's own outcome is not hidden.
            if (held is not null)
            {
                try
                {
                    held.SetResult(WriteSettings());
                }
                catch (Exception ex)
                {
                    held.SetException(ex);
                }
            }
        }
    }

    public Task<bool> SaveSettingsAsync()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        if (IsReadOnly)
        {
            // A kind that cannot be saved writes nothing, its settings
            // included: a snapshot, and any kind not allowed to save.
            return Task.FromResult(false);
        }

        lock (_work)
        {
            if (_loading)
            {
                _heldSettingsSave ??= new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
                return _heldSettingsSave.Task;
            }
        }

        return Task.FromResult(WriteSettings());
    }

    private bool WriteSettings()
    {
        AppSettingsService? service = _settingsService;
        if (service is null || IsReadOnly)
        {
            return false;
        }

        try
        {
            // One of lock 3's allowed writes (d1 1.3; shell design 2.5): the
            // settings, through the service that loaded them, into the
            // settings folder this session was given, for a kind that may
            // save: inside the temporary folder, or the person's own (OpenOwn).
#pragma warning disable RS0030
            service.Save(Settings);
#pragma warning restore RS0030
            return true;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return false;
        }
    }

    public async Task<SaveOutcome> SaveAsync(CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancel.ThrowIfCancellationRequested();

        Task<string>? worker = StartWrite<string>(repository =>
        {
            List<Manuscript> library = [.. _manuscripts];
            return () => SaveLibrary(repository, library);
        });
        if (worker is null)
        {
            return SaveOutcome.Refused;
        }

        lock (_work)
        {
            _librarySave = worker;
        }

        // Today's save catches every exception (Form1.vb:1643); FinishWrite
        // lets out-of-memory through, as the load does (IsReadFailure), so the
        // process does not carry on as if the save had merely failed. A
        // failure sets SaveFailed; only a good save clears it. A save the
        // shutdown has ended (FinishWorkForShutdown) publishes nothing here
        // and gives the worker's own outcome.
        SaveOutcome? outcome = await FinishWrite<string, SaveOutcome?>(
            worker,
            null,
            warning =>
            {
                SaveFailed = false;
                return SaveOutcome.Saved(warning);
            },
            ex =>
            {
                SaveFailed = true;
                return SaveOutcome.Failed(ex.Message);
            },
            librarySave: worker);
        return outcome ?? OutcomeOf(worker) ?? SaveOutcome.Refused;
    }

    // The manuscript page's way to the disk (build 9's design, 2.2 and 2.5;
    // IManuscriptStore). Only the kinds that may save can: CanSave is the
    // same list as IsReadOnly, so a snapshot, and any kind added later until
    // it is allowed on purpose, refuses every page write (the author write
    // and Delete included), as start-up's W1a guard "a session that cannot
    // save" requires.
    public bool CanSave => !IsReadOnly;

    // The session's one state, seen from the page: a library save, a page
    // save, a delete, a backup, a backup's inspection or a restore runs
    // (IsWorking). After a restore has gone through, the session writes
    // nothing more until PaperRoute restarts (RestoreAsync, #434).
    public bool IsBusy => IsWorking;

    // The #113 flag of the whole library: SaveFailed.
    public bool LastLibrarySaveFailed => SaveFailed;

    // The page's name for StateChanged: one event, raised as a write starts
    // and once it has ended.
    public event EventHandler? SaveStateChanged
    {
        add => StateChanged += value;
        remove => StateChanged -= value;
    }

    public Manuscript? Find(Guid id) => _manuscripts.FirstOrDefault(manuscript => manuscript.Id == id);

    // A fresh read of the author file, which the caller then owns. Throws
    // InvalidDataException on a file that cannot be read. Callers must not
    // call it while IsBusy: Load can write (it creates the data folder and,
    // after a damaged authors.json, copies authors.bak back and moves the
    // damaged file to data/recovery), and every writer of authors.json goes
    // through the one state (the page design's duty (b)). It has no check of
    // its own; the page keeps the rule: it reads the file at Discard, which is
    // disabled while the page saves, and as it opens, which must not happen
    // while library work runs (2.5 step 1: the shell refuses page changes
    // meanwhile). Nothing opens a page over this session before V1a, which
    // must have that refusal in place.
    public AuthorLibraryData ReadAuthorLibrary()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        try
        {
            return ReadAuthors(new AuthorLibraryRepository(_dataDirectory));
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // == A library that could not be read (#421, build 6, LOADFAIL) ==
            // Today's window over the main one, with nothing offered once
            // start-up is over (Form1.vb:1506-1541): the shell shows the
            // recovery panel, and the page that asked goes on as it did.
            string file = Path.Combine(_dataDirectory, AuthorsFileName);
            ReadFailed?.Invoke(this, StartupFailure.IsInUse(ex)
                ? StartupFailure.ForLibraryInUse(ex, file)
                : StartupFailure.ForAuthorLibrary(ex, file, offersRestore: false));
            if (ex is InvalidDataException)
            {
                throw;
            }

            // The one exception IManuscriptStore names, which the page
            // catches: a file another program holds, or one that may not be
            // read, reaches the page as a file that cannot be read, never as
            // an unexpected error.
            throw new InvalidDataException(ex.Message, ex);
        }
    }

    // A read of the author file after the load, which says so when the core
    // opened its previous save instead (Form1.vb:1470-1500).
    private AuthorLibraryData ReadAuthors(AuthorLibraryRepository authors)
    {
        AuthorLibraryData read = authors.Load();
        if (authors.LastLoadRecoveredFromBackup)
        {
            ReadWarned?.Invoke(this, AuthorsWarning(authors));
        }

        return read;
    }

    private LibraryWarning AuthorsWarning(AuthorLibraryRepository authors) =>
        LibraryWarning.ForAuthors(KeptHere(authors.LastRecoveryPreservedFilePath));

    // Where a file that could not be read was kept; empty for a snapshot,
    // whose copy is deleted when PaperRoute closes.
    private string KeptHere(string path) => Kind == LibraryKind.Snapshot ? string.Empty : path;

    // The page's save (2.5, session steps 1 to 6): refused, writing nothing,
    // while a load or another write runs, for a kind that cannot save, and
    // before a load has read the library. On a worker: the author file first,
    // and only when the delta is not empty, the delta added onto a fresh read
    // of it; then the library, through the repository that loaded it, with
    // the candidate in the original's place (or after the last record when the
    // library lacks it). Memory changes only on the caller's context, once
    // the worker has ended: after both writes, the candidate is copied into
    // the session's record and SaveFailed clears; after a failure, the records
    // stay as they were and SaveFailed stays as it was (D-8), and if the
    // author file was written the session's author library is the one
    // written and the result says so.
    public async Task<ManuscriptSaveResult> SaveManuscriptAsync(Manuscript candidate, LibraryChanges delta, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(delta);
        cancel.ThrowIfCancellationRequested();

        Task<PageWrite>? worker = StartWrite<PageWrite>(repository =>
        {
            List<Manuscript> library = [.. _manuscripts];
            int at = library.FindIndex(manuscript => manuscript.Id == candidate.Id);
            if (at >= 0)
            {
                library[at] = candidate;
            }
            else
            {
                library.Add(candidate);
            }

            LibraryChanges? added = delta.IsEmpty ? null : Copied(delta);
            return () => WritePage(repository, library, added);
        });
        if (worker is null)
        {
            return ManuscriptSaveResult.Refused;
        }

        return await FinishWrite(worker, ManuscriptSaveResult.Refused, written =>
        {
            if (!written.Saved)
            {
                return Failed(written);
            }

            KeepAuthors(written);
            Manuscript? original = Find(candidate.Id);
            if (original is null)
            {
                _manuscripts = [.. _manuscripts, candidate];
            }
            else
            {
                ManuscriptCommit.CopyInto(candidate, original);
            }

            SaveFailed = false;
            return ManuscriptSaveResult.SavedWith(written.Warning);
        });
    }

    // "Save tries again" with nothing unsaved on the page: the library save
    // itself (SaveAsync), so a failure keeps SaveFailed set. A save that went
    // through keeps its warning.
    public async Task<ManuscriptSaveResult> RetryLibrarySaveAsync(CancellationToken cancel)
    {
        SaveOutcome outcome = await SaveAsync(cancel);
        return outcome.Kind switch
        {
            SaveOutcomeKind.Saved => ManuscriptSaveResult.SavedWith(outcome.Warning),
            SaveOutcomeKind.Failed => ManuscriptSaveResult.Failed(MessageOf(outcome.Message), authorLibraryWritten: false),
            _ => ManuscriptSaveResult.Refused,
        };
    }

    // Delete Manuscript (D6): the library written without the record first;
    // the record leaves memory only after that write succeeded. Refused, with
    // nothing written, when the library does not hold the record, and as a
    // page save is. A failure keeps the record and leaves SaveFailed as it
    // was; a delete that wrote the library clears it.
    public async Task<ManuscriptSaveResult> DeleteManuscriptAsync(Guid id, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancel.ThrowIfCancellationRequested();

        List<Manuscript>? without = null;
        Task<PageWrite>? worker = StartWrite<PageWrite>(repository =>
        {
            if (!_manuscripts.Any(manuscript => manuscript.Id == id))
            {
                return null;
            }

            List<Manuscript> library = [.. _manuscripts.Where(manuscript => manuscript.Id != id)];
            without = library;
            return () => WritePage(repository, library, added: null);
        });
        if (worker is null || without is not { } remaining)
        {
            return ManuscriptSaveResult.Refused;
        }

        return await FinishWrite(worker, ManuscriptSaveResult.Refused, written =>
        {
            if (!written.Saved)
            {
                return Failed(written);
            }

            _manuscripts = remaining;
            SaveFailed = false;
            return ManuscriptSaveResult.SavedWith(written.Warning);
        });
    }

    // == Deleting a manuscript record (#423, build 8, CARDMENU) ==
    // Delete... on a card (ILibrarySession): as DeleteManuscriptAsync, but by
    // the record's reference, so only that record leaves the library, the
    // file and memory, whatever other record shares its Id (board design
    // 2.3, M2).
    public async Task<ManuscriptSaveResult> DeleteManuscriptRecordAsync(Manuscript record, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(record);
        cancel.ThrowIfCancellationRequested();

        List<Manuscript>? without = null;
        Task<PageWrite>? worker = StartWrite<PageWrite>(repository =>
        {
            if (!_manuscripts.Any(manuscript => ReferenceEquals(manuscript, record)))
            {
                return null;
            }

            List<Manuscript> library = [.. _manuscripts.Where(manuscript => !ReferenceEquals(manuscript, record))];
            without = library;
            return () => WritePage(repository, library, added: null);
        });
        if (worker is null || without is not { } remaining)
        {
            return ManuscriptSaveResult.Refused;
        }

        return await FinishWrite(worker, ManuscriptSaveResult.Refused, written =>
        {
            if (!written.Saved)
            {
                return Failed(written);
            }

            _manuscripts = remaining;
            SaveFailed = false;
            return ManuscriptSaveResult.SavedWith(written.Warning);
        });
    }

    // Starts a piece of library work that writes, under the one state
    // (IsWorking, StateChanged): refused at once, with nothing written and
    // nothing raised, for a kind that cannot save, before a load has read the
    // library or after one that could not (a library that could not be read
    // is never saved over), while a load or another write runs, and when
    // prepare has nothing to write (null). Otherwise prepare runs on the
    // caller's thread under the lock, copying what the worker will write, and
    // the work runs off the interface thread, as today's save runs on a
    // worker (Form1.LibraryWork.vb:89-99). Null when refused.
    private Task<T>? StartWrite<T>(Func<ManuscriptRepository, Func<T>?> prepare)
    {
        lock (_work)
        {
            if (IsReadOnly || _repository is null || _loading || _saving)
            {
                return null;
            }

            Func<T>? work = prepare(_repository);
            if (work is null)
            {
                return null;
            }

            _saving = true;
            Task<T> worker = Task.Run(() =>
            {
                WorkerStarting?.Invoke();
                return work();
            });
            _worker = worker;
            return worker;
        }
    }

    // Ends a write started by StartWrite, back on the caller's context. A
    // subscriber that throws as the write starts does not end it: the finally
    // waits for the worker and ends the write as usual (EndWork), and the
    // exception then leaves the call. Only what the worker threw reaches
    // failed (out-of-memory never does), so a subscriber's exception neither
    // sets nor clears SaveFailed. Without failed, what the worker threw leaves
    // the call once the write has ended. For the library save (librarySave,
    // its worker), the end runs only if the shutdown has not ended the save
    // first (FinishWorkForShutdown); otherwise it publishes nothing, raises
    // nothing and gives unfinished.
    private async Task<TOutcome> FinishWrite<T, TOutcome>(
        Task<T> worker,
        TOutcome unfinished,
        Func<T, TOutcome> succeeded,
        Func<Exception, TOutcome>? failed = null,
        Task? librarySave = null)
    {
        TOutcome outcome = unfinished;
        try
        {
            StateChanged?.Invoke(this, EventArgs.Empty);
        }
        finally
        {
            Action publish = () => { };
            try
            {
                T result = await worker;
                publish = () => outcome = succeeded(result);
            }
            catch (Exception ex) when (failed is { } fail && ex is not OutOfMemoryException)
            {
                publish = () => outcome = fail(ex);
            }
            finally
            {
                EndWork(publish, librarySave);
            }
        }

        return outcome;
    }

    // Ends a write once its worker has ended, on the caller's context: what
    // the write changes in memory, then IsWorking false, then StateChanged and
    // LibraryChanged. LibraryChanged is raised even when a subscriber of
    // StateChanged throws, so a render the Board held during the write is not
    // lost. A library save the shutdown has already ended (librarySave no
    // longer the save whose end has not run) is not ended again: nothing is
    // published or raised, so a later save's state is never undone.
    private void EndWork(Action publish, Task? librarySave = null)
    {
        if (librarySave is not null)
        {
            lock (_work)
            {
                if (!ReferenceEquals(_librarySave, librarySave))
                {
                    return;
                }

                _librarySave = null;
            }
        }

        try
        {
            publish();
        }
        finally
        {
            lock (_work)
            {
                _saving = false;
            }

            try
            {
                StateChanged?.Invoke(this, EventArgs.Empty);
            }
            finally
            {
                LibraryChanged?.Invoke(this, EventArgs.Empty);
            }
        }
    }

    // The library write, on the worker: the list the caller's context copied,
    // through the repository that loaded it. Returns the repository's warning
    // of folders a file in use kept in place.
    private string SaveLibrary(ManuscriptRepository repository, List<Manuscript> library)
    {
        BeforeLibraryWrite();

        // Lock 3's library write (shell design 2.6 rule 9): only for a kind
        // that may save, into the data and managed folders this session was
        // given: inside the temporary folder, or the person's own (OpenOwn).
#pragma warning disable RS0030
        repository.Save(library);
#pragma warning restore RS0030
        return repository.LastSaveWarning ?? string.Empty;
    }

    // A page save or a delete, on the worker (2.5, steps 3 and 4). Each file
    // alone is written atomically; no call writes both as one step, so the
    // author file goes first: a library on disk then never names a person
    // missing on disk, and a failure between the two leaves only records no
    // manuscript on disk names (today's order, EditManuscriptForm.vb:4653-4667).
    // What a write throws comes back as the result, with the author library
    // written if it was; out-of-memory goes through. A library write that went
    // through brings back the repository's warning (SaveLibrary).
    private PageWrite WritePage(ManuscriptRepository repository, List<Manuscript> library, LibraryChanges? added)
    {
        AuthorLibraryData? authors = null;
        if (added is not null)
        {
            try
            {
                authors = WriteAuthors(added);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                return new PageWrite(false, MessageOf(ex.Message), null, string.Empty);
            }
        }

        try
        {
            string warning = SaveLibrary(repository, library);
            return new PageWrite(true, string.Empty, authors, warning);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new PageWrite(false, MessageOf(ex.Message), authors, string.Empty);
        }
    }

    // The delta onto a fresh read of the author file, written back (2.5 step
    // 3). Load throws on a file it cannot read, so the delta is never written
    // over a damaged file as if it were empty; the page's own records are
    // added only where the file lacks their id, so another writer's record is
    // never dropped, journals included.
    private AuthorLibraryData WriteAuthors(LibraryChanges added)
    {
        BeforeLibraryWrite();

        var authors = new AuthorLibraryRepository(_dataDirectory);
        AuthorLibraryData onDisk = ReadAuthors(authors);
        added.ApplyTo(onDisk);

        // The author file's one write (build 9's design 2.5 step 3): only for
        // a kind that may save, into the data folder this session was given:
        // inside the temporary folder, or the person's own (OpenOwn).
#pragma warning disable RS0030
        authors.Save(onDisk);
#pragma warning restore RS0030
        return onDisk;
    }

    // A failed page write, on the caller's context: the author file may have
    // been written first (2.5 step 6).
    private ManuscriptSaveResult Failed(PageWrite written)
    {
        KeepAuthors(written);
        return ManuscriptSaveResult.Failed(written.Message, written.Authors is not null);
    }

    // When a page write wrote the author file, the session's author library
    // becomes the one written, whether the library write after it succeeded
    // (2.5 step 5) or failed (step 6).
    private void KeepAuthors(PageWrite written)
    {
        if (written.Authors is not null)
        {
            AuthorLibrary = written.Authors;
            SearchIndex = new AuthorLibrarySearchIndex(written.Authors);
        }
    }

    // The delta's records copied on the caller's context, so the worker's
    // write, which normalises what it writes in place, never touches the
    // page's own objects.
    private static LibraryChanges Copied(LibraryChanges delta)
    {
        var copy = new LibraryChanges();
        copy.Authors.AddRange(Cloned(delta.Authors));
        copy.Affiliations.AddRange(Cloned(delta.Affiliations));
        copy.Journals.AddRange(Cloned(delta.Journals));
        copy.TagColors.AddRange(Cloned(delta.TagColors));
        return copy;
    }

    private static List<T> Cloned<T>(List<T> records) =>
        JsonSerializer.Deserialize<List<T>>(JsonSerializer.Serialize(records)) ?? [];

    private static string MessageOf(string message) =>
        string.IsNullOrWhiteSpace(message) ? "The library could not be saved." : message;

    public bool WaitForWork()
    {
        Task? worker;
        lock (_work)
        {
            worker = _worker;
        }

        if (worker is null || worker.IsCompleted)
        {
            return false;
        }

        // The wait handle, not Wait(): it neither runs the worker inline on
        // this thread nor throws what the worker ended in.
        ((IAsyncResult)worker).AsyncWaitHandle.WaitOne();
        return true;
    }

    // == Finishing the library's work at shutdown (#422, build 7, SAVEEND): FinishWorkForShutdown ==

    // The shutdown's end of the work it waited for (ILibrarySession; library
    // save window design, section 6): the wait is WaitForWork's, on the
    // worker's handle, never on a task's result, so it needs nothing from
    // the blocked thread. Only the library save whose end has not run is
    // ended here, from its worker's result; a load, a page save or a delete
    // keeps its hold until its own end runs, so the retry refuses over it.
    public SaveOutcome? FinishWorkForShutdown()
    {
        WaitForWork();
        Task<string> save;
        lock (_work)
        {
            if (_librarySave is not { IsCompleted: true } ended || !ReferenceEquals(ended, _worker))
            {
                return null;
            }

            save = ended;
            _librarySave = null;
            _saving = false;
        }

        if (OutcomeOf(save) is not { } outcome)
        {
            return SaveOutcome.Refused;
        }

        SaveFailed = outcome.Kind == SaveOutcomeKind.Failed;
        return outcome;
    }

    // What a library save's finished worker ended in: Saved with the
    // repository's warning, or Failed with the exception's message; null for
    // out of memory, which leaves SaveFailed as it was.
    private static SaveOutcome? OutcomeOf(Task<string> save)
    {
        if (save.IsCompletedSuccessfully)
        {
            return SaveOutcome.Saved(save.Result);
        }

        Exception? thrown = save.Exception?.InnerException;
        return thrown is null or OutOfMemoryException ? null : SaveOutcome.Failed(thrown.Message);
    }

    // == Backup and Restore (#434, build 19, IEBACKUP) ==

    // The kinds of library a backup may replace, by a list of those that may:
    // a person's own, as 1.0.x and the start-up recovery window restore it
    // (allowed before its save guard was lifted: that guard was about the new
    // save path, not the core's restore); and the example, whose window
    // offers Restore today. A snapshot never changes.
    private static readonly LibraryKind[] s_kindsThatMayBeRestored = [LibraryKind.Own, LibraryKind.Example];

    public bool CanRestore => s_kindsThatMayBeRestored.Contains(Kind);

    // Backup Library... (Form1.vb:4115-4198, LibraryWork.vb:135-146): the core's
    // portable backup of the library this session read, over its own managed
    // folder, on a worker as library work. Refused, writing nothing, while
    // other library work runs, before a load has read the library, after one
    // that could not, and after a restore.
    public async Task<ImportExport.ArchiveOutcome<string>> BackupAsync(string destinationZipPath, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(destinationZipPath);
        cancel.ThrowIfCancellationRequested();
        string destination = Path.GetFullPath(destinationZipPath);
        Task<string>? worker = StartArchiveWork<string>(repository =>
        {
            List<Manuscript> library = [.. _manuscripts];
            return () => ArchiveTo(destination, library, repository);
        });
        if (worker is null)
        {
            return ImportExport.ArchiveOutcome<string>.Refused;
        }

        return await FinishWrite(
            worker,
            ImportExport.ArchiveOutcome<string>.Refused,
            ImportExport.ArchiveOutcome<string>.Done,
            ex => ImportExport.ArchiveOutcome<string>.Failed(ex.Message));
    }

    // What a backup holds (Form1.vb:4278-4304, LibraryWork.vb:151-169), read on
    // a worker as library work; the library is not touched.
    public async Task<ImportExport.ArchiveOutcome<BackupInspection>> InspectBackupAsync(string backupZipPath, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupZipPath);
        cancel.ThrowIfCancellationRequested();
        Task<BackupInspection>? worker = StartArchiveWork<BackupInspection>(_ => () => Inspect(backupZipPath));
        if (worker is null)
        {
            return ImportExport.ArchiveOutcome<BackupInspection>.Refused;
        }

        return await FinishWrite(
            worker,
            ImportExport.ArchiveOutcome<BackupInspection>.Refused,
            ImportExport.ArchiveOutcome<BackupInspection>.Done,
            ex => ImportExport.ArchiveOutcome<BackupInspection>.Failed(ex.Message));
    }

    // Restore Backup...'s swap (Form1.vb:4449-4535): the core's restore over
    // this session's data and managed folders, which writes an emergency ZIP
    // of the library it replaces into the data folder's backups folder
    // first, on a worker as library work. Once it has gone through, the
    // library in memory is the replaced one: the repository is let go, so
    // nothing this session holds is ever saved over the restored library
    // (today's handingOverAfterRestore, :4440), and the failed-save flag of
    // the replaced library goes with it. A failure during the swap keeps the
    // core's own account (RestoreFailedException), with the place of the
    // copy kept first when the core kept no ZIP of its own
    // (RestoreFailedAfterCopyException), and a copy of a library with no
    // manuscripts that could not be kept first says its own one sentence
    // (FirstSaveBackup.RestoreFailureSentence).
    public async Task<ImportExport.ArchiveOutcome<RestoreResult>> RestoreAsync(string backupZipPath, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(backupZipPath);
        cancel.ThrowIfCancellationRequested();
        if (!CanRestore)
        {
            return ImportExport.ArchiveOutcome<RestoreResult>.Refused;
        }

        Task<RestoreResult>? worker = StartArchiveWork<RestoreResult>(repository =>
        {
            List<Manuscript> library = [.. _manuscripts];
            return () => RestoreOver(backupZipPath, library, repository);
        });
        if (worker is null)
        {
            return ImportExport.ArchiveOutcome<RestoreResult>.Refused;
        }

        return await FinishWrite(
            worker,
            ImportExport.ArchiveOutcome<RestoreResult>.Refused,
            result =>
            {
                lock (_work)
                {
                    _repository = null;
                }

                SaveFailed = false;
                return ImportExport.ArchiveOutcome<RestoreResult>.Done(result);
            },
            ex => ImportExport.ArchiveOutcome<RestoreResult>.Failed(ex.Message, ex is RestoreFailedException or RestoreFailedAfterCopyException or FirstSaveBackupException));
    }

    // Set by the worker as the restore ends well (RestoreOver); never cleared,
    // since this session writes nothing more.
    public bool LibraryReplaced => Volatile.Read(ref _libraryReplaced);

    private bool _libraryReplaced;

    // Starts a piece of archive work under the one state, as StartWrite does
    // but for every kind of library: refused at once, with nothing raised,
    // before a load has read the library (or after one that could not, or
    // after a restore), and while a load or another piece of work runs.
    private Task<T>? StartArchiveWork<T>(Func<ManuscriptRepository, Func<T>> prepare)
    {
        lock (_work)
        {
            if (_repository is null || _loading || _saving)
            {
                return null;
            }

            Func<T> work = prepare(_repository);
            _saving = true;
            Task<T> worker = Task.Run(() =>
            {
                WorkerStarting?.Invoke();
                return work();
            });
            _worker = worker;
            return worker;
        }
    }

    // The backup's ZIP (the lifted ban on PortableBackupService): it reads the
    // library's files, its managed folder and its records, stages them in the
    // temporary folder and writes only the ZIP at the path the person chose,
    // beside it while it is written.
    private string ArchiveTo(string destination, List<Manuscript> library, ManuscriptRepository repository)
    {
        // A backup only reads the library: the session's managed folder, never
        // the default one, and only the ZIP the person chose is written.
#pragma warning disable RS0030
        new PortableBackupService(_managedDirectory).CreateBackup(destination, library, repository);
#pragma warning restore RS0030
        return destination;
    }

    // The version of this app, which names the backup before the first save
    // to a person's own library and its record (FirstSaveBackup): the one
    // About shows. A test sets another to stand for a later version.
    internal string AppVersion { get; set; } = AboutSectionViewModel.ProgramVersion();

    // Before every write of the library's own files (SaveLibrary, WriteAuthors,
    // WriteAuthorLibrary), on the worker: refused for a kind that cannot save;
    // and for a person's own library, the first write of this version waits
    // for its one backup (FirstSaveBackup, PREVIEW1). A backup that cannot be
    // made refuses the write with one sentence that says why and that nothing
    // was changed; the next write tries again. Settings and recovery drafts
    // are the app's own files, not the library's, and do not wait for it.
    private void BeforeLibraryWrite()
    {
        if (IsReadOnly)
        {
            throw new InvalidOperationException("This library cannot be saved.");
        }

        if (Kind != LibraryKind.Own || _firstSaveBackupDone)
        {
            return;
        }

        // Already made by an earlier session of this version, or nothing to
        // keep yet: a library with none of its record files (manuscripts,
        // people and journals, saved citations) has nothing 1.0.x wrote. A
        // save to it changes nothing that is there, unlike a restore
        // (KeepCopyBeforeRestore): stored files alone stay where they are
        // (the core's save stages for removal only folders a loaded library
        // named, and there were none), and a previous save alone (a .bak)
        // stays as it is (a save keeps one only of a file that is there).
        if (FirstSaveBackup.IsMade(_settingsDirectory, _dataDirectory, AppVersion)
            || !FirstSaveBackup.HoldsRecords(_dataDirectory))
        {
            _firstSaveBackupDone = true;
            return;
        }

        (string backup, string? copy) = BackUpBeforeFirstSave();
        _firstSaveBackupDone = true;
        FirstSaveBackup.Record(_settingsDirectory, _dataDirectory, AppVersion, backup, ManuscriptPipeline.CoreClock.Now.ToUniversalTime(), copy);
    }

    // The one backup (the lifted ban on PortableBackupService), as the Backup
    // command makes it, of the library as it is on disk (a fresh read, not
    // the session's edits), into the data folder's backups folder, where
    // 1.0.x keeps its own safety copies. Returns its path, and what kind of
    // copy it is when it is not the core's backup: a library 1.0.x's Author
    // Library or Journals window saved before any manuscript has people and
    // journals but no manuscripts.json, which the core's backup needs, so
    // its files are kept in a plain ZIP (FirstSaveBackup.PlainCopy).
    private (string Backup, string? Copy) BackUpBeforeFirstSave()
    {
        try
        {
            string folder = FirstSaveBackup.BackupsFolder(_dataDirectory);
            Directory.CreateDirectory(folder);
            string destination = FirstSaveBackup.FreePath(folder, AppVersion, ManuscriptPipeline.CoreClock.Now);
            if (!File.Exists(Path.Combine(_dataDirectory, "manuscripts.json")))
            {
                FirstSaveBackup.WritePlainCopy(destination, _dataDirectory, _managedDirectory, AppVersion, FirstSaveBackup.PlainCopy);
                return (destination, FirstSaveBackup.PlainCopy);
            }

            var onDisk = new ManuscriptRepository(_dataDirectory, _managedDirectory);
            List<Manuscript> library = onDisk.Load();

            try
            {
                // The backup before this version's first save to a person's own library: it reads the library and writes only its ZIP in the data folder's backups folder.
#pragma warning disable RS0030
                new PortableBackupService(_managedDirectory).CreateBackup(destination, library, onDisk);
#pragma warning restore RS0030
                return (destination, null);
            }
            catch (InvalidDataException missing) when (FirstSaveBackup.IsMissingStoredFile(missing))
            {
                // A stored file the library names is missing (removed by
                // hand): the core's proof refuses its backup, so the files
                // that are there are kept as a partial copy, and the save
                // goes on. A disk or permission failure still refuses it.
                FirstSaveBackup.WritePlainCopy(destination, _dataDirectory, _managedDirectory, AppVersion, FirstSaveBackup.PartialCopy);
                return (destination, FirstSaveBackup.PartialCopy);
            }
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new FirstSaveBackupException(FirstSaveBackup.FailureSentence(ex), ex);
        }
    }

    // The backup read and checked (the lifted ban on PortableRestoreService):
    // extracted into the temporary folder to count what it holds, then removed.
    private BackupInspection Inspect(string backupZipPath)
    {
        // Reading a backup changes nothing in the library.
#pragma warning disable RS0030
        return new PortableRestoreService(_managedDirectory).InspectBackup(backupZipPath);
#pragma warning restore RS0030
    }

    // The restore (the lifted ban on PortableRestoreService): only for the
    // kinds CanRestore names, over the data and managed folders this session
    // was given, after the person confirmed with the typed RESTORE. The
    // core's emergency ZIP is of a library with manuscripts.json only; a
    // person's own library without it that has anything to replace (people
    // and journals from 1.0.x's Author Library or Journals window, saved
    // citations, or stored files whose data folder was lost) gets a plain
    // copy here first, in the same backups folder, and the result, or the
    // failure's message, names it.
    private RestoreResult RestoreOver(string backupZipPath, List<Manuscript> library, ManuscriptRepository repository)
    {
        if (!CanRestore)
        {
            throw new InvalidOperationException("A backup may not replace this library.");
        }

        string? copy = Kind == LibraryKind.Own ? KeepCopyBeforeRestore() : null;

        RestoreResult result;
        try
        {
            // Replaces the library on disk once the person confirmed, keeping an emergency ZIP of it first.
#pragma warning disable RS0030
            result = new PortableRestoreService(_managedDirectory).RestoreBackup(backupZipPath, library, repository);
#pragma warning restore RS0030
        }
        catch (RestoreFailedException failed) when (copy is not null && string.IsNullOrWhiteSpace(failed.EmergencyBackupPath))
        {
            // The core's account names no ZIP of its own here: it says
            // where the copy kept first is too.
            throw new RestoreFailedAfterCopyException(FirstSaveBackup.RestoreFailedMessage(failed.Message, copy), failed);
        }

        Volatile.Write(ref _libraryReplaced, true);
        if (copy is not null && string.IsNullOrWhiteSpace(result.EmergencyBackupPath))
        {
            result.EmergencyBackupPath = copy;
        }

        return result;
    }

    // The plain copy before a restore of a person's own library with no
    // manuscripts.json (FirstSaveBackup.RestoreCopy), whenever it has
    // anything the restore replaces (FirstSaveBackup.HoldsAnythingToKeep:
    // people and journals, saved citations, a previous save of one, or
    // stored files in the managed folder alone); null when the core's
    // emergency ZIP covers it (manuscripts.json is there) or there is
    // nothing to keep. A copy that cannot be written refuses the restore
    // before anything is written, with one sentence that says why and that
    // nothing was changed. It does not stand as this version's first-save
    // backup: that keeps the library the next save writes over, which after
    // a restore is the restored one.
    private string? KeepCopyBeforeRestore()
    {
        if (File.Exists(Path.Combine(_dataDirectory, "manuscripts.json")))
        {
            return null;
        }

        try
        {
            if (!FirstSaveBackup.HoldsAnythingToKeep(_dataDirectory, _managedDirectory))
            {
                return null;
            }

            string folder = FirstSaveBackup.BackupsFolder(_dataDirectory);
            Directory.CreateDirectory(folder);
            string destination = FirstSaveBackup.FreeRestorePath(folder, ManuscriptPipeline.CoreClock.Now);
            FirstSaveBackup.WritePlainCopy(destination, _dataDirectory, _managedDirectory, AppVersion, FirstSaveBackup.RestoreCopy);
            return destination;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            throw new FirstSaveBackupException(FirstSaveBackup.RestoreFailureSentence(ex), ex);
        }
    }

    // == The journal library's save (#431, build 16, JOURNALS): SaveAuthorLibraryAsync ==
    // The author library as the session holds it, written whole to
    // authors.json (ILibrarySession). Its records are the one copy every page
    // of the new interface reads and changes in place, and every other writer
    // of the file (the manuscript page's save, KeepAuthors) leaves this copy
    // as the file it wrote, so the write keeps the people a journal's save did
    // not touch, and the journals a save of people did not touch: today's
    // SaveKeepingJournals guards the same thing for its windows' older copies
    // (AuthorLibraryRepository.vb:243-270). Library work like a page save:
    // refused, writing nothing and raising nothing, for a kind that cannot
    // save, before a load has read the library, when the author library
    // could not be read (it is never written over as if empty), and while
    // other library work runs. The copy written is taken on the caller's
    // thread, so the worker never touches the page's records; once it is
    // written, the session's author library is that copy as the core
    // normalized it. A failure keeps the session's author library and leaves
    // SaveFailed as it was: SaveFailed is the manuscripts' flag, and the page
    // that asked takes its change back (Journals page, today's SaveAndRefresh,
    // JournalLibraryForm.vb:754-797).
    public async Task<SaveOutcome> SaveAuthorLibraryAsync(CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancel.ThrowIfCancellationRequested();

        Task<AuthorLibraryData>? worker = StartWrite<AuthorLibraryData>(_ =>
        {
            if (AuthorLibrary is not { } held)
            {
                return null;
            }

            AuthorLibraryData copy = JsonSerializer.Deserialize<AuthorLibraryData>(JsonSerializer.Serialize(held)) ?? new AuthorLibraryData();
            return () => WriteAuthorLibrary(copy);
        });
        if (worker is null)
        {
            return SaveOutcome.Refused;
        }

        return await FinishWrite(
            worker,
            SaveOutcome.Refused,
            written =>
            {
                AuthorLibrary = written;
                SearchIndex = new AuthorLibrarySearchIndex(written);
                return SaveOutcome.Saved(string.Empty);
            },
            ex => SaveOutcome.Failed(MessageOf(ex.Message)));
    }

    // The author file's whole write, on the worker (the journal library's
    // save): only for a kind that may save, into the data folder this session
    // was given: inside the temporary folder, or the person's own (OpenOwn).
    private AuthorLibraryData WriteAuthorLibrary(AuthorLibraryData library)
    {
        BeforeLibraryWrite();

        // The journal library's save (#431): the session's own author library, written whole, as today's Journals page writes it (JournalLibraryForm.vb:760).
#pragma warning disable RS0030
        new AuthorLibraryRepository(_dataDirectory).Save(library);
#pragma warning restore RS0030
        return library;
    }

    // == An import's copy of the library and its one write (#434, build 19, IMPORTBIB): ImportAsync ==
    // The import's write (ILibrarySession), library work like a page save,
    // and written as one (WritePage): refused, writing nothing and raising
    // nothing, for a kind that cannot save, before a load has read the
    // library, while other library work runs, and with no manuscript to add.
    // The list written and the people's copies are made on the caller's
    // thread; the manuscripts themselves are the import's own new records,
    // which nothing else holds until they are published here.
    public async Task<ImportExport.ImportOutcome> ImportAsync(IReadOnlyList<Manuscript> manuscripts, LibraryChanges people, CancellationToken cancel)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentNullException.ThrowIfNull(manuscripts);
        ArgumentNullException.ThrowIfNull(people);
        cancel.ThrowIfCancellationRequested();

        List<Manuscript> library = [];
        Task<ImportWrite>? worker = StartWrite<ImportWrite>(repository =>
        {
            List<Manuscript> made = [.. manuscripts.Where(manuscript => manuscript is not null)];
            if (made.Count == 0)
            {
                return null;
            }

            library = [.. _manuscripts, .. made];
            LibraryChanges? added = people.IsEmpty ? null : Copied(people);
            return () => WriteImport(repository, library, added);
        });
        if (worker is null)
        {
            return ImportExport.ImportOutcome.Refused;
        }

        return await FinishWrite(worker, ImportExport.ImportOutcome.Refused, written =>
        {
            KeepAuthors(written.Page);
            if (!written.Page.Saved)
            {
                return new ImportExport.ImportOutcome(SaveOutcome.Failed(written.Page.Message), written.CopiesFolder) { CopyFailed = written.CopyFailed };
            }

            _manuscripts = library;
            SaveFailed = false;
            return new ImportExport.ImportOutcome(SaveOutcome.Saved(written.Page.Warning), written.CopiesFolder);
        });
    }

    // The import's write, on the worker: the copy of the library's two files
    // first (after this version's one backup of a person's own library,
    // BeforeLibraryWrite), so that it exists before the first record is
    // written; a copy that cannot be made writes nothing, as 1.0.x's import
    // stopped there (Form1.Bibliography.vb:85-86, 244-253). The copy reads
    // manuscripts.json and authors.json and writes only its two files in the
    // data folder's backups folder. Then the author file and the library, in
    // the page save's order and with its answers (WritePage).
    private ImportWrite WriteImport(ManuscriptRepository repository, List<Manuscript> library, LibraryChanges? added)
    {
        string copies;
        bool copying = false;
        try
        {
            BeforeLibraryWrite();
            copying = true;

            // The import's own write beside lock 3's (d1 1.3): two copies,
            // only for a kind that may save, into the backups folder of the
            // data folder this session was given: inside the temporary
            // folder, or the person's own (OpenOwn).
#pragma warning disable RS0030
            copies = repository.CreatePreImportBackup();
#pragma warning restore RS0030
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return new ImportWrite(new PageWrite(false, MessageOf(ex.Message), null, string.Empty), string.Empty) { CopyFailed = copying };
        }

        return new ImportWrite(WritePage(repository, library, added), copies);
    }

    private sealed record ImportWrite(PageWrite Page, string CopiesFolder)
    {
        public bool CopyFailed { get; init; }
    }

    // == Your Citations (#433, build 18, CITATIONS): ReadCitations, SaveCitationsAsync ==
    // The saved figures, from the data folder this session was given, as
    // today's page reads them (Form1.Citations.vb:83-89): the core's store
    // falls back to its previous save and throws only when neither can be
    // read. Not read before a load has read the library, nor while library
    // work runs (a restore replaces the file): the page reads again when the
    // work ends.
    public SavedCitations ReadCitations()
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        lock (_work)
        {
            if (_repository is null || _loading || _saving)
            {
                return SavedCitations.None;
            }
        }

        try
        {
            return new CitationStore(_dataDirectory).Load() is { } snapshot ? new SavedCitations(snapshot, Unreadable: false) : SavedCitations.None;
        }
        catch (Exception ex) when (ex is InvalidDataException or IOException or UnauthorizedAccessException)
        {
            return SavedCitations.CouldNotBeRead;
        }
    }

    // The figures the person confirmed, written to citations.json as library
    // work like the journal library's save: refused, writing nothing and
    // raising nothing, for a kind that cannot save, before a load has read
    // the library and while other library work runs. The copy written is
    // taken on the caller's thread, because the core's store tidies the
    // snapshot it is given in place. A failure leaves the file as it was
    // (the store writes beside it and swaps) and SaveFailed as it was.
    public async Task<SaveOutcome> SaveCitationsAsync(CitationSnapshot snapshot, CancellationToken cancel)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        ObjectDisposedException.ThrowIf(_disposed, this);
        cancel.ThrowIfCancellationRequested();

        Task<bool>? worker = StartWrite<bool>(_ =>
        {
            CitationSnapshot copy = JsonSerializer.Deserialize<CitationSnapshot>(JsonSerializer.Serialize(snapshot)) ?? new CitationSnapshot();
            return () => WriteCitations(copy);
        });
        if (worker is null)
        {
            return SaveOutcome.Refused;
        }

        return await FinishWrite(
            worker,
            SaveOutcome.Refused,
            _ => SaveOutcome.Saved(string.Empty),
            ex => SaveOutcome.Failed(ex.Message));
    }

    // The citations file's write, on the worker: only for a kind that may
    // save, into the data folder this session was given: inside the temporary
    // folder, or the person's own (OpenOwn).
    private bool WriteCitations(CitationSnapshot snapshot)
    {
        BeforeLibraryWrite();

        // Your Citations (#433): the figures the person confirmed in Update from OpenAlex, as today's page saves them (Form1.Citations.vb:369).
#pragma warning disable RS0030
        new CitationStore(_dataDirectory).Save(snapshot);
#pragma warning restore RS0030
        return true;
    }

    public void Dispose()
    {
        _disposed = true;
        LibraryChanged = null;
        StateChanged = null;
        ReadFailed = null;
        ReadWarned = null;
    }

    // == A library that could not be read (#421, build 6, LOADFAIL): what is offered ==
    // Only a person's own library keeps the failure's offers: the recovery
    // works on the core's default roots (StartupRecovery), which are never
    // the example's or a snapshot's folders, so neither is offered the
    // previous save or a backup, in the failure window or in the panel.
    private StartupFailure OfferedHere(StartupFailure failure) =>
        Kind == LibraryKind.Own ? failure : failure.WithoutOffers();

    private LoadResult Read(CancellationToken cancel)
    {
        WorkerStarting?.Invoke();
        cancel.ThrowIfCancellationRequested();
        Action? prepare = Interlocked.Exchange(ref _prepare, null);
        if (Kind == LibraryKind.Snapshot)
        {
            // The snapshot's copy. A copy refused or failed leaves the Board
            // empty with the reason, as a load that failed does.
            try
            {
                prepare?.Invoke();
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                return new LoadResult([], null, null, new AppSettings(), null, "The snapshot could not be taken: " + ex.Message);
            }
        }
        else
        {
            prepare?.Invoke();
        }

        AppSettings settings;
        AppSettingsService? settingsService = new(_settingsDirectory);
        bool neverSaved = !SettingsSaved(_settingsDirectory);
        try
        {
            settings = settingsService.Load();
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // Defaults in memory; with no service, nothing saves over the
            // file that could not be read.
            settings = new AppSettings();
            settingsService = null;
        }

        // Settings never saved, by this app or by 1.0.x, hold no update
        // channel the person chose: the channel follows this build (release
        // plan decision 3), Preview in a Preview or release candidate. The
        // core's own default, shared with 1.0.x, stays Stable. A channel
        // saved, chosen or not, is kept as saved.
        if (neverSaved)
        {
            settings.UpdateChannel = ReleaseChannels.DefaultTrackFor(AppVersion);
        }

        cancel.ThrowIfCancellationRequested();
        (IReadOnlyList<Manuscript> manuscripts, ManuscriptRepository? repository, string notice, StartupFailure? failure) = ReadManuscripts();
        List<LibraryWarning> warnings = repository is null ? [] : WarningsOf(repository, manuscripts.Count);

        cancel.ThrowIfCancellationRequested();
        AuthorLibraryData? authors = null;
        if (failure is null)
        {
            try
            {
                var authorFile = new AuthorLibraryRepository(_dataDirectory);
                authors = authorFile.Load();
                if (authorFile.LastLoadRecoveredFromBackup)
                {
                    warnings.Add(AuthorsWarning(authorFile));
                }
            }
            catch (Exception ex) when (IsReadFailure(ex))
            {
                // Today's start-up ends at an author library it cannot read
                // (Form1.vb:1506-1541), so an own library that cannot read it
                // opens nothing: no Board, and no repository to save through.
                if (Kind == LibraryKind.Own)
                {
                    failure = StartupFailure.IsInUse(ex)
                        ? StartupFailure.ForLibraryInUse(ex, Path.Combine(_dataDirectory, AuthorsFileName))
                        : StartupFailure.ForAuthorLibrary(ex, Path.Combine(_dataDirectory, AuthorsFileName));
                    manuscripts = [];
                    repository = null;
                    warnings = [];
                }
            }
        }

        // A file the snapshot could not read is named (d1 1.3, lock 2).
        IReadOnlyList<string> skipped = Snapshot?.Copy?.Skipped ?? [];
        if (skipped.Count > 0)
        {
            notice = SkippedNotice(notice, skipped, manuscripts.Count);
        }

        return new LoadResult(manuscripts, repository, authors, settings, settingsService, notice, failure, warnings);
    }

    // What the manuscripts' load must tell the person (Form1.vb:1319-1402):
    // the previous save opened in place of a damaged file, and stored files
    // whose recovery did not end.
    private List<LibraryWarning> WarningsOf(ManuscriptRepository repository, int count)
    {
        var warnings = new List<LibraryWarning>();
        if (repository.LastLoadRecoveredFromBackup)
        {
            warnings.Add(LibraryWarning.ForManuscripts(count, KeptHere(repository.LastRecoveryPreservedFilePath), KeptHere(repository.LastRecoveryKeptStagingNotice)));
        }

        if (!string.IsNullOrWhiteSpace(repository.LastManagedLibraryRecoveryWarning))
        {
            warnings.Add(LibraryWarning.ForStoredFiles(repository.LastManagedLibraryRecoveryWarning));
        }

        return warnings;
    }

    // The library's two files in the data folder, as the core names them
    // (ManuscriptRepository and AuthorLibraryRepository), for the failure's
    // File and Folder lines.
    private const string ManuscriptsFileName = "manuscripts.json";
    private const string AuthorsFileName = "authors.json";

    // Whether settings were ever saved in the folder: the settings file or
    // its previous copy, as the core names them (AppSettingsService), which
    // loads its defaults only when neither is there.
    private static bool SettingsSaved(string folder) =>
        File.Exists(Path.Combine(folder, "settings.json")) || File.Exists(Path.Combine(folder, "settings.bak"));

    // The status line of a snapshot that skipped files. Without the
    // manuscripts file the copy holds no library (or only the previous save),
    // so the line says that in place of "Loaded 0 manuscripts", lest an empty
    // Board read as an empty library; other files are named after it.
    public static string SkippedNotice(string loadNotice, IReadOnlyList<string> skipped, int loaded)
    {
        string manuscriptsFile = Path.Combine(ReadOnlySnapshot.DataFolderName, "manuscripts.json");
        string notice = loadNotice;
        List<string> others = [.. skipped];
        if (others.Remove(manuscriptsFile))
        {
            notice = $"The snapshot could not copy the manuscripts file ({manuscriptsFile}): another program may have been using it. Try again.";
            if (loaded > 0)
            {
                notice += $" The Board shows the previous save, from {Path.Combine(ReadOnlySnapshot.DataFolderName, "manuscripts.bak")}.";
            }
        }

        if (others.Count == 1)
        {
            notice += " This file could not be read, so it was not copied: " + others[0] + ".";
        }
        else if (others.Count > 1)
        {
            notice += " These files could not be read, so they were not copied: " + string.Join(", ", others) + ".";
        }

        return notice;
    }

    // The status texts of today's load (Form1.vb:1309-1453). The dialogs that
    // go with some of them are notices (WarningsOf); a failure leaves the
    // Board empty with its notice, in place of today's startup-failure window.
    // The repository comes back only from a load that read the library: a
    // save goes through it, and a library that could not be read is never
    // saved over. For an own library the failure comes back too, as today's
    // load hands it to the startup-failure window (Form1.vb:1412-1453).
    private (IReadOnlyList<Manuscript> Manuscripts, ManuscriptRepository? Repository, string Notice, StartupFailure? Failure) ReadManuscripts()
    {
        var repository = new ManuscriptRepository(_dataDirectory, _managedDirectory);
        string libraryFile = Path.Combine(_dataDirectory, ManuscriptsFileName);
        try
        {
            List<Manuscript> manuscripts = repository.Load() ?? [];
            string notice = repository.LastLoadRecoveredFromBackup
                ? "Opened the previous save of the library - " + DateTime.Now.ToString("h:mm tt", CultureInfo.CurrentCulture)
                : LoadedText(manuscripts.Count);

            if (!string.IsNullOrWhiteSpace(repository.LastManagedLibraryRecoveryWarning))
            {
                notice = "Library loaded with a managed-file recovery warning.";
            }

            return (manuscripts, repository, notice, null);
        }
        catch (StorageFileInUseException ex)
        {
            return ([], null, "The library file is in use by another program.", StartupFailure.ForLibraryInUse(ex, libraryFile));
        }
        catch (Exception ex) when (IsReadFailure(ex))
        {
            // Today's status line exactly (Form1.vb:1448-1449): the exception's
            // message goes to Form1's startup-failure window, not to the line.
            return ([], null, "Library could not be loaded safely.", OfferedHere(StartupFailure.ForManuscriptLibrary(ex, libraryFile)));
        }
    }

    internal static string LoadedText(int count) =>
        "Loaded " + count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " manuscript" : " manuscripts") + " from local storage.";

    private static bool IsReadFailure(Exception ex) =>
        ex is not (OperationCanceledException or OutOfMemoryException);

    private static string FullPath(string path, string name, bool confined)
    {
        if (string.IsNullOrWhiteSpace(path) || !Path.IsPathFullyQualified(path))
        {
            throw new ArgumentException("An absolute folder is required.", name);
        }

        // ManuscriptRepository.Load can write (it creates the data folder and
        // can recover from a backup; d1 1.3), and lock 1 guards only the
        // default roots. Every kind but the person's own library reads only
        // the example's session, a snapshot's copy inside its session (never
        // the folder copied) or the tests' libraries, all inside the
        // temporary folder. The own library is the one exception, opened only
        // through OpenOwn with its proof tokens.
        string full = Path.GetFullPath(path);
        if (confined && !TrialStartup.IsInside(full, Path.GetTempPath()))
        {
            throw new ArgumentException("The trial reads only libraries inside the temporary folder.", name);
        }

        return full;
    }

    // What a page write did on its worker: Saved when the library was
    // written; Authors is the author library written, or null when none was;
    // Warning is the library write's warning, empty unless Saved.
    private sealed record PageWrite(bool Saved, string Message, AuthorLibraryData? Authors, string Warning);

    private sealed record LoadResult(
        IReadOnlyList<Manuscript> Manuscripts,
        ManuscriptRepository? Repository,
        AuthorLibraryData? AuthorLibrary,
        AppSettings Settings,
        AppSettingsService? SettingsService,
        string Notice,
        StartupFailure? Failure = null,
        IReadOnlyList<LibraryWarning>? Warnings = null);
}
