using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The Manuscript card's Revision deadline line (build 9's design O1, parity
// row 32; EditManuscriptForm.vb:2426-2512), read-only: today's texts, from
// the stage shown in the stage list (a held stage included). Its Set / Edit
// button and the deadline editor come with unit 6 (#427, D13), so no button
// is shown here.
public sealed partial class OverviewSection
{
    public const string DeadlineOnlyInRevision = "Available when stage is Revision";

    public const string DeadlineNotSet = "Not set";

    public const string LegacyDeadline = " (legacy record)";

    // The date's form, today's.
    public const string DateFormat = "MMMM d, yyyy";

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

    private void RefreshDeadline() => OnPropertyChanged(nameof(RevisionDeadlineText));
}
