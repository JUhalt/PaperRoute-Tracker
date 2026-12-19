using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions;

// The colour of a submission's outcome line (EditManuscriptForm.vb:3836-3851,
// OutcomeColor): muted while it awaits a decision or after a rejection,
// green when accepted, amber otherwise. A selected row's line is drawn in
// the secondary text colour, which the view's style gives it.
public enum SubmissionOutcomeTone
{
    Muted,
    Accepted,
    Other,
}

// One row of the Submissions list (EditManuscriptForm.vb:3770-3834, the
// drawn row, and :3529-3580, the row's text a screen reader reads): the
// journal in bold, "Submitted <date>  ·  <ID>", and the outcome. It holds the
// submission's id, never the submission, because the working copy is a new
// object graph after each load, discard and save.
public sealed class SubmissionRow : ObservableObject
{
    // The dates on the drawn row and in the row's text.
    public const string ShortDate = "MMM d, yyyy";

    public const string MonthDay = "MMM d";

    public const string AwaitingDecision = "Awaiting decision";

    private string _journal = string.Empty;
    private string _datesLine = string.Empty;
    private string _outcome = string.Empty;
    private SubmissionOutcomeTone _tone;
    private string _automationName = string.Empty;

    internal SubmissionRow(Guid id)
    {
        Id = id;
    }

    public Guid Id { get; }

    // The journal's name, in bold.
    public string Journal
    {
        get => _journal;
        private set => SetProperty(ref _journal, value);
    }

    // "Submitted Mar 2, 2026  ·  JCS-2026-1234".
    public string DatesLine
    {
        get => _datesLine;
        private set => SetProperty(ref _datesLine, value);
    }

    // "Awaiting decision", "Awaiting decision  ·  follow up Apr 1", or the
    // latest decision and its date.
    public string Outcome
    {
        get => _outcome;
        private set => SetProperty(ref _outcome, value);
    }

    public SubmissionOutcomeTone Tone
    {
        get => _tone;
        private set
        {
            if (SetProperty(ref _tone, value))
            {
                OnPropertyChanged(nameof(IsMuted));
                OnPropertyChanged(nameof(IsAccepted));
                OnPropertyChanged(nameof(IsOther));
            }
        }
    }

    public bool IsMuted => Tone == SubmissionOutcomeTone.Muted;

    public bool IsAccepted => Tone == SubmissionOutcomeTone.Accepted;

    public bool IsOther => Tone == SubmissionOutcomeTone.Other;

    // Today's list item text (FormatSubmission), which a screen reader reads
    // for the row.
    public string AutomationName
    {
        get => _automationName;
        private set => SetProperty(ref _automationName, value);
    }

    public override string ToString() => AutomationName;

    // The row's text from the submission as the working copy holds it.
    internal void Show(JournalSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        string journal = submission.JournalName ?? string.Empty;
        Journal = journal;
        string dates = "Submitted " + submission.SubmittedDate.ToString(ShortDate, CultureInfo.CurrentCulture);
        if (!string.IsNullOrWhiteSpace(submission.ManuscriptNumber))
        {
            dates += Dot + submission.ManuscriptNumber;
        }

        DatesLine = dates;
        EditorialDecisionEvent? latest = ManuscriptAttentionService.GetLatestDecision(submission);
        if (latest is null)
        {
            Outcome = submission.FollowUpDate is DateTime followUp
                ? AwaitingDecision + Dot + "follow up " + followUp.ToString(MonthDay, CultureInfo.CurrentCulture)
                : AwaitingDecision;
            Tone = SubmissionOutcomeTone.Muted;
        }
        else
        {
            Outcome = EditorialDecisionDisplayService.Format(latest.Decision) + Dot + latest.DecisionDate.ToString(ShortDate, CultureInfo.CurrentCulture);
            Tone = ManuscriptAttentionService.IsRejectionDecision(latest.Decision) ? SubmissionOutcomeTone.Muted
                : latest.Decision == EditorialDecision.Accepted ? SubmissionOutcomeTone.Accepted
                : SubmissionOutcomeTone.Other;
        }

        AutomationName = Text(submission);
    }

    // Today's list item text (EditManuscriptForm.vb:3529-3580).
    public static string Text(JournalSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        string result = submission.SubmittedDate.ToString(ShortDate, CultureInfo.CurrentCulture) + " - " + submission.JournalName;
        if (!string.IsNullOrWhiteSpace(submission.ManuscriptNumber))
        {
            result += " - " + submission.ManuscriptNumber;
        }

        if (!string.IsNullOrWhiteSpace(submission.Notes))
        {
            result += " - Notes";
        }

        if (!string.IsNullOrWhiteSpace(submission.PortalUrl))
        {
            result += " - Portal";
        }

        int decisions = submission.Decisions?.Count ?? 0;
        if (submission.FollowUpDate is DateTime followUp && decisions == 0)
        {
            result += " - Follow-up " + followUp.ToString(MonthDay, CultureInfo.CurrentCulture);
        }

        if (decisions > 0)
        {
            result += " - " + decisions.ToString(CultureInfo.CurrentCulture) + (decisions == 1 ? " decision" : " decisions");
        }

        int files = submission.Correspondence?.Count ?? 0;
        if (files > 0)
        {
            result += " - " + files.ToString(CultureInfo.CurrentCulture) + (files == 1 ? " file" : " files");
        }

        return result;
    }

    // "  ·  ", today's separator.
    private static string Dot => "  " + '·' + "  ";
}
