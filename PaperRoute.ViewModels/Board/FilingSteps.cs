namespace PaperRoute.ViewModels.Board;

// The pure steps of the Board's card actions over one live record (build 8,
// BD2): Move to File Drawer, Restore to Pipeline, their Undo and the title a
// result names. They change the record in memory, as today's app does, and
// touch no disk and no window; the Board's write path (BD5) runs a step,
// then saves the whole library through the session's SaveAsync, and takes
// the step back with its token when that save is refused.
//
// Today's code is Form1.vb MoveToFileDrawer (:3788-3864; the fields and the
// event :3813-3851, the stamp :3844) and RestoreToPipeline (:3867-3917; the
// stamp :3897), with PaperRoute.Tests\FileDrawerTests.vb as the reference.
// The one change: the date is the caller's. The Board's write path (BD5)
// passes CoreClock.Now, where today's app reads DateTime.Now (the Board design's own change, so a
// test can fix it); each new event is stamped by
// ChronologyProvenanceService.StampCreated, as today.
//
// The token is shaped by three defaults the Board design took without
// asking: card actions save at once, so the token must outlive that save;
// Undo is offered for Restore as well as for Move, so one token serves both;
// and one Undo is offered at a time, so a token is one action, never a list.
// It names the added event by reference. A save does not disturb that
// reference: the save's in-place normalisers leave History and the filing
// fields alone (PaperRoute.Core ManuscriptRepository.vb Save, :1066-1074),
// so the token still finds its event after the save (shown with a real save
// in BD5 and BD7).
internal static class FilingSteps
{
    // Today's history note of a move (Form1.vb :3822-3833).
    internal const string MovedNote = "Moved to File Drawer.";

    // Form1.vb MoveToFileDrawer: the location, the date, the reason trimmed,
    // and one event "Moved to File Drawer." (plus " Reason: <reason>" when a
    // reason was given) dated as the filing, at the current stage, stamped.
    public static UndoToken File(Manuscript manuscript, string? reason, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(manuscript);

        FilingFields before = FilingFields.Of(manuscript);
        string trimmed = (reason ?? string.Empty).Trim();

        manuscript.Location = ManuscriptLocation.FileDrawer;
        manuscript.FileDrawerDate = now;
        manuscript.FileDrawerReason = trimmed;

        string note = trimmed.Length == 0 ? MovedNote : MovedNote + " Reason: " + trimmed;
        HistoryEvent added = AddStampedEvent(manuscript, now, note);
        return new UndoToken(manuscript, before, FilingFields.Of(manuscript), added);
    }

    // Form1.vb RestoreToPipeline: no question; the note keeps when and why
    // the record was filed (#202), read before the fields are cleared; then
    // the Pipeline, no date, no reason, and one event dated now, at the
    // current stage, stamped.
    public static UndoToken Restore(Manuscript manuscript, DateTime now)
    {
        ArgumentNullException.ThrowIfNull(manuscript);

        FilingFields before = FilingFields.Of(manuscript);
        string note = ManuscriptLifecycleService.WithFiledClause(
            ManuscriptAttentionService.RestoredFromFileDrawerNote,
            manuscript.FileDrawerDate,
            manuscript.FileDrawerReason);

        manuscript.Location = ManuscriptLocation.Pipeline;
        manuscript.FileDrawerDate = null;
        manuscript.FileDrawerReason = string.Empty;

        HistoryEvent added = AddStampedEvent(manuscript, now, note);
        return new UndoToken(manuscript, before, FilingFields.Of(manuscript), added);
    }

    // True while the action can still be taken back: the token is this
    // record's, its location, date and reason are still the ones the action
    // left, and the event it added is still in its history. Whether the
    // library still holds the record is the caller's to check (BD5 and BD7),
    // and a reloaded copy of the record never matches a token.
    public static bool CanUndo(Manuscript manuscript, UndoToken token)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(token);

        return ReferenceEquals(manuscript, token.Record)
            && FilingFields.Of(manuscript) == token.After
            && IndexOfAdded(manuscript, token) >= 0;
    }

    // Puts the location, date and reason back as they were and removes the
    // one event the action added; nothing else changes and no note is added.
    // A record changed since is refused: false, and nothing changes.
    public static bool Undo(Manuscript manuscript, UndoToken token)
    {
        if (!CanUndo(manuscript, token))
        {
            return false;
        }

        manuscript.History.RemoveAt(IndexOfAdded(manuscript, token));
        manuscript.Location = token.Before.Location;
        manuscript.FileDrawerDate = token.Before.Date;
        manuscript.FileDrawerReason = token.Before.Reason;
        return true;
    }

    // The title a result names, as today's lines name it ('Moved "X" to the
    // File Drawer.', Form1.vb :3856; 'Restored "X" to the Pipeline.', :3909):
    // trimmed, or "(Untitled manuscript)" (ReminderService.vb :465).
    public static string ResultTitle(Manuscript manuscript) => ReminderService.SafeManuscriptTitle(manuscript);

    private static HistoryEvent AddStampedEvent(Manuscript manuscript, DateTime eventDate, string note)
    {
        var added = new HistoryEvent
        {
            EventDate = eventDate,
            Stage = manuscript.CurrentStage,
            Note = note,
        };
        ChronologyProvenanceService.StampCreated(added);
        manuscript.History.Add(added);
        return added;
    }

    private static int IndexOfAdded(Manuscript manuscript, UndoToken token) =>
        manuscript.History.FindIndex(item => ReferenceEquals(item, token.Added));
}

// A record's place and filing fields, as an action found or left them.
internal readonly record struct FilingFields(ManuscriptLocation Location, DateTime? Date, string Reason)
{
    public static FilingFields Of(Manuscript manuscript) =>
        new(manuscript.Location, manuscript.FileDrawerDate, manuscript.FileDrawerReason);
}

// What one Move or Restore changed: the record, its fields before and after,
// and the history event it added, by reference.
internal sealed class UndoToken
{
    internal UndoToken(Manuscript record, FilingFields before, FilingFields after, HistoryEvent added)
    {
        Record = record;
        Before = before;
        After = after;
        Added = added;
    }

    public Manuscript Record { get; }

    public FilingFields Before { get; }

    public FilingFields After { get; }

    public HistoryEvent Added { get; }
}
