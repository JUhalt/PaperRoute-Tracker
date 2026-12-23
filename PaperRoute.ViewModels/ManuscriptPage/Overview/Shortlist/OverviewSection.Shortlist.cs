using PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The Overview's Journal shortlist card (#424, build 9, SHORTLIST): the
// section's partial methods for it, under the section's anchor of the same
// name. The card is made when it is first shown or read, and the section's
// hooks reach it from then on: its rows follow the copy's Changed, its open
// editor is the section's pending input and stops Save while it holds typed
// values, and a load, a discard, a save or a No on leaving closes it.
public sealed partial class OverviewSection
{
    private JournalShortlist? _shortlist;

    // The card, under the Manuscript card; not on a new manuscript, whose
    // page is today's Add Manuscript dialog, which has none.
    public JournalShortlist Shortlist => _shortlist ??= MakeShortlist();

    public bool ShowsShortlist => !IsNewManuscript;

    // Its editor is open, which keeps the Readiness & Packets section's
    // editors closed (#428, build 13, PACKETS).
    internal bool IsEditingShortlist => _shortlist?.IsEditing == true;

    partial void RefreshShortlist()
    {
        _shortlist?.Refresh();
        OnPropertyChanged(nameof(ShowsShortlist));
    }

    partial void HasPendingInShortlist(ref bool pending) => pending |= _shortlist?.HasPendingInput() == true;

    // Save (step 3): an editor with nothing changed closes; a draft takes
    // nothing, as the editor's values are not kept until Add or OK.
    partial void ApplyPendingOfShortlist(PendingUse use)
    {
        if (use == PendingUse.Save)
        {
            _shortlist?.CloseIfUntouched();
        }
    }

    partial void ClearPendingOfShortlist() => _shortlist?.Clear();

    partial void ProblemsOfShortlist(List<FieldProblem> found) => _shortlist?.AddProblems(found);

    private JournalShortlist MakeShortlist()
    {
        var shortlist = new JournalShortlist(_frame, this);
        shortlist.PendingChanged += (_, _) => RaisePendingChanged();
        return shortlist;
    }
}
