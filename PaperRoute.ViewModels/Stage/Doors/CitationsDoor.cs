using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Stage.Doors;

// The door of Update from OpenAlex (#433, build 18, CITATIONS; build 7's
// design 2.5): the figures saved in the library's data folder, read and
// written through the session alone (ILibrarySession.ReadCitations and
// SaveCitationsAsync). Nothing is written until the person presses Save in
// the review, and a save that is refused or fails leaves the saved figures
// as they were, as today's does (Form1.Citations.vb:367-375).
public sealed class CitationsDoor
{
    // Today's line once the figures are saved (Form1.Citations.vb:370).
    public const string Updated = "Your citations were updated from OpenAlex.";

    // Today's box when they could not be (:372), with the reason after it.
    public const string CouldNotSave = "PaperRoute couldn't save your citations, so the figures weren't changed.";

    private readonly ILibrarySession _session;

    public CitationsDoor(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        _session = session;
    }

    // The figures saved last, read from the disk; nothing is sent.
    public SavedCitations Read() => _session.ReadCitations();

    // Saves the figures of the works the person confirmed. Refused, with the
    // read-only rule's line, in a library that cannot be saved and while
    // library work runs.
    public async Task<StageOutcome> SaveAsync(CitationSnapshot snapshot)
    {
        ArgumentNullException.ThrowIfNull(snapshot);
        string whyNot = LibraryWrites.WhyNotNow(_session);
        if (whyNot.Length > 0)
        {
            return StageOutcome.Refused(whyNot);
        }

        SaveOutcome outcome = await _session.SaveCitationsAsync(snapshot, CancellationToken.None);
        switch (outcome.Kind)
        {
            case SaveOutcomeKind.Saved:
                return StageOutcome.Done(Updated);
            case SaveOutcomeKind.Failed:
                return StageOutcome.Failed(outcome.Message.Length > 0 ? CouldNotSave + " " + outcome.Message : CouldNotSave);
            default:
                string why = LibraryWrites.WhyNotNow(_session);
                return StageOutcome.Refused(why.Length > 0 ? why : CouldNotSave);
        }
    }
}
