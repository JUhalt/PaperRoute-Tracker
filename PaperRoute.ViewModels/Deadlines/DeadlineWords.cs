using System.Globalization;

namespace PaperRoute.ViewModels.Deadlines;

// The Deadlines page's words (#432, build 17), today's, word for word: the
// page (Form1.Deadlines.vb:67-305), a row (Controls\DeadlineRow.vb:173-245),
// the four counts (Controls\DeadlineGlance.vb:17, 49-51), the date choices
// that were the Postpone window (Forms\DeadlineDateForm.vb) and the lines
// each action leaves (Form1.Deadlines.vb:381-502).
public static class DeadlineWords
{
    public const string PageTitle = "Deadlines";

    // The line under the title after the date (Form1.Deadlines.vb:67-70).
    public const string DescriptionEnd = ". Revision deadlines, journal follow-ups, your reminders, unfinished preparation, and possible publications.";

    public const string FilterPlaceholder = "Filter by manuscript or journal";

    public const string FilterName = "Filter deadlines";

    public const string ExportCalendarText = "Export Calendar...";

    public const string ExportCalendarHelp = "Saves the dated items as an .ics file for Outlook, Google Calendar, or Apple Calendar.";

    public const string AddReminderText = "+ Add Reminder";

    public const string AddReminderName = "Add Reminder";

    public const string GlanceName = "At a glance";

    public const string ChipsName = "Show";

    public const string ListName = "Deadlines";

    public const string NothingNeedsAction = "Nothing needs action right now. Revision deadlines, journal follow-ups, your reminders, and unfinished submission preparation appear here.";

    public const string NothingMatches = "Nothing matches this filter.";

    // What a command of this page that a later step of #432 builds (Add and
    // Edit Reminder, the calendar export, the publication match's actions)
    // says while it is off, worded as a page being built's sentence.
    public const string BeingBuilt = "This action is being built in issue #432.";

    // The four counts' captions, in order (DeadlineGlance.vb:17).
    public static IReadOnlyList<string> GlanceCaptions { get; } = ["overdue", "due today", "in the next 7 days", "without a date"];

    // The actions (Form1.Deadlines.vb:312-353).
    public const string Open = "Open";
    public const string OpenManuscript = "Open Manuscript";
    public const string OpenReadiness = "Open Readiness";
    public const string Postpone = "Postpone...";
    public const string SetDeadline = "Set Deadline...";
    public const string ClearFollowUp = "Clear Follow-up...";
    public const string Done = "Done";
    public const string EditReminder = "Edit Reminder...";
    public const string ReviewMatch = "Review Match";
    public const string MarkPublished = "Mark Published...";
    public const string IgnoreMatch = "Ignore Match";

    // The date choices (DeadlineDateForm.vb:65-104, 159-166).
    public const string NewDateName = "New date";
    public const string PickADate = "Pick a date";
    public const string Cancel = "Cancel";

    // Clear Follow-up's question (Form1.Deadlines.vb:459-475).
    public const string ClearCaption = "Clear Follow-up";

    // The line of a Deadlines page that is kept past midnight carries the new
    // date (Form1.Deadlines.vb:67-70, 205-209).
    public static string Description(DateTime today) =>
        today.ToString("dddd, MMMM d, yyyy", CultureInfo.CurrentCulture) + DescriptionEnd;

    // A chip: its name, two spaces and its count (Form1.Deadlines.vb:227).
    public static string ChipText(string label, int count) => label + "  " + Count(count);

    // A group's heading, two spaces and its count (Form1.Deadlines.vb:254, 300-308).
    public static string GroupHeading(DeadlineGroup group) => group switch
    {
        DeadlineGroup.Overdue => "OVERDUE",
        DeadlineGroup.Today => "TODAY",
        DeadlineGroup.Next7Days => "NEXT 7 DAYS",
        DeadlineGroup.Later => "LATER",
        _ => "NO DATE",
    };

    // The Done line (Form1.Deadlines.vb:267-281): its words before the link,
    // the link, and what a screen reader calls the link.
    public static string DoneLineText(int count) =>
        "Done in the last " + Count(DeadlineService.DoneDays) + " days: " + Count(count) + "  ·  ";

    public static string DoneLink(bool shown) => shown ? "Hide" : "Show";

    public static string DoneLinkName(bool shown) => shown ? "Hide done items" : "Show done items";

    // "3 days ago", "today", "in 5 days"; for Done, when it was done (DeadlineRow.vb:212-229).
    public static string WhenText(DeadlineItem item, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(item);
        if (item.Group == DeadlineGroup.Done && item.CompletedDate.HasValue)
        {
            return "done " + item.CompletedDate.Value.ToString("MMM d", CultureInfo.CurrentCulture);
        }

        if (!item.DueDate.HasValue)
        {
            return "no date";
        }

        int days = (item.DueDate.Value.Date - today.Date).Days;
        return days switch
        {
            0 => "today",
            -1 => "yesterday",
            1 => "tomorrow",
            < 0 => (-days).ToString(CultureInfo.CurrentCulture) + " days ago",
            _ => "in " + days.ToString(CultureInfo.CurrentCulture) + " days",
        };
    }

    // The group a screen reader hears first (DeadlineRow.vb:202-210).
    public static string GroupText(DeadlineGroup group) => group switch
    {
        DeadlineGroup.Overdue => "Overdue",
        DeadlineGroup.Today => "Today",
        DeadlineGroup.NoDate => "No date",
        DeadlineGroup.Done => "Done",
        _ => string.Empty,
    };

    // Progress (DeadlineRow.vb:231-239).
    public static string ProgressText(DeadlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        string done = Count(item.ProgressDone) + " of " + Count(item.ProgressTotal);
        if (item.Kind == DeadlineKind.Preparation)
        {
            return done + (item.ProgressTotal == 1 ? " required checklist item resolved" : " required checklist items resolved");
        }

        string text = done + (item.ProgressTotal == 1 ? " comment addressed" : " comments addressed");
        return item.ProgressActive > 0 ? text + " · " + Count(item.ProgressActive) + " in progress" : text;
    }

    // The journal after the manuscript, when the title does not name it (DeadlineRow.vb:241-245).
    public static string JournalText(DeadlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return string.IsNullOrWhiteSpace(item.JournalName) || item.Title.Contains(item.JournalName, StringComparison.Ordinal)
            ? string.Empty
            : "  ·  " + item.JournalName;
    }

    // What a screen reader reads for a row (DeadlineRow.vb:193-200).
    public static string Describe(DeadlineItem item, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(item);
        var parts = new List<string> { GroupText(item.Group), WhenText(item, today), item.Title, item.ManuscriptTitle };
        if (!string.IsNullOrWhiteSpace(item.JournalName) && !item.Title.Contains(item.JournalName, StringComparison.Ordinal))
        {
            parts.Add(item.JournalName);
        }

        if (item.ProgressTotal > 0)
        {
            parts.Add(ProgressText(item));
        }

        return string.Join(", ", parts.Where(part => !string.IsNullOrWhiteSpace(part)));
    }

    // "More actions for <title>" (DeadlineRow.vb:173-177).
    public static string MoreName(DeadlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return "More actions for " + item.Title;
    }

    // The date choices: "Tomorrow  ·  Sat, Oct 17" (DeadlineDateForm.vb:75-85).
    public static string ChoiceText(string label, DateTime date) =>
        label + "  ·  " + date.ToString("ddd, MMM d", CultureInfo.CurrentCulture);

    // "Postpone to Oct 4" (DeadlineDateForm.vb:163-166).
    public static string ApplyText(string verb, DateTime date) => verb + " " + ShortDate(date);

    // The lines an action leaves once its save went through (Form1.Deadlines.vb:386-389, 472, 500).
    public static string Moved(string title, DateTime date) => "Moved \"" + title + "\" to " + ShortDate(date) + ".";

    public static string SetRevisionDeadline(DateTime date) => "Set the revision deadline to " + ShortDate(date) + ".";

    public static string ClearedFollowUp(string? journal) =>
        "Cleared the follow-up for " + (string.IsNullOrWhiteSpace(journal) ? "the submission" : journal) + ".";

    public static string MarkedDone(string title) => "Marked \"" + title + "\" done.";

    public static string ClearQuestion(string? journal) =>
        "Clear the follow-up date for " + (string.IsNullOrWhiteSpace(journal) ? "this submission" : journal) + "?"
        + Environment.NewLine + Environment.NewLine
        + "The submission stays as it is; only its follow-up date is removed.";

    // The date choices' heading, note and verb for the item (Form1.Deadlines.vb:400-421).
    public static (string Heading, string Note, string Verb) PostponeWords(DeadlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        switch (item.Kind)
        {
            case DeadlineKind.FollowUp:
                return ("Postpone the follow-up",
                    "This changes the follow-up date on the " + (string.IsNullOrWhiteSpace(item.JournalName) ? "journal" : item.JournalName) + " submission. The manuscript page shows the same date.",
                    "Postpone to");
            case DeadlineKind.Revision when item.DueDate.HasValue:
                return ("Postpone the revision deadline",
                    "This changes the revision deadline on the editorial decision. The manuscript page shows the same date.",
                    "Postpone to");
            case DeadlineKind.Revision:
                return ("Set the revision deadline",
                    "The deadline is saved on the latest editorial decision, as if you had entered it there.",
                    "Set to");
            default:
                return ("Postpone the reminder", "This changes the reminder's date.", "Postpone to");
        }
    }

    public static string ShortDate(DateTime date) => date.ToString("MMM d", CultureInfo.CurrentCulture);

    private static string Count(int count) => count.ToString(CultureInfo.CurrentCulture);
}
