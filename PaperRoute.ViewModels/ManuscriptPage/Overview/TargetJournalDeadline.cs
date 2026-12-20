using System.Globalization;
using PaperRoute.ViewModels.ManuscriptPage.Submissions.Decisions;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The Manuscript card's Revision deadline line (build 9's design O1, parity
// row 32; EditManuscriptForm.vb:2426-2512): today's texts, from the stage
// shown in the stage list (a held stage included). Its Set / Edit... and the
// decision editor under the line (EditManuscriptForm.vb:2515-2633) are the
// decisions item's (#427, build 12, DECISIONS; RevisionDeadlineEditing).
public sealed partial class OverviewSection
{
    public const string DeadlineOnlyInRevision = "Available when stage is Revision";

    public const string DeadlineNotSet = "Not set";

    public const string LegacyDeadline = " (legacy record)";

    // The date's form, today's.
    public const string DateFormat = "MMMM d, yyyy";

    private RevisionDeadlineEditing? _revisionDeadline;

    // The latest decision's deadline; else the record's own, a legacy one;
    // else "Not set". Off the Revision stage, "Available when stage is
    // Revision".
    public string RevisionDeadlineText
    {
        get
        {
            Manuscript working = _frame.Copy.Working;
            PaperStage shown = SelectedStage?.Stage ?? working.CurrentStage;
            if (shown != PaperStage.Revision)
            {
                return DeadlineOnlyInRevision;
            }

            EditorialDecisionEvent? decision = ManuscriptAttentionService.GetLatestDecision(ManuscriptAttentionService.GetLatestSubmission(working));
            if (decision?.RevisionDeadline is DateTime deadline)
            {
                return deadline.ToString(DateFormat, CultureInfo.CurrentCulture);
            }

            return working.RevisionDeadline is DateTime legacy
                ? legacy.ToString(DateFormat, CultureInfo.CurrentCulture) + LegacyDeadline
                : DeadlineNotSet;
        }
    }

    // == Revision deadline: Set / Edit... and the decision editor in place (#427, build 12, DECISIONS) ==

    // Set / Edit... and the decision editor it opens under the line.
    public RevisionDeadlineEditing RevisionDeadline => _revisionDeadline ??= MakeRevisionDeadline();

    // Its decision editor is open, which keeps the Submissions section's editors closed.
    internal bool IsEditingRevisionDeadline => _revisionDeadline?.IsEditing == true;

    private void RefreshDeadline() => OnPropertyChanged(nameof(RevisionDeadlineText));

    partial void RefreshRevisionDeadlineEditing() => _revisionDeadline?.Refresh();

    partial void HasPendingInRevisionDeadline(ref bool pending) => pending |= _revisionDeadline?.HasPendingInput() == true;

    // Save (step 3): an editor with nothing typed closes; a draft takes
    // nothing, as a decision not kept cannot go into one.
    partial void ApplyPendingOfRevisionDeadline(PendingUse use)
    {
        if (use == PendingUse.Save)
        {
            _revisionDeadline?.CloseIfUntouched();
        }
    }

    partial void ClearPendingOfRevisionDeadline() => _revisionDeadline?.Clear();

    partial void ProblemsOfRevisionDeadline(List<FieldProblem> found) => _revisionDeadline?.AddProblems(found);

    private RevisionDeadlineEditing MakeRevisionDeadline()
    {
        var editing = new RevisionDeadlineEditing(_frame, SectionKey);
        editing.PendingChanged += (_, _) => RaisePendingChanged();
        return editing;
    }
}
