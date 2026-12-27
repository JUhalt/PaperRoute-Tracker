using System.Globalization;
using PaperRoute.ViewModels.ImportExport;
using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Stage.Doors;

// The door of the ORCID import (build 7's design, 2.5 and 4.4, ST16; #430,
// build 15, LIBORCID): what today's ApplyOrcidChanges does
// (AuthorLibraryForm.vb:673-865), in its order. The choices are applied to
// the author and the author library as the session holds them
// (OrcidApplyService.Apply), and the works chosen become new manuscripts;
// those are saved first, after the copy of the library made before an
// import, and then the author library. Whatever is not saved goes back as it
// was: the author's iD, last-checked time and names, the affiliations added,
// and works that were not written never join the library, so memory is what
// the disk holds, as today's reload of the author library and its RemoveAll
// leave it.
//
// The author library's save is LibrarySaveReport's, with its line in the
// window; the works go through the session's one import write (ImportAsync),
// with nobody to add beside them.
public sealed class AuthorImportDoor
{
    // Today's boxes, each as one line (:775-783, 757-773, 827-857).
    public const string CouldNotSaveChanges = "PaperRoute could not save the selected ORCID changes.";
    public const string ImportedButNotTheRest = "PaperRoute imported the selected works but could not save the other ORCID changes.";

    // Today "Choose ORCID... again to save them."; here the review is still
    // open, so its own button is named.
    public const string ApplyAgain = "Choose Apply Selected again to save them. Works already imported are skipped as duplicates.";
    public const string Applied = "ORCID changes applied.";
    public const string CopyIsIn = "A copy of your library from before this import is in: ";

    // The author the panel was opened for has left the library meanwhile.
    public const string AuthorGone = "This author is no longer in the library. Nothing was changed. Close this, then select an author and choose ORCID... again.";

    // An author library the load could not read is never written over.
    public const string Unreadable = "PaperRoute could not read the author library, so the ORCID changes cannot be saved. Nothing was changed.";

    private readonly ILibrarySession _session;
    private readonly IInteractions _interactions;

    public AuthorImportDoor(ILibrarySession session, IInteractions interactions)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(interactions);
        _session = session;
        _interactions = interactions;
    }

    // On the interface thread. Done carries today's "ORCID changes applied."
    // line; Refused and Failed say why, with everything put back, and say it
    // in the window's line too: the panel's own line is above the review, out
    // of sight for a person at the buttons under it.
    public async Task<StageOutcome> ApplyAsync(Guid authorId, OrcidProfileSuggestion suggestion, OrcidApplyOptions options)
    {
        ArgumentNullException.ThrowIfNull(suggestion);
        ArgumentNullException.ThrowIfNull(options);
        StageOutcome outcome = await WriteAsync(authorId, suggestion, options);
        if (!outcome.Succeeded)
        {
            _interactions.Notice(outcome.Message);
        }

        return outcome;
    }

    private async Task<StageOutcome> WriteAsync(Guid authorId, OrcidProfileSuggestion suggestion, OrcidApplyOptions options)
    {
        string whyNot = LibraryWrites.WhyNotNow(_session);
        if (whyNot.Length > 0)
        {
            return StageOutcome.Refused(whyNot);
        }

        if (_session.AuthorLibrary is not { } library)
        {
            return StageOutcome.Refused(Unreadable);
        }

        if ((library.Authors ?? []).FirstOrDefault(person => person is not null && person.Id == authorId) is not { } author)
        {
            return StageOutcome.Refused(AuthorGone);
        }

        library.Affiliations ??= [];
        var before = (author.Orcid, author.OrcidLastCheckedUtc, author.GivenName, author.FamilyName, author.DisplayNameOverride);
        int affiliationsBefore = library.Affiliations.Count;

        void PutBack()
        {
            (author.Orcid, author.OrcidLastCheckedUtc, author.GivenName, author.FamilyName, author.DisplayNameOverride) = before;
            if (library.Affiliations.Count > affiliationsBefore)
            {
                library.Affiliations.RemoveRange(affiliationsBefore, library.Affiliations.Count - affiliationsBefore);
            }
        }

        // The works are imported into a copy of the list: they join the
        // library only once their save went through (#353).
        List<Manuscript> target = [.. _session.Manuscripts];
        int manuscriptsBefore = target.Count;
        OrcidApplyResult result;
        try
        {
            result = OrcidApplyService.Apply(author, library, target, suggestion, options);
        }
        catch (ArgumentException ex)
        {
            PutBack();
            return StageOutcome.Failed(CouldNotSaveChanges + " " + ex.Message);
        }

        string copies = string.Empty;
        string? warning = null;
        int worksSaved = 0;
        if (result.ManuscriptsImported > 0)
        {
            ImportOutcome imported;
            try
            {
                imported = await _session.ImportAsync(target.GetRange(manuscriptsBefore, target.Count - manuscriptsBefore), new LibraryChanges(), CancellationToken.None);
            }
            catch
            {
                PutBack();
                throw;
            }

            if (imported.Write.Kind != SaveOutcomeKind.Saved)
            {
                PutBack();
                return NotSaved(imported.Write, 0, string.Empty, warning: null);
            }

            copies = imported.CopiesFolder;
            warning = imported.Write.Warning;
            worksSaved = result.ManuscriptsImported;
        }

        SaveOutcome outcome;
        try
        {
            outcome = await LibrarySaveReport.SaveAuthorLibraryAndReportAsync(_session, _interactions, CancellationToken.None);
        }
        catch
        {
            PutBack();
            throw;
        }

        if (outcome.Kind != SaveOutcomeKind.Saved)
        {
            PutBack();
            return NotSaved(outcome, worksSaved, copies, warning);
        }

        return StageOutcome.Done(LibrarySaveReport.WithWarning(LibrarySaveReport.WithWarning(AppliedLine(result, copies), warning), outcome.Warning));
    }

    // Today's "ORCID Import Complete" box (:827-857).
    public static string AppliedLine(OrcidApplyResult result, string copies)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(copies);
        string line = Applied + " Affiliations added: " + Number(result.AffiliationsAdded) + ". " + WorksImported(result.ManuscriptsImported);
        if (result.DuplicateWorksSkipped > 0)
        {
            line += " Duplicate works skipped: " + Number(result.DuplicateWorksSkipped) + ".";
        }

        return line + CopyLine(copies);
    }

    public static string WorksImported(int count) => "Works imported as Idea manuscripts: " + Number(count) + ".";

    // A save that was refused or failed: today's "ORCID Import Error" box, or
    // its "ORCID Import Incomplete" box once the works are on disk, with the
    // warning their save gave.
    private StageOutcome NotSaved(SaveOutcome outcome, int worksSaved, string copies, string? warning)
    {
        string why = outcome.Kind == SaveOutcomeKind.Failed
            ? outcome.Message
            : LibraryWrites.WhyNotNow(_session);
        string reason = why.Length > 0 ? " " + why : string.Empty;
        string line = worksSaved > 0
            ? LibrarySaveReport.WithWarning(ImportedButNotTheRest + " " + WorksImported(worksSaved) + reason + " " + ApplyAgain + CopyLine(copies), warning)
            : CouldNotSaveChanges + reason;
        return outcome.Kind == SaveOutcomeKind.Failed ? StageOutcome.Failed(line) : StageOutcome.Refused(line);
    }

    private static string CopyLine(string copies) => copies.Length > 0 ? " " + CopyIsIn + copies : string.Empty;

    private static string Number(int count) => count.ToString(CultureInfo.CurrentCulture);
}
