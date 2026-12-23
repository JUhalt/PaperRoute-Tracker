using PaperRoute.ViewModels.ManuscriptPage;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Stage.Doors;

// The door of a stage that changes the library and saves it at once (build
// 7's design, 2.5, ST6): Fill Blanks, and later Check for Publications from
// the library. All at once, as today (FillBlanksForm.vb:289-321): the records
// are changed in place and saved in one save, and if that save is refused or
// fails every record goes back as it was, in the same objects, so the pages
// that hold them stay right.
//
// The save is LibrarySaveReport's, with its lines in the window. Its
// ChangeAndSaveAsync takes a change back only when the save was refused,
// because the pages keep an edit whose save failed; a stage does not, so the
// door takes it back after a failure too.
public sealed class LibrarySaveDoor
{
    private readonly ILibrarySession _session;
    private readonly IInteractions _interactions;

    public LibrarySaveDoor(ILibrarySession session, IInteractions interactions)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(interactions);
        _session = session;
        _interactions = interactions;
    }

    // Changes the records named, on the interface thread, and saves once.
    // change is given each record the library still holds (one it no longer
    // holds is passed over, #184) and says whether it changed it. Done
    // carries the line done gives, with the save's warning after it; when no
    // record was changed nothing is saved and the answer is Refused with
    // nothingChanged.
    public async Task<StageOutcome> ApplyAsync(IEnumerable<Guid> records, Func<Manuscript, bool> change, Func<string> done, string nothingChanged)
    {
        ArgumentNullException.ThrowIfNull(records);
        ArgumentNullException.ThrowIfNull(change);
        ArgumentNullException.ThrowIfNull(done);
        ArgumentException.ThrowIfNullOrWhiteSpace(nothingChanged);
        string whyNot = LibraryWrites.WhyNotNow(_session);
        if (whyNot.Length > 0)
        {
            return StageOutcome.Refused(whyNot);
        }

        List<Guid> ids = [.. records.Distinct()];
        var before = new List<Before>();
        bool changed = false;

        void PutBack()
        {
            foreach (Before record in before)
            {
                record.PutBack();
            }
        }

        SaveOutcome outcome;
        try
        {
            outcome = await LibrarySaveReport.ChangeAndSaveAsync(
                _session,
                _interactions,
                () =>
                {
                    try
                    {
                        foreach (Guid id in ids)
                        {
                            if (_session.Manuscripts.FirstOrDefault(item => item is not null && item.Id == id) is not { } record)
                            {
                                continue;
                            }

                            before.Add(new Before(record));
                            changed |= change(record);
                        }
                    }
                    catch
                    {
                        PutBack();
                        throw;
                    }

                    return changed ? PutBack : null;
                },
                CancellationToken.None);
        }
        catch when (_session.SaveFailed)
        {
            // A listener of the session threw after a save that failed.
            PutBack();
            throw;
        }

        switch (outcome.Kind)
        {
            case SaveOutcomeKind.Saved:
                return StageOutcome.Done(LibrarySaveReport.WithWarning(done(), outcome.Warning));
            case SaveOutcomeKind.Failed:
                PutBack();
                return StageOutcome.Failed(LibrarySaveReport.CouldNotSave(outcome.Message) + " " + NothingWasChanged);
            default:
                if (!changed)
                {
                    return StageOutcome.Refused(nothingChanged);
                }

                string why = LibraryWrites.WhyNotNow(_session);
                return StageOutcome.Refused(why.Length > 0 ? why : LibrarySaveReport.CouldNotSaveText + " " + NothingWasChanged);
        }
    }

    public const string NothingWasChanged = "Nothing was changed. Try again, or close this without changing anything.";

    // One record as it was before the change: a clone, which holds what a
    // page's save copies, and the property that both the clone and that save
    // leave to the library (ManuscriptCommit.LeftOut), its publication
    // matches: the list, what is in it, and the answer given to each.
    private sealed class Before
    {
        private readonly Manuscript _record;
        private readonly Manuscript _copy;
        private readonly List<PublicationMatch>? _matches;
        private readonly (PublicationMatch Match, PublicationMatchStatus Status, DateTime? Reviewed)[] _answers;

        public Before(Manuscript record)
        {
            _record = record;
            _copy = ManuscriptCloneService.CloneManuscript(record);
            _matches = record.PublicationMatches;
            _answers = [.. (_matches ?? []).Select(match => (match, match.Status, match.ReviewedAtUtc))];
        }

        public void PutBack()
        {
            ManuscriptCommit.CopyInto(_copy, _record);
            _record.PublicationMatches = _matches!;
            _matches?.Clear();
            foreach ((PublicationMatch match, PublicationMatchStatus status, DateTime? reviewed) in _answers)
            {
                match.Status = status;
                match.ReviewedAtUtc = reviewed;
                _matches!.Add(match);
            }
        }
    }
}
