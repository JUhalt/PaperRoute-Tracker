using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Startup;

// "Restore this backup?" (start-up design 3.2 row 27, build 6 F2): the one
// Restore confirmation, Modal/RestoreConfirmation, asked once the chosen
// archive has been read and before anything changes. Its content is today's
// box (StartupFailureForm.vb:782-795): the question, where the backup came
// from (its date and the PaperRoute that made it, #115), its counts of
// manuscripts, submissions and managed files, and what a restore replaces.
// Yes restores; No, Esc and closing the window change nothing. #434 adds the
// main window's route to it and the typed RESTORE state.
public sealed partial class RestoreConfirmationViewModel : ObservableObject
{
    // Today's words (StartupFailureForm.vb:783-795), which StartupFailureWindowTests compares.
    internal const string Question = "Restore this backup?";
    internal const string ManuscriptsLabel = "Manuscripts: ";
    internal const string SubmissionsLabel = "Submissions: ";
    internal const string ManagedFilesLabel = "Managed files: ";
    internal const string WhatARestoreReplaces = "This replaces your library files and the PaperRoute Library folder. A ZIP of them as they are now goes into the backups folder first.";

    public RestoreConfirmationViewModel(BackupInspection backup)
    {
        ArgumentNullException.ThrowIfNull(backup);
        Origin = backup.DescribeOrigin();
        Manuscripts = ManuscriptsLabel + backup.ManuscriptCount.ToString(CultureInfo.CurrentCulture);
        Submissions = SubmissionsLabel + backup.SubmissionCount.ToString(CultureInfo.CurrentCulture);
        ManagedFiles = ManagedFilesLabel + backup.ManagedFileCount.ToString(CultureInfo.CurrentCulture);
    }

    public string Title => RequiresTypedWord ? TypedQuestion : Question;

    // "Created: <date>" and "PaperRoute version: <version>", on two lines.
    public string Origin { get; }

    public string Manuscripts { get; }

    public string Submissions { get; }

    public string ManagedFiles { get; }

    public string WhatItReplaces => RequiresTypedWord ? ImportantLine + Environment.NewLine + Environment.NewLine + EmergencyLine : WhatARestoreReplaces;

    // Everything the window says below the question, in its order, one line
    // each: the window's help text, for a screen reader that reads a dialog's
    // description when it opens.
    public string Description => RequiresTypedWord
        ? string.Join(Environment.NewLine, new[] { Origin, Manuscripts, Submissions, Decisions, Correspondence, ManagedFiles, ArchiveEntries, ExpandedSize, CurrentLibrary, WhatItReplaces, TypedWordPrompt }.Where(line => line.Length > 0))
        : string.Join(Environment.NewLine, Origin, Manuscripts, Submissions, ManagedFiles, WhatItReplaces);

    // == The main window's route and the typed RESTORE (#434, build 19, IEBACKUP) ==

    // Today's main-window words (Form1.vb:4331-4345, 4396-4430).
    internal const string TypedQuestion = "Restore this PaperRoute backup?";
    internal const string DecisionsLabel = "Editorial decisions: ";
    internal const string CorrespondenceLabel = "Correspondence records: ";
    internal const string ArchiveEntriesLabel = "Archive entries: ";
    internal const string ExpandedSizeLabel = "Expanded size: ";
    internal const string ImportantLine = "IMPORTANT: This will REPLACE the library currently loaded in PaperRoute.";
    internal const string EmergencyLine = "An emergency backup of your current library will be created before the restore begins.";
    internal const string TypedWordPrompt = "Type RESTORE to replace your current PaperRoute library.";
    internal const string TypedWord = "RESTORE";

    // Today's mismatch box said "Restore cancelled." first (Form1.vb:4344);
    // the confirmation stays open instead and says it beside the box.
    internal const string TypedWordMismatch = "The confirmation text did not match RESTORE.";

    // What is typed in the RESTORE box.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMismatch))]
    private string _typedText = string.Empty;

    // Said beside the box when Yes was pressed without RESTORE typed.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMismatch))]
    private string _mismatch = string.Empty;

    // Restore Backup... from the main window (Form1.vb:4278-4361): today's
    // preview of what the backup holds and of the library it would replace
    // (#226), and the typed RESTORE, asked in the one confirmation.
    public RestoreConfirmationViewModel(BackupInspection backup, int currentManuscriptCount)
        : this(backup)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(currentManuscriptCount);
        RequiresTypedWord = true;
        Decisions = DecisionsLabel + backup.DecisionCount.ToString(CultureInfo.CurrentCulture);
        Correspondence = CorrespondenceLabel + backup.CorrespondenceCount.ToString(CultureInfo.CurrentCulture);
        ArchiveEntries = ArchiveEntriesLabel + backup.ArchiveEntryCount.ToString(CultureInfo.CurrentCulture);
        ExpandedSize = ExpandedSizeLabel + (backup.UncompressedBytes / 1024.0 / 1024.0).ToString("N1", CultureInfo.CurrentCulture) + " MB";
        CurrentLibrary = "Your library now: " + currentManuscriptCount.ToString(CultureInfo.CurrentCulture) +
            (currentManuscriptCount == 1 ? " manuscript." : " manuscripts.");
        int fewer = currentManuscriptCount - backup.ManuscriptCount;
        if (fewer > 0)
        {
            CurrentLibrary += Environment.NewLine + "This backup has " + fewer.ToString(CultureInfo.CurrentCulture) +
                (fewer == 1 ? " fewer manuscript" : " fewer manuscripts") + " than your library now.";
        }
    }

    // The main window's route: the full preview and the typed RESTORE.
    public bool RequiresTypedWord { get; }

    public string Decisions { get; } = string.Empty;

    public string Correspondence { get; } = string.Empty;

    public string ArchiveEntries { get; } = string.Empty;

    public string ExpandedSize { get; } = string.Empty;

    // "Your library now: N manuscripts.", and the fewer-manuscripts line when the backup holds fewer.
    public string CurrentLibrary { get; } = string.Empty;

    public string Prompt => TypedWordPrompt;

    public bool HasMismatch => Mismatch.Length > 0;

    // Yes was pressed and, on the main window's route, RESTORE was typed.
    public bool IsConfirmed { get; private set; }

    // Yes: true when the restore may go ahead. On the main window's route
    // the box must hold RESTORE, spaces around it aside, in capitals
    // (Form1.vb:4335-4339); otherwise the confirmation says so and stays.
    public bool TryConfirm()
    {
        if (RequiresTypedWord && !string.Equals((TypedText ?? string.Empty).Trim(), TypedWord, StringComparison.Ordinal))
        {
            Mismatch = TypedWordMismatch;
            IsConfirmed = false;
            return false;
        }

        Mismatch = string.Empty;
        IsConfirmed = true;
        return true;
    }

    partial void OnTypedTextChanged(string value) => Mismatch = string.Empty;
}
