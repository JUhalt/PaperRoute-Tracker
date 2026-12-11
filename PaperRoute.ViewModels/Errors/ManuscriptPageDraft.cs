using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Recovery;

namespace PaperRoute.ViewModels.Errors;

// The manuscript page's unsaved work as a recovery draft, for the error path
// (start-up design 3.2 row 35; build 6 E1), until the page gives one itself:
// #424's R1 makes the page's guard a draft source (IPageGuard : IDraftSource),
// and ErrorScene then takes the page's own. What it writes is today's
// (Form1.RecoveryDraft.vb WriteRecoveryDraft, :45-77): the manuscript's id,
// when, why, the working copy as the page's fields hold it
// (EditManuscriptForm.RecoveryCopy: the title when one is typed, the target
// journal's text and link, the File Drawer reason when the record is in the
// File Drawer, each trimmed) and the people, affiliations and tag colours the
// page added to the author library and did not save (RecoveryLibrary, #361).
// Nothing when nothing is unsaved, or no record is open.
public sealed class ManuscriptPageDraft : IDraftSource
{
    private readonly ManuscriptEditorViewModel _page;

    public ManuscriptPageDraft(ManuscriptEditorViewModel page)
    {
        ArgumentNullException.ThrowIfNull(page);
        _page = page;
    }

    public RecoveryDraft? DraftForRecovery(string reason)
    {
        WorkingCopy copy = _page.Copy;
        if (!_page.HasUnsavedWork || copy.Original is not { } original || original.Id == Guid.Empty)
        {
            return null;
        }

        return new RecoveryDraft
        {
            ManuscriptId = original.Id,
            WrittenAtUtc = DateTime.UtcNow,
            Reason = reason ?? string.Empty,
            Manuscript = RecoveryCopy(copy),
            UnsavedLibrary = RecoveryLibrary(copy.Delta),
        };
    }

    // EditManuscriptForm.RecoveryCopy, over the working copy.
    private static Manuscript RecoveryCopy(WorkingCopy copy)
    {
        Manuscript draft = ManuscriptCloneService.CloneManuscript(copy.Working);
        if (!ManuscriptRules.IsTitleMissing(draft.Title))
        {
            draft.Title = draft.Title.Trim();
        }

        string journalText = (draft.TargetJournal ?? string.Empty).Trim();
        draft.TargetJournalId = ManuscriptRules.TargetJournalIdFor(draft.TargetJournalId, copy.Stamps.TargetJournal, journalText, copy.Library.Journals);
        draft.TargetJournal = journalText;
        if (draft.Location == ManuscriptLocation.FileDrawer)
        {
            draft.FileDrawerReason = (draft.FileDrawerReason ?? string.Empty).Trim();
        }

        return draft;
    }

    // EditManuscriptForm.RecoveryLibrary: nothing when the page added nothing.
    private static RecoveryDraftLibrary? RecoveryLibrary(LibraryChanges delta) => delta.IsEmpty
        ? null
        : new RecoveryDraftLibrary
        {
            Authors = [.. delta.Authors.Where(author => author is not null)],
            Affiliations = [.. delta.Affiliations.Where(affiliation => affiliation is not null)],
            TagColors = [.. delta.TagColors.Where(color => color is not null)],
        };
}
