namespace PaperRoute.ViewModels.ManuscriptPage;

// What the manuscript page asks of the library session (build 9's design,
// 2.2 and 2.5). DiskLibrarySession implements it (SV2, the design's S1); the
// page's tests use FakeManuscriptStore, and ManuscriptStoreContractTests
// holds both to the same rules.
//
// The save contract (2.5): refuse, writing nothing, while other library work
// runs, and for a library that cannot save (CanSave false: every member that
// writes refuses, Delete included); write the author file first, and only
// when the delta is not empty, adding the delta to a fresh read; then the
// manuscripts, with the candidate in the original's place; only after both
// succeed, copy the candidate into the session's record (ManuscriptCommit)
// and clear the library's failed-save flag; a candidate whose record the
// library lacks is added after the last record (2.7, for unit 4). It is not
// refused: unit 4's new manuscript is such a record, and a page whose record
// has left the library never reaches a save, because its load and its
// Discard show MissingManuscript and leave the page unloaded. A failed
// page save or delete leaves the flag as it was; a retry is the library's
// own save, so its failure sets the flag; a save, retry or delete that wrote
// the library clears it. A failure after the author write returns
// Failed(..., true). A delete removes the record from memory only after the
// library is written (D6). A save that went through carries the library
// write's warning, if any (ManuscriptSaveResult.Warning).
public interface IManuscriptStore
{
    // Tag suggestions, shortlist names.
    IReadOnlyList<Manuscript> Manuscripts { get; }

    // The session's own record, or null when the library no longer holds it.
    Manuscript? Find(Guid id);

    // A fresh read of the author file (load, Discard), which the caller then
    // owns. Throws InvalidDataException on an unreadable file
    // (AuthorLibraryRepository.Load).
    AuthorLibraryData ReadAuthorLibrary();

    // False for a library that may not be saved: a read-only snapshot, and
    // any kind not allowed to save on purpose.
    bool CanSave { get; }

    // A save, backup or restore runs, or a restore hands over.
    bool IsBusy { get; }

    // The last save of the whole library did not finish (#113).
    bool LastLibrarySaveFailed { get; }

    // CanSave, IsBusy or LastLibrarySaveFailed changed.
    event EventHandler? SaveStateChanged;

    event EventHandler? LibraryChanged;

    Task<ManuscriptSaveResult> SaveManuscriptAsync(Manuscript candidate, LibraryChanges delta, CancellationToken cancel);

    Task<ManuscriptSaveResult> RetryLibrarySaveAsync(CancellationToken cancel);

    Task<ManuscriptSaveResult> DeleteManuscriptAsync(Guid id, CancellationToken cancel);

    // A build that adds a member adds it under its own line, with a body here
    // that refuses (ManuscriptSaveResult.Refused), so the stores that do not
    // write (SessionReader, the tests' FakeManuscriptStore and WorkingSession)
    // need no change.

    // == Deleting a manuscript record (#423, build 8, CARDMENU) ==
    // Delete Manuscript on the page (X1): the library written without this
    // one record, the store's own (Find gives it), so a second record that
    // shares its Id stays, as today's page removes the one record it found
    // (Form1.ManuscriptPage.vb:1220-1230); never DeleteManuscriptAsync, which
    // removes every record of the Id. Refused as a save is, and for a record
    // the library no longer holds; the record leaves memory only after the
    // write succeeded (D6). DiskLibrarySession's own member answers it.
    Task<ManuscriptSaveResult> DeleteManuscriptRecordAsync(Manuscript record, CancellationToken cancel) =>
        Task.FromResult(ManuscriptSaveResult.Refused);

    // == New manuscript (#425, build 10, NEWMS): SaveManuscriptAsync already adds a record the library lacks ==
}
