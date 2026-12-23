using System.Globalization;

namespace PaperRoute.ViewModels.Deadlines.Reminders;

// The words of Add and Edit Reminder and of Export Calendar (#432, build 17,
// DEADLINEREMIND), today's, word for word: the reminder window
// (Forms\ReminderEditForm.vb) that is now the add row and the row's editor
// (target map 5b, row 50), and the calendar export (Form1.Deadlines.vb:563-593).
public static class ReminderEditWords
{
    // The window's titles, now the editors' headings (ReminderEditForm.vb:84-90).
    public const string AddHeading = "Add Reminder";

    public const string EditHeading = "Edit Reminder";

    // The labels, in today's order (:179-233).
    public const string ManuscriptLabel = "Manuscript";

    public const string DueDateLabel = "Due date";

    public const string ReminderLabel = "Reminder";

    public const string NotesLabel = "Notes";

    // The buttons (:249-265).
    public const string AddButton = "Add Reminder";

    public const string SaveButton = "Save Changes";

    public const string Cancel = "Cancel";

    // A manuscript with no title (ManuscriptOption.ToString, :486-497).
    public const string UntitledManuscript = "(Untitled manuscript)";

    // The two problems, now beside their fields (:380-412; map rows 161 and 162: inline validation).
    public const string SelectManuscript = "Select a manuscript for this reminder.";

    public const string EnterDescription = "Enter a short reminder description.";

    // Add Reminder on a library with no manuscript (Form1.Deadlines.vb:507-510;
    // map row 13, "not needed": + Add Reminder is off and says this).
    public const string AddAManuscriptFirst = "Add a manuscript before creating a reminder.";

    // Delete Reminder: the row menu's action and its question (no window of
    // today's deletes a reminder; the words follow Clear Follow-up's question).
    public const string DeleteReminder = "Delete Reminder...";

    public const string DeleteCaption = "Delete Reminder";

    // The calendar export (Form1.Deadlines.vb:563-593).
    public const string NothingToExport = "There are no dated items to export.";

    public const string PickerTitle = "Export PaperRoute Deadlines";

    public const string CalendarFileType = "iCalendar file (*.ics)";

    public const string SuggestedFileName = "PaperRoute-Deadlines.ics";

    public const string CouldNotCreate = "PaperRoute could not create the calendar file.";

    // An open add row or reminder editor with changes, when the page is left
    // or another row's editor asked for (today's window was modal: nothing
    // else could be done while it was open). Its notice offers Save and
    // Discard, as the Journals page's does.
    public const string UnsavedNoticeKey = "Deadlines.UnsavedReminder";

    public const string UnsavedNotice = "Your reminder is not saved. Save it, or discard it, before you go on.";

    // The same for a new date picked or typed in Postpone's choices.
    public const string UnsavedDateKey = "Deadlines.UnsavedDate";

    public const string UnsavedDateNotice = "Your new date is not saved. Save it, or discard it, before you go on.";

    public const string SaveAction = "Save";

    public const string DiscardAction = "Discard";

    public static string DeleteQuestion(string title) =>
        "Delete the reminder \"" + title + "\"?"
        + Environment.NewLine + Environment.NewLine
        + "The manuscript stays as it is; only this reminder is removed.";

    // "Exported 3 dated items to PaperRoute-Deadlines.ics." (:580-581).
    public static string Exported(int count, string fileName) =>
        "Exported " + count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " dated item" : " dated items") + " to " + fileName + ".";

    // The failure box's two parts as one line, as the Diagnostics report's (:583-584).
    public static string CouldNotExport(string why) => CouldNotCreate + " " + why;

    // A manuscript as the list of the add row names it (ManuscriptOption.ToString).
    public static string ManuscriptName(string? title) =>
        string.IsNullOrWhiteSpace(title) ? UntitledManuscript : title.Trim();
}
