namespace PaperRoute.ViewModels.Session;

// The library session: the plan's application-services object (d1 3.1;
// shell design 2.5 and 2.6). It loads, saves the settings it loaded, and
// saves the library through the repository that loaded it. Only the kinds
// of library allowed to save may (DiskLibrarySession: the example, and a
// person's own since 1.1.0-preview.1 lifted its guard); every other kind (a
// snapshot) refuses every save. Backup and restore come with build
// 19 (#434), under their line at the end, and tests pin the save members:
// SaveSettingsAsync, SaveAsync and SaveFailed.
public interface ILibrarySession : IDisposable
{
    LibraryKind Kind { get; }

    // True when this kind of library cannot be saved: every save member then
    // refuses and writes nothing. False only for the kinds allowed to save.
    bool IsReadOnly { get; }

    // Fixed when the session starts; tests pass their own.
    DateTime Today { get; }

    // For a snapshot: the folder copied, and once the load has copied it, what
    // was copied and when. Null for the example.
    LibrarySnapshot? Snapshot { get; }

    // The library's own list order. Empty until LoadAsync has finished, and
    // after a load that failed.
    IReadOnlyList<Manuscript> Manuscripts { get; }

    // Null when the author library could not be read.
    AuthorLibraryData? AuthorLibrary { get; }

    AuthorLibrarySearchIndex SearchIndex { get; }

    AppSettings Settings { get; }

    // "Loaded N manuscripts from local storage." and the other texts of
    // today's status line (Form1.vb:1370-1449); empty before the first load.
    string StartupNotice { get; }

    // Raised on the caller's thread after each load, and after each save that
    // ran, whatever it ended in. The Board renders on it and never assumes it
    // is the library's only writer.
    event EventHandler? LibraryChanged;

    // True while a library save runs, from the call of SaveAsync until it has
    // published on the caller's context; a load does not count. The manuscript
    // page's save and delete (DiskLibrarySession as IManuscriptStore) are
    // library work of the same kind and count too. While it is
    // true, no reader touches Manuscripts: the save normalises each manuscript
    // in place on its worker (ManuscriptRepository.vb:1058-1076), as today's
    // guard says, "A board search firing mid-save would read the library while
    // the worker normalizes it" (Form1.LibraryWork.vb:82-84). The Board holds
    // its render and renders on the LibraryChanged raised after the save.
    bool IsWorking { get; }

    // True after a save failed, until a save succeeds. A refused save and a
    // load leave it as it was.
    bool SaveFailed { get; }

    // Raised on the caller's thread when IsWorking or SaveFailed changes: as a
    // save starts, and again once it has ended.
    event EventHandler? StateChanged;

    // Saves Manuscripts as they stand (their records changed in place) through
    // the repository whose load gave them, on a worker, and returns to the
    // caller's context to publish. That repository stages the managed folders
    // of removed versions and packet files against what its own load or last
    // save referenced (ManuscriptRepository.vb:1105-1131); a new one would
    // leave them on disk for good. One piece of library work at a time: while
    // a load or another save runs, the save is refused at once and writes
    // nothing. Refused, with nothing written, also for a kind that cannot be
    // saved (IsReadOnly), before a load has read the library, and after a
    // load that could not read it. Saved carries the repository's
    // LastSaveWarning and clears SaveFailed; Failed carries the exception's
    // message and sets SaveFailed. A cancelled token throws before anything is
    // written; once the worker runs, the save is not cut off, and WaitForWork
    // waits for it as for a load. Nor does a subscriber of StateChanged or
    // LibraryChanged that throws cut it off: the save still ends with its
    // worker and raises both end events, and only then does the task fault
    // with that exception. Its outcome is then lost, so read IsWorking and
    // SaveFailed instead.
    Task<SaveOutcome> SaveAsync(CancellationToken cancel);

    // Reads the library off the interface thread and returns to the caller's
    // context to publish it. A load is library work, because
    // ManuscriptRepository.Load can write (it creates the data folder,
    // recovers staged moves and can rebuild the main file from its backup), so
    // it runs one at a time: while one runs, another returns false at once and
    // reads and writes nothing.
    Task<bool> LoadAsync(CancellationToken cancel);

    // Writes Settings through the settings service that loaded them, so a
    // settings.json that load could not read is set aside as
    // settings.unreadable.json, never kept as settings.bak over the good
    // backup. On the interface thread, as today (Form1.Shell.vb:201-204): at
    // once on the caller's thread, returning a finished task, unless a load
    // runs; then the request is held, and one write runs on the caller's
    // context when the load ends. The write reads Settings when it runs, so
    // quick requests remember the last. A load replaces Settings with what it
    // read, so a change made to Settings while a load runs is lost, and a save
    // held during that load writes the loaded settings: a caller changes
    // Settings after LibraryChanged, or applies its change again then. False,
    // with nothing written, when the write fails (an IOException or
    // UnauthorizedAccessException, as Form1.Online.vb:117 catches), for a
    // kind that cannot be saved (IsReadOnly: a snapshot among them), and
    // before a load has read settings to save.
    Task<bool> SaveSettingsAsync();

    // Blocks until a running worker ends, with no time limit, as today's
    // shutdown waits for library work (Form1.LibraryWork.vb:180-190). It waits
    // on the worker itself, never on the task the interface awaits, so it
    // cannot deadlock on the interface thread. True when a worker was running.
    // For the shutdown path only. A settings save held during that load is
    // written later, on the caller's context, which the shutdown path is
    // blocking: the shutdown path accepts its loss, since it would write the
    // settings that load read (ShellViewModel.CloseAsync).
    bool WaitForWork();

    // A build that adds a member adds it only under its own line below, WITH
    // a body here that refuses or does nothing (the tests' six sessions then
    // need no change), and its real body in DiskLibrarySession under the same
    // line there. Every member that writes refuses, writing nothing, when
    // IsReadOnly (the read-only rule, LibraryWrites) and while IsWorking.

    // == Finishing the library's work at shutdown (#422, build 7, SAVEEND): FinishWorkForShutdown ==

    // For the shutdown path only (CloseKind.Shutdown), on the interface
    // thread, which it blocks (library save window design, section 6;
    // today's FinishLibraryWorkForShutdown, Form1.LibraryWork.vb:180-202).
    // Waits as WaitForWork does. If the work it waited for was a library save
    // whose end this thread has not run, ends that save here from the
    // worker's own result: the save no longer counts in IsWorking, and
    // SaveFailed is set as the save's end would set it (out of memory leaves
    // it as it was and gives Refused). Raises no event and asks nothing. The
    // end that would have run later on the caller's context then changes
    // nothing and raises nothing; the save's task still gives the worker's
    // outcome. Returns that save's outcome, or null when there was no such
    // save (a load, a page save or a delete waited for keeps its own end).
    // This body, for a session with no worker of its own, only waits.
    SaveOutcome? FinishWorkForShutdown()
    {
        WaitForWork();
        return null;
    }

    // == Deleting a manuscript record (#423, build 8, CARDMENU) ==
    // Delete... on a card (board design 2.3, M2): the library written without
    // this one record, the session's own (the reference a card holds), so the
    // second of two records that share an Id goes alone, as today's card
    // deletes its own record (Form1.vb:3765); then the record leaves
    // Manuscripts. Library work like a save (IsWorking, StateChanged, then
    // LibraryChanged). Refused, writing nothing, for a library that cannot be
    // saved, while other library work runs, and for a record the library no
    // longer holds; a failure keeps the record and leaves SaveFailed as it was.
    Task<ManuscriptPage.ManuscriptSaveResult> DeleteManuscriptRecordAsync(Manuscript record, CancellationToken cancel) =>
        Task.FromResult(ManuscriptPage.ManuscriptSaveResult.Refused);

    // == Backup and Restore (#434, build 19, IEBACKUP) ==

    // Whether a backup may replace this kind of library (a person's own and
    // the example; never a snapshot), whatever runs now.
    bool CanRestore => false;

    // Writes a backup ZIP of the library as it is on disk to the path the
    // person chose, as library work (IsWorking, StateChanged) on a worker;
    // Done carries the path. A backup only reads the library, so it runs in
    // every kind, a read-only one included; it is refused, writing nothing,
    // while other library work runs and before a load has read the library.
    Task<ImportExport.ArchiveOutcome<string>> BackupAsync(string destinationZipPath, CancellationToken cancel) =>
        Task.FromResult(ImportExport.ArchiveOutcome<string>.Refused);

    // Reads what a backup holds, as library work, changing nothing in the
    // library; Failed says why it could not be validated.
    Task<ImportExport.ArchiveOutcome<BackupInspection>> InspectBackupAsync(string backupZipPath, CancellationToken cancel) =>
        Task.FromResult(ImportExport.ArchiveOutcome<BackupInspection>.Refused);

    // Replaces the library on disk with the backup through the core's restore
    // service, which first writes an emergency copy of the library it
    // replaces, as library work. Refused unless CanRestore, while other
    // library work runs, and before a load has read the library. Once it has
    // gone through, the library in memory is no longer the one on disk: the
    // session writes nothing more, and PaperRoute restarts (RestoreRestart).
    Task<ImportExport.ArchiveOutcome<RestoreResult>> RestoreAsync(string backupZipPath, CancellationToken cancel) =>
        Task.FromResult(ImportExport.ArchiveOutcome<RestoreResult>.Refused);

    // == The journal library's save (#431, build 16, JOURNALS): SaveAuthorLibraryAsync ==
    // Writes AuthorLibrary, the journals in it, as library work (IsWorking,
    // StateChanged, then LibraryChanged). Refused, writing nothing, where the
    // read-only rule refuses (IsReadOnly) and while other library work runs.
    // The caller changes AuthorLibrary's records in place first, and takes
    // its change back unless the answer is Saved; a save never sets or
    // clears SaveFailed. Since the session holds the one copy every page
    // changes, a save of journals keeps the people as they are and a save of
    // people keeps the journals, the guard of today's SaveKeepingJournals.
    // Called only through LibrarySaveReport.SaveAuthorLibraryAndReportAsync
    // (SaveAgainTests.EveryLibrarySaveGoesThroughTheReport).
    Task<SaveOutcome> SaveAuthorLibraryAsync(CancellationToken cancel) => Task.FromResult(SaveOutcome.Refused);

    // == Your Citations (#433, build 18, CITATIONS): ReadCitations, SaveCitationsAsync ==
    // The citation figures saved in the library's data folder (citations.json,
    // the core's CitationStore), read on the caller's thread as today's page
    // reads them each time it shows the tab (Form1.Citations.vb:83-89). It
    // reads one file, sends nothing and changes nothing. None before a load
    // has read the library, and in a session with no folder.
    SavedCitations ReadCitations() => SavedCitations.None;

    // Writes the figures the person confirmed in Update from OpenAlex, as
    // library work (IsWorking, StateChanged, then LibraryChanged). Refused,
    // writing nothing, where the read-only rule refuses (IsReadOnly), before
    // a load has read the library and while other library work runs. Failed
    // carries the exception's message and leaves the saved figures as they
    // were; it never sets or clears SaveFailed, the manuscripts' flag. Called
    // only by the citations door (Stage\Doors\CitationsDoor.cs).
    Task<SaveOutcome> SaveCitationsAsync(CitationSnapshot snapshot, CancellationToken cancel) => Task.FromResult(SaveOutcome.Refused);

    // == Settings that could not be read (#435, build 20, SETTINGSONLINE) ==
    // settings.json could not be read, so the core works offline until the
    // settings are written again (AppSettingsService.LoadFailed); the Settings
    // page says so on its Online services tab. It writes nothing.
    bool SettingsWereUnreadable => false;

    // == A library that could not be read (#421, build 6, LOADFAIL) ==
    // Why the last load could not open the library, in the words of
    // "PaperRoute could not start", or null. The shell shows the recovery
    // panel over the main window for it (ShellViewModel.RecoveryPanel).
    Startup.StartupFailure? LoadFailure => null;

    // Raised on the caller's thread when a read of a library file after the
    // load fails (the author file, read again as a page opens), with the
    // failure in the same words, before the read's own exception goes on to
    // its caller. This body, for a session that reads no file, raises nothing.
    event EventHandler<Startup.StartupFailure>? ReadFailed
    {
        add
        {
            // A session in memory reads no file.
        }

        remove
        {
            // A session in memory reads no file.
        }
    }

    // What the last load must tell the person about a library that opened: a
    // damaged file whose previous save it opened instead, as today's boxes
    // "Previous Save Opened" say (Form1.vb:1319-1402, 1470-1500). The shell
    // shows each as a notice that stays (ShellViewModel.ShowTheLoadsFailure).
    IReadOnlyList<Startup.LibraryWarning> LoadWarnings => [];

    // Raised when a read of the author file after the load opened its
    // previous save instead, before the read returns: on the thread that
    // read, which is the worker for a page's save.
    event EventHandler<Startup.LibraryWarning>? ReadWarned
    {
        add
        {
            // A session in memory reads no file.
        }

        remove
        {
            // A session in memory reads no file.
        }
    }

    // == ORCID works brought in as manuscripts (#430, build 15, LIBORCID): AddManuscriptsAsync ==
    // Adds new records after the library's own and writes the library, as
    // library work (IsWorking, StateChanged, then LibraryChanged). First, on
    // the same worker, the copy of the library's files that today's import
    // makes before it changes anything (AuthorLibraryForm.vb:713-718):
    // manuscripts.json and authors.json into the data folder's backups
    // folder under one time stamp; CopiesFolder names that folder, and is
    // empty when there was no library file to copy yet. The records join
    // Manuscripts only once the write went through. A failure leaves
    // Manuscripts and SaveFailed as they were: memory then still is what the
    // disk holds. Refused, writing nothing, where the read-only rule refuses
    // (IsReadOnly), while other library work runs, and for no record.
    // The import's one write does it (ImportAsync), with nobody to add.
    async Task<AddedManuscripts> AddManuscriptsAsync(IReadOnlyList<Manuscript> records, CancellationToken cancel)
    {
        ImportExport.ImportOutcome outcome = await ImportAsync(records, new ManuscriptPage.LibraryChanges(), cancel);
        return new AddedManuscripts(outcome.Write, outcome.Write.Kind == SaveOutcomeKind.Saved ? outcome.CopiesFolder : string.Empty);
    }

    // Moving a card to the File Drawer and back (#423, build 8, FILING) and
    // Postpone and Mark Done (#432, build 17, DEADLINES) add no member here:
    // each changes its record in place and saves the library through
    // LibrarySaveReport.ChangeAndSaveAsync.

    // == An import's copy of the library and its one write (#434, build 19, IMPORTBIB): ImportAsync ==
    // Adds the manuscripts an import made, and the people it made for them,
    // as one piece of library work (IsWorking, StateChanged, then
    // LibraryChanged), in 1.0.x's order (Form1.Bibliography.vb:85-190). On
    // the worker: first the core's copy of the library's two files as they
    // are on disk (ManuscriptRepository.CreatePreImportBackup: its names and
    // its folder), before anything is written; then the author file, the
    // people added onto a fresh read of it; then the library, the new
    // manuscripts after those it holds. Memory changes only once the library
    // is written: the manuscripts join Manuscripts and SaveFailed clears.
    // Failed carries the message, leaves Manuscripts and SaveFailed as they
    // were, and, if the author file was written by then, keeps the author
    // library as written (the worst case 1.0.x names: a person no manuscript
    // uses). Refused, writing nothing, with no manuscript to add, where the
    // read-only rule refuses (IsReadOnly), before a load has read the
    // library, and while other library work runs. Called only by the import
    // door (Stage/Doors/LibraryImportDoor), which shows its line.
    Task<ImportExport.ImportOutcome> ImportAsync(IReadOnlyList<Manuscript> manuscripts, ManuscriptPage.LibraryChanges people, CancellationToken cancel) =>
        Task.FromResult(ImportExport.ImportOutcome.Refused);
}
