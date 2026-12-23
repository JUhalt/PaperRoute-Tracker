using PaperRoute.ViewModels.ManuscriptPage.Overview.TagsLinks;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The Overview's Type and tags card and its Links card (#424, build 9,
// TAGSLINKS): the section's partial methods for them, under the section's
// anchor of the same name. Each card is made when it is first shown or read,
// and the section's hooks reach it from then on: its chips, boxes and rows
// follow the copy's Changed; text in the tag box, text typed in the Links
// card's boxes and an open link editor are the section's pending input; Save
// joins what is complete and stops on the rest; and a load, a discard, a
// save or a No on leaving clears them.
public sealed partial class OverviewSection
{
    private TypeAndTags? _typeAndTags;
    private ManuscriptLinks? _links;

    // The Type and tags card, between the shortlist and the File Drawer card
    // as in 1.0.x (EditManuscriptForm.vb:1693-1697).
    public TypeAndTags TypeAndTags => _typeAndTags ??= MakeTypeAndTags();

    // The Links card, under the Manuscript card, whose Links row opened the
    // window in 1.0.x (EditManuscriptForm.vb:1307).
    public ManuscriptLinks Links => _links ??= MakeLinks();

    // Neither card is on a new manuscript, whose page is today's Add
    // Manuscript dialog, which has no type, tags or links.
    public bool ShowsTagsAndLinks => !IsNewManuscript;

    // A related link is open in its editor, which keeps the Overview's other
    // editors closed, as they keep this one (ManuscriptLinks.CanAct).
    internal bool IsEditingLink => _links?.IsEditing == true;

    partial void RefreshTagsLinks()
    {
        _typeAndTags?.Refresh();
        _links?.Refresh();
        OnPropertyChanged(nameof(ShowsTagsAndLinks));
    }

    partial void HasPendingInTagsLinks(ref bool pending) =>
        pending |= _typeAndTags?.HasPendingInput() == true || _links?.HasPendingInput() == true;

    partial void ApplyPendingOfTagsLinks(Manuscript target, PendingUse use)
    {
        _typeAndTags?.ApplyPending(target, use);
        _links?.ApplyPending(target, use);
    }

    partial void ClearPendingOfTagsLinks()
    {
        _typeAndTags?.Clear();
        _links?.Clear();
    }

    partial void ProblemsOfTagsLinks(List<FieldProblem> found) => _links?.AddProblems(found);

    private TypeAndTags MakeTypeAndTags()
    {
        var card = new TypeAndTags(_frame, this);
        card.PendingChanged += (_, _) => RaisePendingChanged();
        return card;
    }

    private ManuscriptLinks MakeLinks()
    {
        var card = new ManuscriptLinks(_frame, this);
        card.PendingChanged += (_, _) => RaisePendingChanged();
        card.PropertyChanged += (_, e) =>
        {
            if (e.PropertyName == nameof(ManuscriptLinks.IsEditing))
            {
                _shortlist?.LinkEditorChanged();
                _revisionDeadline?.Refresh();
                _frame.OverviewEditorChanged();
            }
        };
        return card;
    }
}
