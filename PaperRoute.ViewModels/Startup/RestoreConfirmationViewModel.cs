using System.Globalization;

namespace PaperRoute.ViewModels.Startup;

// "Restore this backup?" (start-up design 3.2 row 27, build 6 F2): the one
// Restore confirmation, Modal/RestoreConfirmation, asked once the chosen
// archive has been read and before anything changes. Its content is today's
// box (StartupFailureForm.vb:782-795): the question, where the backup came
// from (its date and the PaperRoute that made it, #115), its counts of
// manuscripts, submissions and managed files, and what a restore replaces.
// Yes restores; No, Esc and closing the window change nothing. #434 adds the
// main window's route to it and the typed RESTORE state.
public sealed class RestoreConfirmationViewModel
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

    public string Title => Question;

    // "Created: <date>" and "PaperRoute version: <version>", on two lines.
    public string Origin { get; }

    public string Manuscripts { get; }

    public string Submissions { get; }

    public string ManagedFiles { get; }

    public string WhatItReplaces => WhatARestoreReplaces;

    // Everything the window says below the question, in its order, one line
    // each: the window's help text, for a screen reader that reads a dialog's
    // description when it opens.
    public string Description => string.Join(Environment.NewLine, Origin, Manuscripts, Submissions, ManagedFiles, WhatItReplaces);
}
