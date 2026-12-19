using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage;

// What the third wave's sections and the recovery drafts (#424, #426, #427,
// #429) reach in the frame, laid down before them so that no two of them
// change the same lines (wave 3 groundwork).
//
// A section is an IManuscriptSection, given in ManuscriptSections.Made: the
// frame already asks every section for its pending input (the Unsaved
// changes bar and the leave question), its problems (Save's step 5) and its
// refresh (the copy's Changed). Work of an item that is the frame's own, not
// one section's, goes into the partial methods below: each item implements
// only its own, in its own file (ManuscriptEditorViewModel.<Item>.cs, in its
// own folder), as OverviewSection's cards do. A partial method nobody
// implements is not compiled, so a hook costs nothing until its build.
public sealed partial class ManuscriptEditorViewModel
{
    // One way from the page to another place, for every section and the
    // frame: a page (PageRequest.ForPage), another manuscript, or a section of
    // this one (PageRequest.ManuscriptAt). Refused, false, while library work
    // runs, as the shell refuses every move then (shell design 2.6). With the
    // shell's navigator the request goes through it, so the leave question,
    // the history and the origin work as for every other move; a section of
    // the manuscript shown is no new place (PageRequest.SamePlace), so it is
    // no history entry and asks nothing. A frame with no shell (the frame's
    // own tests) shows a section of its own record and refuses the rest.
    public Task<bool> GoAsync(PageRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (IsLibraryBusy)
        {
            return Task.FromResult(false);
        }

        if (_navigator is { } navigator)
        {
            return navigator.GoAsync(request);
        }

        bool here = request.Page == PageKey.Manuscript && _shownId is Guid shown && request.ManuscriptId == shown;
        return Task.FromResult(here && request.Section is { Length: > 0 } section && ShowSection(section));
    }

    // Pending input of the frame's own (the bar and the leave question).
    private bool FramePending()
    {
        bool pending = false;

        // == Versions (#426, build 11, VERSIONS) ==
        HasPendingInVersions(ref pending);

        // == Submissions (#427, build 12, SUBMISSIONS) ==
        HasPendingInSubmissions(ref pending);

        // == Route (#429, build 14, ROUTE) ==
        HasPendingInRoute(ref pending);

        return pending;
    }

    // Problems of the frame's own that stop Save (step 5).
    private void FrameProblems(List<FieldProblem> found)
    {
        // == Versions (#426, build 11, VERSIONS) ==
        ProblemsOfVersions(found);

        // == Submissions (#427, build 12, SUBMISSIONS) ==
        ProblemsOfSubmissions(found);

        // == Route (#429, build 14, ROUTE) ==
        ProblemsOfRoute(found);
    }

    // After the copy's Changed, beside the sections' Refresh.
    private void FrameRefresh()
    {
        // == Versions (#426, build 11, VERSIONS) ==
        RefreshOfVersions();

        // == Submissions (#427, build 12, SUBMISSIONS) ==
        RefreshOfSubmissions();

        // == Route (#429, build 14, ROUTE) ==
        RefreshOfRoute();
    }

    // After this page's save of the record went through (step 9), and after
    // its edits were dropped (Discard, or No to the leave question).
    private void FrameSaved(Guid id)
    {
        // == Versions: managed copies are committed only by the page's Save (#426, build 11, VERSIONS) ==
        PageSavedForVersions(id);

        // == Recovery drafts: the page's draft goes once its record is saved (#424, build 9, DRAFTS) ==
        PageSavedForDrafts(id);
    }

    private void FrameDiscarded(Guid id)
    {
        // == Versions (#426, build 11, VERSIONS) ==
        PageDiscardedForVersions(id);

        // == Recovery drafts (#424, build 9, DRAFTS) ==
        PageDiscardedForDrafts(id);
    }

    partial void HasPendingInVersions(ref bool pending);

    partial void HasPendingInSubmissions(ref bool pending);

    partial void HasPendingInRoute(ref bool pending);

    partial void ProblemsOfVersions(List<FieldProblem> found);

    partial void ProblemsOfSubmissions(List<FieldProblem> found);

    partial void ProblemsOfRoute(List<FieldProblem> found);

    partial void RefreshOfVersions();

    partial void RefreshOfSubmissions();

    partial void RefreshOfRoute();

    partial void PageSavedForVersions(Guid id);

    partial void PageSavedForDrafts(Guid id);

    partial void PageDiscardedForVersions(Guid id);

    partial void PageDiscardedForDrafts(Guid id);

    // == Submissions: a held stage that needs a submission stops Save and opens Record and Save (#427, build 12, SUBMISSIONS) ==
    // Called at Save's step 6 after StageMessage is set, with the attempt
    // that stopped.
    partial void HeldStageStoppedSave(SaveAttempt attempt);
}
