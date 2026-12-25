using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Versions;

// The words of today's Versions tab (ManuscriptVersionHistoryControl.vb) and
// its Add / Edit Manuscript Version window (ManuscriptVersionEditForm.vb),
// letter for letter, and the formats they wrote dates in. The section, its
// editor and the window's side (WindowQuestions) read them here.
public static class VersionTexts
{
    // == The tab (ManuscriptVersionHistoryControl.vb) ==
    public const string CardTitle = "Version History";

    public const string EmptyHint = "No versions yet. Add Version records which file was which: a working draft, the submitted snapshot, or a revision.";

    public const string NoVersionsInfo = "Version records are optional; a manuscript is complete without them.";

    public const string ListName = "Versions";

    // Submission Packets..., before the others (PACKETS).
    public const string ShowPackets = "Submission Packets...";

    public const string ShowPacketsName = "View packets for selected version";

    public const string AddVersion = "Add Version";

    public const string EditDetails = "Edit Details";

    public const string OpenFile = "Open File";

    public const string SetCurrent = "Set Current";

    public const string DeleteVersion = "Delete Version";

    public const string Unlabeled = "(unlabeled version)";

    public const string CurrentMark = "   [CURRENT]";

    public const string MetadataOnlyMark = "   • metadata only";

    public const string InLibraryMark = "   • PaperRoute Library";

    public const string PendingCopyMark = "   • pending Library copy";

    public const string LinkedMark = "   • linked file";

    // The details pane's name for screen readers (today's details box had none).
    public const string DetailsName = "Version details";

    public const string SelectAVersion ="Select a version to view its file, workflow links, notes, and provenance.";

    public const string JournalNotNamed = "(journal not named)";

    public const string NoRecordedTime = "not available for this legacy record";

    public const string NoLaterEdit = "no later metadata edits recorded";

    // The failures, once message boxes, now the section's message line
    // (target map, section 6: in-window notices).
    public const string NotAdded = "PaperRoute could not add this manuscript version.";

    public const string NotUpdated = "PaperRoute could not update this manuscript version.";

    public const string NotDeleted = "PaperRoute could not delete this manuscript version.";

    public const string FileNotFound = "The version file could not be found.";

    public const string RecordPreserved = "The historical version record is still preserved.";

    public const string CouldNotOpen = "PaperRoute could not open this file.";

    // The question before a program or script is opened (FileOpenService.AskToOpen, #117).
    public const string OpenProgramCaption = "Open a Program?";

    // Windows keeps today's words; on Linux and macOS the files that ask
    // (ProgramFileRule.AsksBeforeOpening) include installers, and not every
    // one of them runs at once.
    public static string OpenProgramQuestion(string path) => OpenProgramQuestion(path, OperatingSystem.IsWindows());

    public static string OpenProgramQuestion(string path, bool windows)
    {
        string blank = Environment.NewLine + Environment.NewLine;
        return windows
            ? "This file is a program or script, not a document:" + blank + path + blank + "Windows will run it if you open it. Open it anyway?"
            : "This file is a program, script or installer, not a document:" + blank + path + blank + "The system may run or install it if you open it. Open it anyway?";
    }

    // The Delete confirmation, which stays a question (target map: destructive confirmation).
    public const string DeleteCaption = "Delete Manuscript Version?";

    // ManagedLibraryService.MovesToRemovedOnSave, a Friend constant of the
    // core, as its words stand (ManagedLibraryService.vb).
    public const string MovesToRemovedOnSave = "moves to the removed folder in your PaperRoute Library when you save the manuscript; it is not deleted.";

    public const string LinkedNotDeleted = "The linked original file will NOT be deleted.";

    public const string MetadataRecordRemoved = "This removes the metadata-only version record.";

    public const string DiscardLeavesLibrary = "Discarding the manuscript's unsaved changes leaves the saved library unchanged.";

    public const string CurrentWillMove = "This is the current version. PaperRoute will make the newest remaining version current, or clear Current Version if none remain.";

    // == The edit mode (ManuscriptVersionEditForm.vb) ==
    public const string AddHeading = "Add Manuscript Version";

    public const string EditHeading = "Edit Manuscript Version";

    public const string LabelLabel = "Label";

    public const string DateLabel = "Version date";

    public const string FileLabel = "Version file";

    public const string Browse = "Browse...";

    public const string Clear = "Clear";

    public const string StorageLabel = "Storage";

    public const string ManagedChoice = "Copy into PaperRoute Library (recommended immutable snapshot)";

    public const string LinkedChoice = "Link to the original file";

    public const string MetadataChoice = "Track metadata only (no file)";

    public const string SubmissionLabel = "Submission";

    public const string DecisionLabel = "Decision";

    public const string None = "None";

    public const string UnresolvedSubmission = "Unresolved historical submission";

    public const string UnresolvedDecision = "Unresolved historical editorial decision";

    // Today's line sends the person to the "? hints" (ManuscriptVersionEditForm.vb);
    // the page has none, and the Help panel at Versions explains the same.
    public const string AssociationHelp = "Workflow associations are optional. Use Help for the distinction between a submitted version and a version created in response to editorial feedback.";

    public const string RevisionRoundLabel = "Revision round";

    public const string TrackRevisionRound = "Track revision round";

    public const string CurrentVersionLabel = "Current version";

    public const string MakeCurrentOnAdd = "Make this the current working version";

    public const string MakeCurrentOnEdit = "Set this version as the current working version";

    public const string IsCurrentAlready = "This is the current working version";

    public const string NotesTitle = "Version Notes";

    public const string NotesName = "Version notes";

    public const string Cancel = "Cancel";

    public const string SaveChanges = "Save Changes";

    public const string NewProvenance = "Recorded in PaperRoute will be captured automatically when you add this version.";

    public const string LockedHelp = "This PaperRoute Library snapshot is immutable. You can edit its label, date, notes, and workflow links; create a new version to replace the file.";

    public const string ManagedHelp = "When you save this manuscript, PaperRoute copies the selected file into its Library. That managed snapshot then becomes immutable.";

    public const string LinkedHelp = "This points to the original file in place. Browse or Clear can change the link later.";

    public const string MetadataHelp = "No file is attached. Browse to add one, or keep this as a metadata-only historical version.";

    // The picker Browse... opens: its title and its two filters.
    public const string PickerTitle = "Select manuscript version file";

    public const string ManuscriptFiles = "Manuscript files";

    public const string AllFiles = "All files";

    public static IReadOnlyList<string> ManuscriptPatterns { get; } = ["*.doc", "*.docx", "*.pdf", "*.rtf", "*.txt", "*.tex", "*.odt"];

    // The checks of Add Version and Save Changes, in today's order.
    public const string LabelRequired = "Please enter a short label for this manuscript version.";

    public const string ChosenFileNotFound = "The selected manuscript version file could not be found.";

    public const string ChooseStorage = "Choose whether PaperRoute should copy this file into the PaperRoute Library or link to the original file.";

    // The ? hints beside Version date, Submission, Decision, Revision round
    // and Current version (WorkflowHelpCatalog), read from the core; the
    // edit mode shows each under its field.
    public static string DateHelp => WorkflowHelpCatalog.VersionDate;

    public static string SubmissionHelp => WorkflowHelpCatalog.SubmissionAssociation;

    public static string DecisionHelp => WorkflowHelpCatalog.DecisionAssociation;

    public static string RevisionRoundHelp => WorkflowHelpCatalog.RevisionRound;

    public static string CurrentVersionHelp => WorkflowHelpCatalog.CurrentVersion;

    // "Mar 5, 2026": the list, the links and the choices.
    public static string ShortDate(DateTime value) => value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    // "March 5, 2026": the details' Version date.
    public static string LongDate(DateTime value) => value.ToString("MMMM d, yyyy", CultureInfo.CurrentCulture);

    // A recorded or edited time, in local time, or the words for none.
    public static string AuditTime(DateTime? value, string fallback) =>
        value is { } time ? time.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture) : fallback;

    // A decision's name (FormatDecision).
    public static string Decision(EditorialDecision value) => value switch
    {
        EditorialDecision.DeskRejected => "Desk Rejected",
        EditorialDecision.RejectedAfterReview => "Rejected After Review",
        EditorialDecision.MajorRevision => "Major Revision",
        EditorialDecision.MinorRevision => "Minor Revision",
        EditorialDecision.ReviseAndResubmit => "Revise & Resubmit",
        _ => value.ToString(),
    };

    public static string JournalOf(JournalSubmission submission) =>
        string.IsNullOrWhiteSpace(submission.JournalName) ? JournalNotNamed : submission.JournalName;

    public static string LabelOf(ManuscriptVersion version) =>
        string.IsNullOrWhiteSpace(version.Label) ? Unlabeled : version.Label;

    // The info line over the list.
    public static string Info(int count) =>
        count == 0
            ? NoVersionsInfo
            : count.ToString(CultureInfo.CurrentCulture) + (count == 1 ? " version." : " versions, oldest to newest.") + " Library copies are immutable once the manuscript is saved.";

    // A failure line: the words, a blank line, and what the core said.
    public static string Failure(string words, string detail) => words + Environment.NewLine + Environment.NewLine + detail;
}
