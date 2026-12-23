using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;

// One type in the editor's Type list: its value and today's words
// (AddCorrespondenceForm.vb:113-121).
public sealed record CorrespondenceTypeChoice(CorrespondenceType Type, string Label)
{
    public override string ToString() => Label;
}

// Today's words of the Correspondence & Files tab (SubmissionDetailsForm.vb:
// 1508-2470, 2581-2616) and of the Add / Edit Correspondence or File window
// (AddCorrespondenceForm.vb), letter for letter, in one place. The list, its
// editor and the window's side read them here.
public static class CorrespondenceTexts
{
    // The list and the details box (:1655-1689).
    public const string ListName = "Correspondence and files";

    public const string DetailsName = "Selected item details";

    // The list's hint when it is empty (EmptyHint.Attach, :132).
    public const string EmptyHint = "No letters or files yet. Keep the journal's letters, the reviews, and your revised files with this submission: + Add Item, Link Files..., or drag files here.";

    // The line over the buttons (:1831-1847).
    public const string HelpEmpty = "Drag files here, link files, or add a detailed item.";

    public const string HelpWithItems = "Select an item to open, edit, or remove it.";

    // The details box with nothing selected (:1836-1845, 1963-1971).
    public const string DetailsEmpty = "Dropped and quick-linked files stay in their original location.";

    public const string DetailsNoneSelected = "Select an item to view its details.";

    // The buttons, in today's order (:1570-1606), and what a screen reader
    // reads for those whose text alone would not say what they act on.
    public const string OpenFileText = "Open File";

    public const string OpenSourceText = "Open Source";

    public const string EditText = "Edit";

    public const string EditName = "Edit the selected correspondence item";

    public const string RemoveText = "Remove";

    public const string RemoveName = "Remove the selected correspondence item";

    public const string LinkFilesText = "Link Files...";

    public const string CopyFilesText = "Copy to Library...";

    public const string AddText = "+ Add Item";

    public const string AddName = "Add a correspondence item or file";

    // A row's marks (FormatCorrespondenceRow, :1859-1909).
    public const string LibraryMark = " - LIBRARY";

    public const string PendingMark = " - LIBRARY COPY PENDING";

    public const string LinkedMark = " - LINKED";

    public const string MissingMark = " - FILE MISSING";

    // The pickers of Link Files... and Copy to Library... (:2063-2116).
    public const string LinkPickerTitle = "Link files to this submission";

    public const string CopyPickerTitle = "Copy files into the PaperRoute Library";

    public const string AllFiles = "All files";

    // Every file, on every system: Windows and macOS read "*.*" as any file,
    // while Linux matches it to the letter and would hide a file with no
    // extension, which "*" shows.
    public static IReadOnlyList<string> AllPatterns { get; } = ["*.*", "*"];

    // The notices of a quick add (:2253-2276), now the list's line.
    public const string NoFilesAdded = "No new files were added. The selected files were either unavailable or already attached.";

    // The question a drop asks (:2172-2186): Yes copies on save, No links.
    public const string DropCaption = "Add Files";

    public static IReadOnlyList<string> DropChoices { get; } = ["_Yes", "_No", "_Cancel"];

    // Remove's question (:2383-2396): Yes and No, No the default.
    public const string RemoveCaption = "Remove Correspondence";

    public static IReadOnlyList<string> RemoveChoices { get; } = ["_Yes", "_No"];

    // Open File and Open Source (:2409-2470), once message boxes, now the
    // list's line.
    public const string LinkedFileNotFound = "The linked file could not be found.";

    public const string UseEditToRepoint = "Use Edit to point this record to the file's new location.";

    public const string FileNotOpened = "The file could not be opened.";

    public const string SourceNotOpened = "The source URL could not be opened.";

    // == The editor (AddCorrespondenceForm.vb) ==
    public const string AddHeading = "Add Correspondence or File";

    public const string EditHeading = "Edit Correspondence or File";

    public const string TypeLabel = "Type";

    public const string DateLabel = "Date";

    public const string TitleLabel = "Title";

    public const string FileLabel = "Local file";

    public const string BrowseText = "Browse...";

    public const string BrowseName = "Browse for the local file";

    public const string ClearText = "Clear";

    public const string ClearName = "Clear the local file";

    public const string SourceLabel = "Source URL";

    public const string NotesLabel = "Notes";

    public const string AddItemText = "Add Item";

    public const string SaveChangesText = "Save Changes";

    public const string CancelText = "Cancel";

    // The picker Browse... opens (:311-316): its title and its two filters.
    public const string BrowsePickerTitle = "Select correspondence or manuscript file";

    public const string CommonDocuments = "Common documents";

    public static IReadOnlyList<string> CommonPatterns { get; } = ["*.pdf", "*.doc", "*.docx", "*.rtf", "*.txt", "*.html", "*.htm", "*.eml", "*.msg"];

    // The checks of Add Item and Save Changes, in today's order (:346-409).
    public const string ChosenFileNotFound = "The selected local file could not be found. Choose another file or clear the file field.";

    public const string InvalidSource = "The source URL must be a valid http:// or https:// address. You may also leave this field blank.";

    public const string TitleRequired = "Please enter a title for this item.";

    // Save stopped on the editor's typed values, in the words of the other
    // editors of the section (ResponseTexts.Unfinished).
    public const string NewUnfinished = "Choose Add Item to keep this item, or Cancel.";

    public const string EditUnfinished = "Choose Save Changes to keep these changes, or Cancel.";

    // The Type list, in today's order.
    public static IReadOnlyList<CorrespondenceTypeChoice> Types { get; } =
    [
        new(CorrespondenceType.DecisionLetter, "Decision Letter"),
        new(CorrespondenceType.ReviewerComments, "Reviewer Comments"),
        new(CorrespondenceType.EditorEmail, "Editor Email"),
        new(CorrespondenceType.CoverLetter, "Cover Letter"),
        new(CorrespondenceType.ResponseToReviewers, "Response to Reviewers"),
        new(CorrespondenceType.RevisedManuscript, "Revised Manuscript"),
        new(CorrespondenceType.AcceptanceLetter, "Acceptance Letter"),
        new(CorrespondenceType.PortalSnapshot, "Portal Snapshot"),
        new(CorrespondenceType.Other, "Other"),
    ];

    // A type's name (FormatCorrespondenceType, :2581-2616): Other for a
    // value the list does not hold.
    public static string TypeName(CorrespondenceType type) =>
        Types.FirstOrDefault(choice => choice.Type == type)?.Label ?? Types[^1].Label;

    // "Mar 5, 2026": the row. "March 5, 2026": the details.
    public static string ShortDate(DateTime value) => value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    public static string LongDate(DateTime value) => value.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);

    // How an item's file is kept: none, linked in place, waiting for its
    // copy, or in the PaperRoute Library.
    public static CorrespondenceStorage Storage(Manuscript manuscript, JournalSubmission submission, CorrespondenceItem item)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(item);
        if (item.IsManagedCopy)
        {
            return IsLibraryCopy(manuscript, submission, item) ? CorrespondenceStorage.Library : CorrespondenceStorage.Pending;
        }

        return string.IsNullOrWhiteSpace(item.LocalFilePath) ? CorrespondenceStorage.None : CorrespondenceStorage.Linked;
    }

    // An item whose file is its PaperRoute Library copy: marked for the
    // Library, in the folder a save copies it to (the managed root's
    // <manuscript>/<submission>/<item>/, ManagedLibraryService.vb:370-376).
    // Today's tab asked whether the path was under the managed root
    // (IsManagedPath); a page has no managed root, so it asks for the folder
    // the copy goes to, which a file waiting for its copy is never in, as the
    // Versions section does (VersionsSection.IsLibrarySnapshot).
    public static bool IsLibraryCopy(Manuscript manuscript, JournalSubmission submission, CorrespondenceItem item)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(submission);
        ArgumentNullException.ThrowIfNull(item);
        if (!item.IsManagedCopy || string.IsNullOrWhiteSpace(item.LocalFilePath))
        {
            return false;
        }

        string? folder = Path.GetDirectoryName(item.LocalFilePath.Trim());
        if (string.IsNullOrEmpty(folder))
        {
            return false;
        }

        string[] parts = folder.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3
            && string.Equals(parts[^1], item.Id.ToString("N"), StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[^2], submission.Id.ToString("N"), StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[^3], manuscript.Id.ToString("N"), StringComparison.OrdinalIgnoreCase);
    }

    // A row's line (FormatCorrespondenceRow): the date, the type and the
    // title, then how the file is kept, then whether it is missing.
    public static string Row(Manuscript manuscript, JournalSubmission submission, CorrespondenceItem item, bool fileExists)
    {
        ArgumentNullException.ThrowIfNull(item);
        string text = ShortDate(item.ItemDate) + " - " + TypeName(item.Type) + " - " + item.Title;
        text += Storage(manuscript, submission, item) switch
        {
            CorrespondenceStorage.Library => LibraryMark,
            CorrespondenceStorage.Pending => PendingMark,
            CorrespondenceStorage.Linked => LinkedMark,
            _ => string.Empty,
        };
        return !string.IsNullOrWhiteSpace(item.LocalFilePath) && !fileExists ? text + MissingMark : text;
    }

    // The selected item's details (CorrespondenceSelectionChanged, :1977-2049).
    public static string Details(Manuscript manuscript, JournalSubmission submission, CorrespondenceItem item, bool fileExists)
    {
        ArgumentNullException.ThrowIfNull(item);
        List<string> lines =
        [
            "Type: " + TypeName(item.Type),
            "Date: " + LongDate(item.ItemDate),
            "Title: " + item.Title,
        ];
        switch (Storage(manuscript, submission, item))
        {
            case CorrespondenceStorage.Library:
                lines.Add("Storage: PaperRoute Library");
                break;

            case CorrespondenceStorage.Pending:
                lines.Add("Storage: Will copy to PaperRoute Library when saved");
                break;

            case CorrespondenceStorage.Linked:
                lines.Add("Storage: Linked to original file");
                break;
        }

        if (!string.IsNullOrWhiteSpace(item.LocalFilePath))
        {
            lines.Add("File: " + item.LocalFilePath + (fileExists ? string.Empty : "  [FILE NOT FOUND]"));
        }

        if (!string.IsNullOrWhiteSpace(item.SourceUrl))
        {
            lines.Add("Source: " + item.SourceUrl);
        }

        lines.Add(string.Empty);
        lines.Add("Notes:");
        lines.Add(string.IsNullOrWhiteSpace(item.Notes) ? "No notes were recorded." : item.Notes);
        return string.Join(Environment.NewLine, lines);
    }

    // The question a drop asks, for one file or several.
    public static string DropQuestion(int count) =>
        "How should PaperRoute handle the dropped " + (count == 1 ? "file?" : "files?") +
        Environment.NewLine + Environment.NewLine +
        "YES  — Copy into the PaperRoute Library when you save this manuscript" + Environment.NewLine +
        (count == 1 ? "NO   — Link to the file in its current location" : "NO   — Link to the files in their current location") + Environment.NewLine +
        "CANCEL — Do nothing";

    // Remove's question, for the item's title.
    public static string RemoveQuestion(string title) =>
        "Remove '" + title + "' from this submission?" + Environment.NewLine + Environment.NewLine +
        "The correspondence record will be removed. The original file will not be deleted.";

    // "2 files added. 1 file was skipped."
    public static string FilesAdded(int added, int skipped) =>
        added.ToString(CultureInfo.CurrentCulture) + (added == 1 ? " file added. " : " files added. ") +
        skipped.ToString(CultureInfo.CurrentCulture) + (skipped == 1 ? " file was skipped." : " files were skipped.");

    // Open File on a file that is not there.
    public static string FileNotFound(string path) =>
        LinkedFileNotFound + Environment.NewLine + Environment.NewLine + path + Environment.NewLine + Environment.NewLine + UseEditToRepoint;
}

// How a correspondence item's file is kept.
public enum CorrespondenceStorage
{
    None,
    Linked,
    Pending,
    Library,
}
