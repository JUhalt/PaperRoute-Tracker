using System.Globalization;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// The words of the Submission Packets (#428, build 13, PACKETS), letter for
// letter as 1.0.x's Submission Packet Vault (SubmissionPacketVaultForm.vb and
// SubmissionPacketVaultForm.Workflow.vb), New and Edit Submission Packet
// (SubmissionPacketEditForm.vb) and Add and Edit Packet File
// (SubmissionPacketFileEditForm.vb) write them, in one place: the lists,
// their editors and the window's side read them here. The words that name
// the vault's own Save & Close are changed to the page's Save.
public static class PacketTexts
{
    // == The vault ==
    public const string CardTitle = "Submission Packets";

    public const string Intro =
        "Assemble the files for an exact manuscript version. Preparing a packet does not record a submission. " +
        "Keep managed copies, link external files, or track file metadata.";

    public const string ListName = "Submission packets";

    public const string DetailsName = "Selected packet details";

    public const string NoPackets = "No packet yet. Create one from an exact Version History snapshot.";

    public const string NoneInScope = "No packets match this scope. Create a packet or choose Show all packets.";

    // What a scope shows (UpdateWorkflowNavigation).
    public const string ShowAll = "Show all packets";

    public const string ShowAllName = "Show all manuscript packets";

    public const string ShowingAll = "Showing all manuscript packets.";

    // The packet's buttons.
    public const string NewPacket = "New Packet...";

    public const string Edit = "Edit";

    public const string EditPacketName = "Edit the selected packet";

    public const string Delete = "Delete";

    public const string DeletePacketName = "Delete the selected packet";

    // New Packet... with no version (NewPacket; caption "Version History Required").
    public const string VersionRequired =
        "Create a Version History record first. A Submission Packet must identify the exact manuscript snapshot being prepared.";

    // "Save & Go To...", whose menu is a row of buttons here: nothing has to
    // be saved first.
    public const string GoTo = "Go to:";

    public const string ExactVersion = "Exact Version";

    public const string Readiness = "Readiness";

    public const string ActualSubmission = "Actual Submission";

    public const string RecordSubmission = "Record Submission...";

    // The packet's files.
    public const string FilesHeading = "Packet Files";

    public const string FilesListName = "Packet files";

    public const string FileDetailsName = "Selected file details";

    public const string NoPacketSelected = "Select or create a packet first.";

    public const string NoFiles = "This packet has no file records yet.";

    public const string AddFile = "Add File...";

    public const string EditFileName = "Edit the selected packet file";

    public const string Remove = "Remove";

    public const string RemoveFileName = "Remove the selected packet file";

    public const string Open = "Open";

    public const string OpenFileName = "Open the selected packet file";

    public const string FileNotFound = "PaperRoute cannot find this file at the recorded path:";

    public const string FileNotOpened = "PaperRoute could not open the file.";

    // The vault's last line, without its Save & Close.
    public const string SafetyLine = "Save the manuscript to keep these changes. Linked external files are never deleted.";

    // == The integrity bar (PACKETCHECK) ==
    public const string CheckFiles = "Check Files";

    public const string CheckFilesName = "Check files in selected packet";

    public const string RecordFingerprint = "Record Fingerprint";

    public const string ReplaceFingerprint = "Replace Fingerprint...";

    public const string RecordName = "Record or replace selected file fingerprint";

    public const string SummaryName = "Packet integrity summary";

    public const string NothingToCheck = "Select a packet with files to check.";

    public const string Recording = "Recording fingerprint locally...";

    // Stop, which 1.0.x's Cancel was: it closed the window and adopted nothing.
    public const string Stop = "Stop";

    public const string StopName = "Stop reading the packet's files";

    public const string Stopping = "Stopping...";

    public const string CheckStopped = "The check was stopped. Nothing was changed.";

    public const string RecordingStopped = "The recording was stopped. No fingerprint was recorded or changed.";

    public const string NotRecorded = "The fingerprint was not recorded, because PaperRoute was doing other library work. Record it again.";

    // What the page's other buttons say while a check or a recording runs.
    public const string WorkWaits = "Wait for the packet's files to be read, or choose Stop on the Readiness & Packets tab, first.";

    // Save while a check or a recording runs.
    public const string WorkUnfinished = "Wait for the packet's files to be read, or choose Stop, then save.";

    public const string LastObservation = "Results reflect the last observation. Check Files again after editing a file.";

    // Replace Fingerprint...'s question (RecordFingerprintClicked).
    public const string ReplaceCaption = "Replace File Fingerprint";

    // The questions (DeletePacket, RemoveFile): Yes and No, No by default.
    public const string DeleteCaption = "Delete Submission Packet";

    public const string RemoveCaption = "Remove Packet File";

    public static IReadOnlyList<string> YesNo { get; } = ["_Yes", "_No"];

    // Files dropped on the list, which the vault had no answer for: the
    // question the Correspondence & Files list asks.
    public const string DropCaption = "Add Files";

    public static IReadOnlyList<string> DropChoices { get; } = ["_Yes", "_No", "_Cancel"];

    public const string NoFilesAdded = "No files were added. The dropped files were unavailable.";

    // == New and Edit Submission Packet ==
    public const string NewHeading = "New Submission Packet";

    public const string EditHeading = "Edit Submission Packet";

    public const string EditorIntro =
        "A Submission Packet is a preparation record tied to one exact Version History snapshot. " +
        "It may exist before the manuscript is actually submitted. Linking a real journal submission is optional.";

    public const string NameLabel = "Packet name";

    public const string NamePrompt = "e.g., Initial submission packet";

    public const string DefaultName = "Submission packet";

    public const string VersionLabel = "Exact manuscript version";

    public const string ProfileLabel = "Readiness profile";

    public const string NoProfile = "(No readiness profile)";

    public const string SubmissionLabel = "Real journal submission";

    public const string NotSubmitted = "(Not yet submitted)";

    public const string RoundLabel = "Revision round";

    public const string RoundHelp = "0 = not associated with a revision round";

    public const string NotesLabel = "Notes";

    public const string PacketNotesPrompt = "Optional preparation notes";

    public const string CreatePacket = "Create Packet";

    public const string SaveChanges = "Save Changes";

    public const string Cancel = "Cancel";

    // No version chosen (SavePacket).
    public const string VersionMissing = "Create at least one Version History record before creating a Submission Packet.";

    // Save stopped on typed values not kept yet, in the words of the page's
    // other editors.
    public const string NewUnfinished = "Choose Create Packet to keep this packet, or Cancel.";

    public const string EditUnfinished = "Choose Save Changes to keep these changes, or Cancel.";

    // == Add and Edit Packet File ==
    public const string AddFileHeading = "Add Packet File";

    public const string EditFileHeading = "Edit Packet File";

    public const string AddFileIntro =
        "Choose whether PaperRoute should keep only metadata, link to an external file, or copy a snapshot into the PaperRoute Library. " +
        "External linked files are never deleted by PaperRoute.";

    public const string EditFileIntro =
        "A packet file keeps the storage and local file it was added with. You can edit its role, label, and notes; " +
        "choose Add File... to use a different file or storage.";

    public const string RoleLabel = "File role";

    public const string StorageLabel = "Storage";

    public const string LabelLabel = "Label";

    public const string LabelPrompt = "Optional display label";

    public const string FileLabel = "Local file";

    public const string Browse = "Browse...";

    public const string BrowseName = "Browse for the local file";

    public const string FileNotesPrompt = "Optional notes";

    public const string AddFileText = "Add File";

    public const string AddFileUnfinished = "Choose Add File to keep this file, or Cancel.";

    // The picker Browse... opens: its title and its one filter.
    public const string PickerTitle = "Choose Submission Packet file";

    public const string AllFiles = "All files";

    // Every file, on every system (Linux matches "*.*" to the letter).
    public static IReadOnlyList<string> AllPatterns { get; } = ["*.*", "*"];

    // The File role list: every role, Other first (PopulateOptions).
    public static IReadOnlyList<PacketRoleChoice> Roles { get; } =
        [.. Enum.GetValues<SubmissionPacketFileRole>().Select(role => new PacketRoleChoice(role, SubmissionPacketService.FriendlyRoleName(role)))];

    // The Storage list, Metadata only first (PopulateOptions).
    public static IReadOnlyList<PacketStorageChoice> Storages { get; } =
    [
        new(SubmissionPacketFileStorageMode.MetadataOnly, "Metadata only"),
        new(SubmissionPacketFileStorageMode.LinkedExternal, "Link external file"),
        new(SubmissionPacketFileStorageMode.ManagedCopy, "Copy to PaperRoute Library"),
    ];

    // "Mar 5, 2026".
    public static string ShortDate(DateTime value) => value.ToString("MMM d, yyyy", CultureInfo.CurrentCulture);

    // A packet's row (FormatPacket): its name, then its journal.
    public static string PacketRow(SubmissionPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        return Or(packet.Label, DefaultName) + "  •  " + Or(packet.JournalName, "No journal yet");
    }

    // The line that says which packets a scope shows.
    public static string Showing(PacketScope scope)
    {
        ArgumentNullException.ThrowIfNull(scope);
        List<string> links = [];
        if (scope.ReadinessProfileId is not null)
        {
            links.Add("this readiness profile");
        }

        if (scope.SubmissionId is not null)
        {
            links.Add("this actual submission");
        }

        if (scope.VersionId is not null)
        {
            links.Add("this exact version");
        }

        return "Showing packets linked to " + string.Join(" and ", links) + ".";
    }

    // The selected packet's details (PacketSelectionChanged).
    public static string PacketDetails(Manuscript manuscript, SubmissionPacket packet)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(packet);
        List<string> lines = [];
        ManuscriptVersion? version = (manuscript.Versions ?? []).FirstOrDefault(item => item is not null && item.Id == packet.ManuscriptVersionId);
        lines.Add("Version: " + (version is null ? "(Missing version)" : VersionName(version)));
        lines.Add("Journal: " + Or(packet.JournalName, "(Not recorded)"));

        if (packet.ReadinessProfileId is Guid profileId)
        {
            ManuscriptReadiness? profile = (manuscript.ReadinessProfiles ?? []).FirstOrDefault(item => item is not null && item.Id == profileId);
            lines.Add("Readiness: " + (profile is null ? "(Missing profile)" : ProfileName(profile) + " — profile created " + ShortDate(profile.CreatedAtUtc.ToLocalTime())));
        }
        else
        {
            lines.Add("Readiness: no linked profile");
        }

        if (packet.SubmissionId is Guid submissionId)
        {
            JournalSubmission? submission = (manuscript.Submissions ?? []).FirstOrDefault(item => item is not null && item.Id == submissionId);
            if (submission is null)
            {
                lines.Add("Actual submission: (Missing record)");
            }
            else
            {
                lines.Add("Actual submission: " + SubmissionName(submission));
                lines.Add("Manuscript number: " + Or(submission.ManuscriptNumber, "(Not recorded)"));
            }
        }
        else
        {
            lines.Add("Actual submission: none linked; this packet only records preparation");
        }

        lines.Add("Revision round: " + (packet.RevisionRoundNumber is int round ? Number(round) : "(Not linked to a round)"));
        int files = (packet.Files ?? []).Count(item => item is not null);
        lines.Add(Number(files) + (files == 1 ? " file record" : " file records"));
        if (!string.IsNullOrWhiteSpace(packet.Notes))
        {
            lines.Add(string.Empty);
            lines.Add("Notes: " + packet.Notes);
        }

        return string.Join(Environment.NewLine, lines);
    }

    // "Mar 5, 2026 — Submitted draft": the version list's and the details'.
    public static string VersionName(ManuscriptVersion version)
    {
        ArgumentNullException.ThrowIfNull(version);
        return ShortDate(version.CreatedDate) + " — " + Or(version.Label, "(Unlabeled version)");
    }

    public static string ProfileName(ManuscriptReadiness profile)
    {
        ArgumentNullException.ThrowIfNull(profile);
        return Or(profile.JournalName, "(Unnamed readiness profile)");
    }

    public static string SubmissionName(JournalSubmission submission)
    {
        ArgumentNullException.ThrowIfNull(submission);
        return Or(submission.JournalName, "(Unnamed journal)") + " — " + ShortDate(submission.SubmittedDate);
    }

    // A file's row (FormatFile): its status, how it is kept, its role and
    // its label.
    public static string FileRow(Manuscript manuscript, SubmissionPacket packet, SubmissionPacketFile file, PacketFileIntegrityStatus status)
    {
        ArgumentNullException.ThrowIfNull(file);
        return "[" + StatusName(status) + "]  " + StorageName(manuscript, packet, file) + "  •  " +
            SubmissionPacketService.FriendlyRoleName(file.Role) + "  —  " + Or(file.Label, "(Unlabeled file)");
    }

    // The selected file's details (FileSelectionChanged): its label, its
    // status and what the status means, its saved fingerprint, its path and
    // its notes; after a check, when it was and, for a changed file, the
    // fingerprint seen (BuildIntegrityDetail).
    public static string FileDetails(SubmissionPacketFile file, PacketFileIntegrityResult result)
    {
        ArgumentNullException.ThrowIfNull(file);
        ArgumentNullException.ThrowIfNull(result);
        List<string> lines = [Or(file.Label, "(Unlabeled file)"), "Status: " + StatusName(result.Status), result.Message];
        if (result.CheckedAtUtc is DateTime seen)
        {
            lines.Add("Last checked: " + Moment(seen));
        }

        if (!string.IsNullOrWhiteSpace(file.Sha256))
        {
            lines.Add("Saved SHA-256: " + file.Sha256);
            if (file.HashComputedAtUtc is DateTime recorded)
            {
                lines.Add("Fingerprint recorded: " + Moment(recorded));
            }
        }

        if (result.Status == PacketFileIntegrityStatus.Changed && !string.IsNullOrWhiteSpace(result.Sha256))
        {
            lines.Add("Observed SHA-256: " + result.Sha256);
        }

        if (file.StorageMode != SubmissionPacketFileStorageMode.MetadataOnly)
        {
            lines.Add(LastObservation);
        }

        lines.Add(string.Empty);
        lines.Add(string.IsNullOrWhiteSpace(file.LocalFilePath) ? "No local file — metadata only." : file.LocalFilePath);
        if (!string.IsNullOrWhiteSpace(file.Notes))
        {
            lines.Add("Notes: " + file.Notes);
        }

        return string.Join(Environment.NewLine, lines);
    }

    public static string StatusName(PacketFileIntegrityStatus status) => status switch
    {
        PacketFileIntegrityStatus.MetadataOnly => "Metadata only",
        PacketFileIntegrityStatus.NotRecorded => "No fingerprint",
        PacketFileIntegrityStatus.NotChecked => "Not checked",
        PacketFileIntegrityStatus.Missing => "Missing",
        PacketFileIntegrityStatus.Unchanged => "Unchanged",
        PacketFileIntegrityStatus.Changed => "Changed",
        _ => "Unavailable",
    };

    // "Checking files locally... 2 of 5": 1.0.x's line, and how far it is.
    public static string Checking(int number, int count) =>
        "Checking files locally... " + Number(number) + " of " + Number(count);

    // The bar's summary (UpdateIntegritySummary): "Last observation: 1
    // missing · 2 unchanged", in the statuses' order.
    public static string Observation(IEnumerable<PacketFileIntegrityStatus> statuses) =>
        "Last observation: " + string.Join(" · ", statuses
            .GroupBy(status => status)
            .OrderBy(group => (int)group.Key)
            .Select(group => Number(group.Count()) + " " + StatusName(group.Key).ToLower(CultureInfo.CurrentCulture)));

    public static string ReplaceQuestion(SubmissionPacketFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return "Replace the saved fingerprint for '" + file.Label + "' with the file's current contents?" + Environment.NewLine + Environment.NewLine +
            "Future checks will use the new fingerprint. The previous comparison point will be lost when you save these changes. " +
            "To preserve the earlier submitted file, keep its packet record and add a new file record instead.";
    }

    // A reading that ended in an error the core has no answer for.
    public static string CheckNotFinished(Exception failed)
    {
        ArgumentNullException.ThrowIfNull(failed);
        return "PaperRoute could not finish this integrity operation." + Environment.NewLine + failed.Message;
    }

    // How a file is kept (FormatFile).
    public static string StorageName(Manuscript manuscript, SubmissionPacket packet, SubmissionPacketFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        return file.StorageMode switch
        {
            SubmissionPacketFileStorageMode.LinkedExternal => "Linked",
            SubmissionPacketFileStorageMode.ManagedCopy => IsLibraryCopy(manuscript, packet, file) ? "Managed" : "Managed (pending)",
            _ => "Metadata",
        };
    }

    // A file whose path is its own PaperRoute Library copy: kept as a copy,
    // in the folder the save copies it to (the managed root's
    // <manuscript>/packets/<packet>/<file>/, ManagedLibraryService.vb:280-300).
    // The vault asked whether the path was under the managed root
    // (IsCommittedManagedFile); a page has no managed root, so it asks for
    // that folder, which a file waiting for its copy is never in, as the
    // Versions section does (VersionsSection.IsLibrarySnapshot).
    public static bool IsLibraryCopy(Manuscript manuscript, SubmissionPacket packet, SubmissionPacketFile file)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(packet);
        ArgumentNullException.ThrowIfNull(file);
        if (file.StorageMode != SubmissionPacketFileStorageMode.ManagedCopy || string.IsNullOrWhiteSpace(file.LocalFilePath))
        {
            return false;
        }

        string? folder = Path.GetDirectoryName(file.LocalFilePath.Trim());
        if (string.IsNullOrEmpty(folder))
        {
            return false;
        }

        string[] parts = folder.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 4
            && string.Equals(parts[^1], file.Id.ToString("N"), StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[^2], packet.Id.ToString("N"), StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[^3], "packets", StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[^4], manuscript.Id.ToString("N"), StringComparison.OrdinalIgnoreCase);
    }

    // Another record whose file is in the folder of one of these packet
    // files' Library copies, by name, first of the manuscript, then of the
    // library's others, with the manuscript's title; null when none is. The
    // core moves a removed file's whole folder aside, whoever else points into
    // it, so a copy in use is not let go: 1.0.x had no such check.
    public static string? UsedBy(Manuscript manuscript, SubmissionPacket packet, IReadOnlyCollection<SubmissionPacketFile> files, IEnumerable<Manuscript> library)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(files);
        ArgumentNullException.ThrowIfNull(library);
        HashSet<string> folders = new(files.Where(file => IsLibraryCopy(manuscript, packet, file)).Select(file => FolderOf(file.LocalFilePath)), StringComparer.OrdinalIgnoreCase);
        if (folders.Count == 0)
        {
            return null;
        }

        if (UserOf(manuscript, folders, files) is string own)
        {
            return "'" + own + "'";
        }

        foreach (Manuscript other in library)
        {
            if (other is not null && other.Id != manuscript.Id && UserOf(other, folders, files) is string user)
            {
                return "'" + user + "' of '" + other.Title + "'";
            }
        }

        return null;
    }

    // The manuscript's first record, but these files, with a file in one of
    // the folders.
    private static string? UserOf(Manuscript manuscript, HashSet<string> folders, IReadOnlyCollection<SubmissionPacketFile> files)
    {
        IEnumerable<(string Name, string? Path)> others =
        [
            .. (manuscript.Versions ?? []).Where(version => version is not null).Select(version => (VersionName(version), (string?)version.LocalFilePath)),
            .. (manuscript.Submissions ?? []).Where(submission => submission is not null).SelectMany(submission => submission.Correspondence ?? [])
                .Where(item => item is not null).Select(item => (Or(item.Title, "Correspondence"), (string?)item.LocalFilePath)),
            .. (manuscript.SubmissionPackets ?? []).Where(other => other is not null).SelectMany(other => other.Files ?? [])
                .Where(file => file is not null && !files.Contains(file)).Select(file => (Or(file.Label, "(Unlabeled file)"), (string?)file.LocalFilePath)),
        ];
        return others.Where(other => !string.IsNullOrWhiteSpace(other.Path) && folders.Contains(FolderOf(other.Path))).Select(other => other.Name).FirstOrDefault();
    }

    // Delete or Remove on a file whose Library copy another record uses.
    public static string CopyInUse(string user) =>
        user + " uses a PaperRoute Library copy that would go with this. Give that record another file, or remove it, first.";

    // Delete's question (DeletePacket): the packet, and what becomes of its
    // PaperRoute Library copies when it has any.
    public static string DeleteQuestion(Manuscript manuscript, SubmissionPacket packet)
    {
        ArgumentNullException.ThrowIfNull(packet);
        int managed = (packet.Files ?? []).Count(file => file is not null && IsLibraryCopy(manuscript, packet, file));
        string question = "Delete '" + packet.Label + "' from this manuscript?";
        return managed == 0
            ? question
            : question + Environment.NewLine + Environment.NewLine +
              (managed == 1 ? "Its managed file " : "Each of its " + Number(managed) + " managed files ") +
              Versions.VersionTexts.MovesToRemovedOnSave +
              " Discarding the manuscript's changes leaves the stored files intact.";
    }

    // Remove's question (RemoveFile), with what becomes of the file.
    public static string RemoveQuestion(Manuscript manuscript, SubmissionPacket packet, SubmissionPacketFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        string question = "Remove '" + file.Label + "' from this Submission Packet?";
        string blank = Environment.NewLine + Environment.NewLine;
        return IsLibraryCopy(manuscript, packet, file)
            ? question + blank + "Its snapshot " + Versions.VersionTexts.MovesToRemovedOnSave +
              " The original source file, if one still exists elsewhere, is never deleted."
            : file.StorageMode == SubmissionPacketFileStorageMode.LinkedExternal
                ? question + blank + "The external source file will not be deleted."
                : question;
    }

    // The question a drop asks, for one file or several.
    public static string DropQuestion(int count) =>
        "How should PaperRoute handle the dropped " + (count == 1 ? "file?" : "files?") +
        Environment.NewLine + Environment.NewLine +
        "YES  — Copy into the PaperRoute Library when you save the manuscript" + Environment.NewLine +
        (count == 1 ? "NO   — Link to the file in its current location" : "NO   — Link to the files in their current location") + Environment.NewLine +
        "CANCEL — Do nothing";

    // "2 files added. 1 file was skipped."
    public static string FilesAdded(int added, int skipped) =>
        Number(added) + (added == 1 ? " file added. " : " files added. ") +
        Number(skipped) + (skipped == 1 ? " file was skipped." : " files were skipped.");

    // Open on a file that is not there.
    public static string FileMissing(string path) => FileNotFound + Environment.NewLine + Environment.NewLine + path;

    // The core's words of a refusal: .NET adds the argument's name in
    // brackets to an argument refusal, which says nothing to a person.
    public static string Refusal(Exception refused)
    {
        ArgumentNullException.ThrowIfNull(refused);
        string words = refused.Message;
        if (refused is ArgumentException { ParamName: { Length: > 0 } name })
        {
            int at = words.LastIndexOf(name, StringComparison.Ordinal);
            int bracket = at > 0 ? words.LastIndexOf('(', at) : -1;
            if (bracket > 0)
            {
                words = words[..bracket];
            }
        }

        return words.Trim();
    }

    private static string Moment(DateTime utc) => utc.ToLocalTime().ToString("MMM d, yyyy h:mm tt", CultureInfo.CurrentCulture);

    private static string FolderOf(string path) => Path.GetDirectoryName(path.Trim()) ?? string.Empty;

    private static string Or(string? value, string fallback) => string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();

    private static string Number(int value) => value.ToString(CultureInfo.CurrentCulture);
}
