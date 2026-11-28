namespace PaperRoute.ViewModels.ManuscriptPage;

// What is asked of the manuscript page before it is left or its record put
// aside (build 9's design, 2.2 and 3.3): by the shell's leave guard
// (IPage.CanLeaveAsync) and its close, and later by a backup, a restore and
// the update offer (PageGuardSites lists every place). The frame implements
// it. Recovery joins in R1, where this interface takes the recovery
// design's draft source as its base.
public interface IPageGuard
{
    // Something on the page is unsaved, pending input included. Recomputed
    // each time it is read, never taken from the bar.
    bool HasUnsavedWork { get; }

    // The save question, when something is unsaved: true to go on (nothing
    // unsaved, Yes and the save went through, or No), false to stay. No to
    // a leave drops the unsaved work; No to a backup keeps it on the page.
    Task<bool> ConfirmLeaveAsync(LeaveKind kind);

    // Ctrl+S and the question's Yes: true when nothing is left to save.
    Task<bool> SaveAsync();

    // Drops the working copy and pending input, writing nothing: after No
    // to a leave, or a Delete. The page shows no record until it is opened again.
    void Abandon();
}
