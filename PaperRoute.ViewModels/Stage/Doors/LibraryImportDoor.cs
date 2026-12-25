using System.Text.Json;
using ManuscriptPipeline;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Stage.Doors;

// The door of a stage that imports (#434, build 19, IMPORTBIB; build 7's
// design 4.4, "the real import door"): 1.0.x's steps around an import
// (Form1.Bibliography.vb:64-204), whatever the file's kind. The records are
// added to copies, the library's list and its author library, so until the
// write has gone through the library is as it was; the manuscripts added are
// stamped as imported; then the session writes them as one piece of library
// work, which first keeps the copy of the library's two files 1.0.x keeps
// before an import (ILibrarySession.ImportAsync). A write that is refused or
// fails changes nothing the library holds, so nothing has to be taken back.
public sealed class LibraryImportDoor
{
    // After the reason of a write that did not go through.
    public const string NothingWasImported = "Nothing was imported.";

    // 1.0.x's "Backup Error" box (Form1.vb, ImportExcelHistory), before the
    // reason; its last line, that the import was cancelled, is NothingWasImported.
    public const string CouldNotCopy = "PaperRoute could not create the pre-import backup.";

    // 1.0.x read the author library before an import and imported nothing
    // when it could not be read (Form1.Bibliography.vb:64-76).
    public const string NoAuthorLibrary = "The author library could not be read, so nothing can be imported.";

    private readonly ILibrarySession _session;

    public LibraryImportDoor(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    // On the interface thread. add is given the copies, adds to them, and
    // returns the line that says what was added, given the folder of the
    // copy kept before the import. Done carries that line, with the write's
    // warning after it; when add made no manuscript nothing is written, and
    // the line says so with no folder. couldNotImport is said before the
    // reason when add itself fails. addsPeople is false for the spreadsheet
    // import, which brings no person: 1.0.x's did not read the author library
    // (Form1.vb, ImportExcelHistory), so one that cannot be read does not stop
    // it, and add is given an empty one.
    public async Task<StageOutcome> ImportAsync(Func<List<Manuscript>, AuthorLibraryData, Func<string, string>> add, string couldNotImport, bool addsPeople = true)
    {
        ArgumentNullException.ThrowIfNull(add);
        ArgumentException.ThrowIfNullOrWhiteSpace(couldNotImport);
        string whyNot = LibraryWrites.WhyNotNow(_session);
        if (whyNot.Length > 0)
        {
            return StageOutcome.Refused(whyNot);
        }

        AuthorLibraryData? held = _session.AuthorLibrary;
        if (addsPeople && held is null)
        {
            return StageOutcome.Refused(NoAuthorLibrary);
        }

        List<Manuscript> manuscripts = [.. _session.Manuscripts];
        AuthorLibraryData authors = (addsPeople ? JsonSerializer.Deserialize<AuthorLibraryData>(JsonSerializer.Serialize(held)) : null) ?? new AuthorLibraryData();
        authors.Authors ??= [];
        HashSet<Manuscript> recordsHeld = new(manuscripts.Where(record => record is not null), ReferenceEqualityComparer.Instance);
        HashSet<Guid> peopleHeld = [.. authors.Authors.Where(person => person is not null).Select(person => person.Id)];

        Func<string, string> done;
        try
        {
            done = add(manuscripts, authors);
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return StageOutcome.Failed(couldNotImport + " " + ex.Message + " " + NothingWasImported);
        }

        List<Manuscript> made = [.. manuscripts.Where(record => record is not null && !recordsHeld.Contains(record))];
        if (made.Count == 0)
        {
            return StageOutcome.Done(done(string.Empty));
        }

        // 1.0.x stamps each manuscript an import made with one instant
        // (Form1.Bibliography.vb:139-158).
        DateTime importedAtUtc = CoreClock.Now.ToUniversalTime();
        foreach (Manuscript record in made)
        {
            ChronologyProvenanceService.StampImportedManuscript(record, importedAtUtc);
        }

        var people = new LibraryChanges();
        people.Authors.AddRange(authors.Authors.Where(person => person is not null && !peopleHeld.Contains(person.Id)));

        ImportOutcome outcome = await _session.ImportAsync(made, people, CancellationToken.None);
        switch (outcome.Write.Kind)
        {
            case SaveOutcomeKind.Saved:
                return StageOutcome.Done(LibrarySaveReport.WithWarning(done(outcome.CopiesFolder), outcome.Write.Warning));
            case SaveOutcomeKind.Failed when outcome.CopyFailed:
                return StageOutcome.Failed(CouldNotCopy + " " + outcome.Write.Message + " " + NothingWasImported);
            case SaveOutcomeKind.Failed:
                return StageOutcome.Failed(LibrarySaveReport.CouldNotSave(outcome.Write.Message) + " " + NothingWasImported);
            default:
                string why = LibraryWrites.WhyNotNow(_session);
                return StageOutcome.Refused(why.Length > 0 ? why : LibrarySaveReport.CouldNotSaveText + " " + NothingWasImported);
        }
    }
}
