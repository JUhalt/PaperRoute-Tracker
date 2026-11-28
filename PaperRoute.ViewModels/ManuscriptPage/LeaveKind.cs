namespace PaperRoute.ViewModels.ManuscriptPage;

// Why the page is asked whether it may be left (build 9's design, 2.2): the
// kind decides the save question's hint, the line under the question that
// says what No does.
public enum LeaveKind
{
    // Leaving the page, another manuscript, closing, a restore, the update
    // offer: No drops the unsaved changes.
    Leave,

    // A backup: No backs up the last saved version.
    Backup,
}

public static class LeaveKinds
{
    // Today's hints: Form1.ManuscriptPage.vb:1253 and Form1.vb:4136.
    public static string Hint(this LeaveKind kind) => kind switch
    {
        LeaveKind.Leave => "Choose No to discard them.",
        LeaveKind.Backup => "Choose No to back up the last saved version.",
        _ => throw new ArgumentOutOfRangeException(nameof(kind)),
    };
}
