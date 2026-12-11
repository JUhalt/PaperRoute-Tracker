using System.Globalization;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.Shell;

// The library save's words in the window (library save window design W-1,
// W-10 and W-11; build issues #422 and #423), today's, and the one helper
// every writer of the library calls in place of the session's SaveAsync, so
// that each save shows its result line as today's SaveManuscripts does
// (Form1.vb:1590-1665). Every writer awaits the helper before its next step:
// a move or a write started before it has returned is refused while the save
// runs (Navigator, the session's own one-piece-of-work rule).
public static class LibrarySaveReport
{
    // The status line while library work runs (Form1.vb:1609).
    public const string SavingText = "Saving your library...";

    // The standing notice of a failed save, until a save succeeds: today's
    // status text forced over every other while a save has failed
    // (Form1.vb:76-77, 655-661), now a notice that stays (the surface map's
    // "a failed save stays visible until the next save succeeds").
    public const string NotSavedWarning = "Warning: latest changes were not saved.";

    // The key the standing notice is shown and withdrawn under.
    public const string FailedNoticeKey = "save-failed";

    // Today's failure box's first line (Form1.vb:1649), the line itself when
    // no message is known.
    public const string CouldNotSaveText = "PaperRoute could not save your data.";

    // The failure box's two lines as one status line (map row 26: "in-window
    // notice", a change from today's box, named in the design): the first
    // line's words, then the exception's message.
    public static string CouldNotSave(string? message) =>
        string.IsNullOrWhiteSpace(message)
            ? CouldNotSaveText
            : "PaperRoute could not save your data: " + message;

    // Today's success line (Form1.vb:1625-1639): "Saved locally - " and the
    // time as h:mm tt in the current culture, then ". " and the repository's
    // warning when a file in use kept a folder in place.
    public static string SavedLocally(DateTime now, string? warning) =>
        "Saved locally - " + now.ToString("h:mm tt", CultureInfo.CurrentCulture)
        + (string.IsNullOrWhiteSpace(warning) ? string.Empty : ". " + warning);

    // A writer's own line after a save that went through, with the save's
    // warning appended after a space, as today's ReportSavedAction does
    // (Form1.vb:3924-3941).
    public static string WithWarning(string line, string? warning)
    {
        ArgumentNullException.ThrowIfNull(line);
        return string.IsNullOrWhiteSpace(warning) ? line : line + " " + warning;
    }

    // The standing notice of a failed save: a Failure with no buttons.
    public static StandingNotice NotSavedNotice { get; } = new(FailedNoticeKey, NotSavedWarning, NoticeKind.Failure, []);

    // Saves the library through the session and shows its line: Saved, the
    // success line with its warning; Failed, the failure line; Refused,
    // nothing, as today's refused save shows nothing (Form1.vb:1617-1621).
    // While it runs the shell shows the busy line and holds input; the
    // standing notice follows the session's SaveFailed (ShellViewModel).
    //
    // A listener of the session's events that throws faults the save's task
    // after the save has ended, and its outcome is lost: the line then comes
    // from the session's state, after the shell has read that state again
    // (the busy line given back, the standing notice): the failure's first
    // line when SaveFailed, else the success line with no warning. Then the
    // fault goes on. A cancelled token throws before anything is
    // written, with no line. The clock is the core's unless a test gives one.
    public static async Task<SaveOutcome> SaveAndReportAsync(ILibrarySession session, IInteractions interactions, CancellationToken cancel, Func<DateTime>? clock = null)
    {
        ArgumentNullException.ThrowIfNull(session);
        ArgumentNullException.ThrowIfNull(interactions);
        Func<DateTime> now = clock ?? (static () => CoreClock.Now);
        SaveOutcome outcome;
        try
        {
            outcome = await session.SaveAsync(cancel);
        }
        catch (Exception fault) when (fault is not OperationCanceledException and not OutOfMemoryException)
        {
            (interactions as ShellViewModel)?.ReadLibraryState();
            interactions.Notice(session.SaveFailed ? CouldNotSaveText : SavedLocally(now(), warning: null));
            throw;
        }

        switch (outcome.Kind)
        {
            case SaveOutcomeKind.Saved:
                interactions.Notice(SavedLocally(now(), outcome.Warning));
                break;
            case SaveOutcomeKind.Failed:
                interactions.Notice(CouldNotSave(outcome.Message));
                break;
            default:
                break;
        }

        return outcome;
    }
}
