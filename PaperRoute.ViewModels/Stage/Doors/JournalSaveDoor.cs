using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Stage.Doors;

// The door of a stage that changes one journal of the journal library and
// saves it at once (#431, build 16, JOURNALFACTS): Look Up Facts, as today's
// Journals window saved what its dialog returned (JournalLibraryForm.vb:
// 720-727, SaveAndRefresh :754-797). The change is made on a copy of the
// record as the library holds it now, the copy takes the record's place, and
// the journal library is saved through LibrarySaveReport, with its lines in
// the window. Unless that save went through, the record is put back, so the
// library in memory stays as it is on disk.
public sealed class JournalSaveDoor
{
    public const string GoneText = "This journal is no longer in the journal library. Nothing was changed.";

    private readonly ILibrarySession _session;
    private readonly IInteractions _interactions;

    public JournalSaveDoor(ILibrarySession session, IInteractions interactions)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(interactions);
        _session = session;
        _interactions = interactions;
    }

    // On the interface thread. change is given a copy of the journal to
    // change; Done carries no line of its own, because the save has said its
    // own in the window.
    public async Task<StageOutcome> ApplyAsync(Guid journalId, Action<JournalRecord> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        string whyNot = LibraryWrites.WhyNotNow(_session);
        if (whyNot.Length > 0)
        {
            return StageOutcome.Refused(whyNot);
        }

        if (_session.AuthorLibrary is not { Journals: { } journals } library)
        {
            return StageOutcome.Refused(GoneText);
        }

        int index = journals.FindIndex(journal => journal is not null && journal.Id == journalId);
        if (index < 0)
        {
            return StageOutcome.Refused(GoneText);
        }

        JournalRecord before = journals[index];
        JournalRecord changed = JournalFactsService.Clone(before);
        change(changed);
        journals[index] = changed;

        void PutBack()
        {
            if (ReferenceEquals(_session.AuthorLibrary, library) && index < journals.Count && ReferenceEquals(journals[index], changed))
            {
                journals[index] = before;
            }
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

        switch (outcome.Kind)
        {
            case SaveOutcomeKind.Saved:
                return StageOutcome.Done(null);
            case SaveOutcomeKind.Failed:
                PutBack();
                return StageOutcome.Failed(LibrarySaveReport.CouldNotSave(outcome.Message) + " " + LibrarySaveDoor.NothingWasChanged);
            default:
                PutBack();
                string why = LibraryWrites.WhyNotNow(_session);
                return StageOutcome.Refused(why.Length > 0 ? why : LibrarySaveReport.CouldNotSaveText + " " + LibrarySaveDoor.NothingWasChanged);
        }
    }
}
