using System.Globalization;
using System.Text.RegularExpressions;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

// The journal shortlist's words and the rules its rows read, as 1.0.x has
// them (EditManuscriptForm.vb:1801-2136, Controls\JournalShortlistList.vb,
// Forms\JournalCandidateForm.vb). The statuses' names, the submission line,
// the next journal, the history and the facts come from PaperRoute.Core
// unchanged (JournalShortlistService, RouteAnalyticsService,
// JournalChoiceGuide, JournalFactsService).
public static partial class ShortlistTexts
{
    // The card (BuildShortlistGroup, :1808, 1871-1873, 1885). The empty text
    // ends with today's sentence on Find Journals..., which #422's Stage panel
    // brought (FINDDOI).
    public const string CardTitle = "Journal shortlist";

    public const string ListName = "Shortlisted journals";

    public const string EmptyText =
        "Add the journals you are considering for this manuscript, in your order of preference, with your reasons. " +
        "If a submission is rejected, PaperRoute offers the next one. " +
        "Not sure where to start? Find Journals... looks for journals that recently published work like this, using keywords you review first.";

    public const string AddText = "Add Journal...";

    // The link to the guide, on the card and in the editor (:1893; JournalCandidateForm.vb:206).
    public const string GuideText = "How to choose a journal";

    // A row's two buttons and its menu (JournalShortlistList.vb:74-75, 617-621).
    public const string EditText = "Edit...";

    public const string MakeTargetText = "Make Target Journal";

    public const string MoveUpText = "Move Up";

    public const string MoveDownText = "Move Down";

    public const string RemoveText = "Remove from Shortlist";

    // A row's details (ShortlistEntryFor, :1997-2017).
    public const string TargetDetail = "Target journal";

    public const string DetailSeparator = "  ·  ";

    public const int NoteLength = 90;

    // The offer after a rejection or a withdrawal (RefreshShortlist, :1944-1953).
    public const string OfferButtonText = "Make It the Target Journal";

    // Remove from Shortlist asks first: Yes and No, No the default. 1.0.x
    // removes at once; the build item (#424, SHORTLIST) asks for the
    // question, so a journal's reasons and checks are not lost to a slip.
    public const string RemoveCaption = "Remove from Shortlist";

    // The candidate editor (JournalCandidateForm.vb:84, 117-147, 268, 322-325).
    public const string AddHeading = "Add Journal to Shortlist";

    public const string EditHeading = "Shortlisted Journal";

    public const string JournalLabel = "Journal";

    public const string StatusLabel = "Status";

    public const string NotesLabel = "Why this journal";

    public const string AddButtonText = "Add";

    public const string OkButtonText = "OK";

    public const string CancelText = "Cancel";

    public const string ChooseJournal = "Choose or type a journal.";

    public const string HistoryPrefix = "Your history with this journal: ";

    // The attribution's two links (JournalCandidateForm.vb:163-169).
    public const string SourceLinkText = "thinkchecksubmit.org";

    public const string LicenseLinkText = "CC BY 4.0";

    public const string SourceName = "Source: Think. Check. Submit.";

    // Save stopped on the open editor's typed values, in the words of the
    // page's other editors (RevisionDeadlineEditing, NewPersonForm).
    public const string AddUnfinished = "Choose Add to keep this journal, or Cancel.";

    public const string EditUnfinished = "Choose OK to keep these changes, or Cancel.";

    // The system would not open a link (TargetJournal's words; the inventory's
    // messages 99 and 100 become an in-page line).
    public const string CouldNotOpenLink = "PaperRoute could not open the link.";

    public static string RemoveQuestion(string journal) =>
        "Remove " + journal + " from the shortlist?";

    public static string EditName(string journal) => "Edit " + journal;

    public static string MoreName(string journal) => "More actions for " + journal;

    // "2.  Preferred": the journal's place in the whole list, then its status.
    public static string StatusText(int index, CandidateStatus status) =>
        (index + 1).ToString(CultureInfo.CurrentCulture) + ".  " + JournalShortlistService.StatusName(status);

    // The note on one line, cut at 90 characters with an ellipsis (:2001-2002).
    // A line break of either system becomes one space, so a note written on
    // Windows reads the same on Linux and macOS.
    public static string ShortNote(string? notes)
    {
        string note = (notes ?? string.Empty).Trim().Replace("\r\n", " ", StringComparison.Ordinal).Replace('\n', ' ').Replace('\r', ' ');
        return note.Length > NoteLength ? note[..NoteLength].TrimEnd() + "\u2026" : note;
    }

    // "Desk rejected by X on Mar 1, 2026. Next on your shortlist: Y (Preferred)."
    public static string OfferText(RerouteOffer offer)
    {
        ArgumentNullException.ThrowIfNull(offer);
        string outcome = offer.Outcome switch
        {
            SubmissionOutcome.DeskRejected => "Desk rejected by ",
            SubmissionOutcome.Withdrawn => "Withdrawn from ",
            _ => "Rejected by ",
        };
        return outcome + offer.ClosedSubmission.JournalName +
            (offer.ClosedDate is DateTime closed ? " on " + closed.ToString("MMM d, yyyy", CultureInfo.CurrentCulture) : string.Empty) +
            ". Next on your shortlist: " + offer.NextCandidate.JournalName + " (" + JournalShortlistService.StatusName(offer.NextCandidate.Status) + ").";
    }

    // The evidence line's tip: the keywords searched and one example
    // (ShortlistEntryFor, :2007-2011).
    public static string EvidenceTip(CandidateEvidence? evidence)
    {
        if (evidence is null)
        {
            return string.Empty;
        }

        string keywords = "Keywords: " + string.Join(evidence.MatchAll ? " AND " : " OR ", (evidence.Keywords ?? []).Select(item => "\"" + item + "\""));
        List<EvidenceExample> examples = evidence.Examples ?? [];
        return examples.Count > 0 ? keywords + Environment.NewLine + "For example: " + examples[0].Title : keywords;
    }

    // Two journal names are the same journal: today's
    // RouteAnalyticsService.NameKey, trimmed, its runs of white space made one
    // space, upper case. The core's is not public, so the rule is here too.
    public static string NameKey(string? name) =>
        Spaces().Replace((name ?? string.Empty).Trim(), " ").ToUpperInvariant();

    public static bool SameJournal(string? one, string? other) =>
        string.Equals(NameKey(one), NameKey(other), StringComparison.Ordinal);

    [GeneratedRegex(@"\s+")]
    private static partial Regex Spaces();
}
