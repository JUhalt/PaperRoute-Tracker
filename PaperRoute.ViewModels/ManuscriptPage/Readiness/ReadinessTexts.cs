using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness;

// The words of the Readiness & Packets section's readiness half (#428, build
// 13), each as today's Readiness & Packets tab
// (EditManuscriptForm.Readiness.vb), its Submission Readiness window
// (ManuscriptReadinessForm.vb, ManuscriptReadinessForm.Workflow.vb) and its
// Readiness Notes window (ReadinessItemNotesForm.vb) write it. What those
// windows said in a message box is a line of the section here (target map,
// appendix rows 131 to 139); Delete Profile still asks first.
public static class ReadinessTexts
{
    // The tab (EditManuscriptForm.vb:1745) and the window's title, the card's.
    public const string TabTitle = "Readiness & Packets";

    public const string CardTitle = "Submission Readiness";

    // The tab's description (EditManuscriptForm.Readiness.vb:89-92). Today's
    // second sentence, "Each opens in its own window; what you keep there
    // stays with this manuscript's other unsaved changes until you save.",
    // names windows the page no longer opens.
    public const string TabDescription =
        "Journal-specific checklists and the exact files you prepare for each submission. " +
        "What you change here stays with this manuscript's other unsaved changes until you save.";

    // The window's intro (ManuscriptReadinessForm.vb:113-116).
    public const string Intro =
        "Track journal-specific requirements for this manuscript. Readiness is advisory: " +
        "you can record a real submission with unresolved or missing requirements.";

    // The profile bar (:131-190; ManuscriptReadinessForm.Workflow.vb:37-39).
    public const string ProfileLabel = "Journal profile:";

    public const string NewFromJournal = "New from Journal...";

    public const string AddTemplateRequirements = "Add New Template Requirements";

    public const string DeleteProfile = "Delete Profile";

    public const string OpenPortal = "Open Submission Portal";

    public const string OpenPortalName = "Open selected journal submission portal";

    // "Save & View Packets" (ManuscriptReadinessForm.Workflow.vb:17), with
    // nothing to save first: the profile's packets, under the checklist (PACKETS).
    public const string ViewPackets = "View Packets";

    public const string ViewPacketsName = "View packets for the selected profile";

    // A profile's name in the list (FormatProfileName).
    public const string UnnamedJournal = "(Unnamed journal)";

    public const string CurrentTargetMark = "  •  Current target";

    // No profile yet (RefreshItems).
    public const string NoProfileSummary = "No readiness profile yet. Choose New from Journal to begin.";

    public const string NoProfileDetail = "Readiness profiles are journal-specific snapshots. They do not create submission records.";

    public const string NoRequirements = "This journal profile currently has no checklist requirements.";

    // The list and the details box (:245-262).
    public const string ListName = "Readiness requirements";

    public const string DetailsName = "Selected readiness requirement details";

    // A requirement's line (FormatReadinessItem).
    public const string CompleteMark = "✓";

    public const string NotApplicableMark = "N/A";

    public const string UnresolvedMark = "○";

    public const string Required = "Required";

    public const string Optional = "Optional";

    public const string GeneralCategory = "General";

    public const string AiSuggestionMark = "  •  AI suggestion";

    // What a screen reader reads for a requirement's status, in place of the mark.
    public const string CompleteName = "Complete";

    public const string NotApplicableName = "Not applicable";

    public const string UnresolvedName = "Unresolved";

    public const string AiSuggestionName = "AI suggestion";

    // Under the summary when a requirement began as an AI suggestion (AiFoundNote).
    public const string AiFoundNote = "Includes requirements found by the AI assistant. It can miss some, so check the journal's instructions.";

    // The details box (ItemSelectionChanged).
    public const string NoInstructions = "No additional instructions.";

    public const string NoNotes = "No manuscript-specific notes.";

    public const string NotesPrefix = "Notes: ";

    // The requirement's buttons (:300-340).
    public const string MarkComplete = "Mark Complete";

    public const string NotApplicable = "Not Applicable";

    public const string Reset = "Reset";

    public const string Notes = "Notes...";

    // The Readiness Notes window (ReadinessItemNotesForm.vb), here the editor
    // in place of the details box.
    public const string NotesHeading = "Readiness Notes";

    public const string InstructionsName = "Requirement instructions";

    public const string NotesName = "Manuscript-specific notes";

    public const string NotesPrompt = "Add manuscript-specific notes for this requirement.";

    public const string SaveNotes = "Save Notes";

    public const string Cancel = "Cancel";

    // New from Journal chose a journal that has a profile (NewProfile).
    public const string ProfileExists =
        "A readiness profile for this journal already exists. PaperRoute selected the existing profile instead of creating a duplicate.";

    // Add New Template Requirements (RefreshFromTemplate).
    public const string NotLinked =
        "This readiness snapshot is no longer linked to a reusable journal, so PaperRoute cannot check it for newly added requirements.";

    public const string JournalGone =
        "The reusable journal record is no longer available. The existing readiness snapshot remains valid, but it cannot be refreshed from the template.";

    public const string NothingNew = "No new requirements were found. Existing snapshot text and statuses were left unchanged.";

    // Delete Profile's question (DeleteProfile): Yes and No, No by default.
    public const string DeleteCaption = "Delete Readiness Profile";

    // Open Submission Portal failed (OpenReadinessPortal).
    public const string PortalNotOpened = "PaperRoute could not open the submission portal.";

    // Save stopped on the chooser's "Add a journal" form: its field's name.
    public const string JournalFormField = "Readiness.NewJournal";

    // The hints beside Add New Template Requirements and Not Applicable
    // (today's "?" buttons, WorkflowHelpCatalog).
    public static string TemplateRefreshHelp => WorkflowHelpCatalog.ReadinessTemplateRefresh;

    public static string NotApplicableHelp => WorkflowHelpCatalog.ReadinessNotApplicable;

    // The tab's summary (RefreshReadinessSummary): the checklists, then the packets.
    public static string TabSummary(Manuscript manuscript)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        int profiles = (manuscript.ReadinessProfiles ?? []).Count(item => item is not null);
        List<SubmissionPacket> packets = [.. (manuscript.SubmissionPackets ?? []).Where(item => item is not null)];
        int linked = packets.Count(item => item.SubmissionId.HasValue);
        return (profiles == 0
                ? "No readiness checklist yet. Start one from the target journal in Submission Readiness."
                : Number(profiles) + (profiles == 1 ? " readiness checklist." : " readiness checklists.")) +
            Environment.NewLine +
            (packets.Count == 0
                ? "No submission packets yet."
                : Number(packets.Count) + (packets.Count == 1 ? " packet" : " packets") + ", " + Number(linked) + " linked to a recorded submission.");
    }

    // A profile's name (FormatProfileName): the journal, marked when it is the target.
    public static string ProfileName(ManuscriptReadiness profile, Guid? targetJournalId)
    {
        ArgumentNullException.ThrowIfNull(profile);
        string name = string.IsNullOrWhiteSpace(profile.JournalName) ? UnnamedJournal : profile.JournalName.Trim();
        return targetJournalId is Guid target && profile.JournalId == target ? name + CurrentTargetMark : name;
    }

    // The summary line (FormatSummary), with AiFoundNote under it when a
    // requirement began as an AI suggestion.
    public static string Summary(ReadinessSummary summary, bool includesSuggestions)
    {
        ArgumentNullException.ThrowIfNull(summary);
        string text =
            "Required: " + Number(summary.RequiredResolved) + "/" + Number(summary.RequiredTotal) +
            " resolved (" + Number(summary.RequiredComplete) + " complete, " + Number(summary.RequiredNotApplicable) + " N/A)" +
            "   •   Optional: " + Number(summary.OptionalResolved) + "/" + Number(summary.OptionalTotal) + " resolved" +
            "   •   " + (summary.IsReady ? "Required items resolved" : "Needs attention");
        return includesSuggestions ? text + Environment.NewLine + AiFoundNote : text;
    }

    // A requirement's line in the list (FormatReadinessItem).
    public static string ItemLine(ReadinessItemState item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return Mark(item.Status) + "  " + Importance(item) + "  •  " + Category(item) + "  —  " + item.Title +
            (item.Suggestion is not null ? AiSuggestionMark : string.Empty);
    }

    // The same line for a screen reader: the status in a word.
    public static string ItemName(ReadinessItemState item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return StatusName(item.Status) + ", " + Importance(item) + ", " + Category(item) + ", " + item.Title +
            (item.Suggestion is not null ? ", " + AiSuggestionName : string.Empty);
    }

    public static string Mark(ReadinessItemStatus status) => status switch
    {
        ReadinessItemStatus.Complete => CompleteMark,
        ReadinessItemStatus.NotApplicable => NotApplicableMark,
        _ => UnresolvedMark,
    };

    public static string StatusName(ReadinessItemStatus status) => status switch
    {
        ReadinessItemStatus.Complete => CompleteName,
        ReadinessItemStatus.NotApplicable => NotApplicableName,
        _ => UnresolvedName,
    };

    // The details of a requirement (ItemSelectionChanged): its title, its
    // instructions, where an AI-found one came from, and its notes.
    public static string Details(ReadinessItemState item, DateTime nowUtc)
    {
        ArgumentNullException.ThrowIfNull(item);
        string blank = Environment.NewLine + Environment.NewLine;
        string description = string.IsNullOrWhiteSpace(item.Description) ? NoInstructions : item.Description.Trim();
        string notes = string.IsNullOrWhiteSpace(item.UserNotes) ? NoNotes : NotesPrefix + item.UserNotes.Trim();
        string origin = AssistantSuggestionService.DescribeRequirement(item.Suggestion, nowUtc);
        return item.Title + blank + description + blank + (origin.Length > 0 ? origin + blank : string.Empty) + notes;
    }

    // The Readiness Notes window's read-only box: the requirement and its instructions.
    public static string Instructions(ReadinessItemState item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return item.Title + Environment.NewLine + (string.IsNullOrWhiteSpace(item.Description) ? NotesPrompt : item.Description);
    }

    // What Add New Template Requirements found (RefreshFromTemplate).
    public static string Added(int added) =>
        added == 0
            ? NothingNew
            : Number(added) + (added == 1 ? " new requirement was added" : " new requirements were added") +
              " from the journal template. Existing readiness items were not rewritten.";

    // Delete Profile's question (DeleteProfile).
    public static string DeleteQuestion(string? journalName) =>
        "Delete the readiness profile for '" + journalName + "'?" + Environment.NewLine + Environment.NewLine +
        "This removes the manuscript-specific checklist snapshot. It does not change the manuscript stage or delete the reusable journal template.";

    private static string Importance(ReadinessItemState item) => item.IsRequired ? Required : Optional;

    private static string Category(ReadinessItemState item) =>
        string.IsNullOrWhiteSpace(item.Category) ? GeneralCategory : item.Category.Trim();

    // Today's Integer.ToString().
    private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);
}
