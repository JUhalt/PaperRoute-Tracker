namespace PaperRoute.ViewModels.ManuscriptPage;

public enum ManuscriptSaveOutcome
{
    // Written: the store has committed the candidate to the session's record.
    Saved,

    // Not tried, and nothing written: other library work ran, or the library
    // cannot be saved.
    Refused,

    // Tried, and the manuscripts were not written.
    Failed,
}

// What IManuscriptStore gives for a save, a retry or a delete (build 9's
// design, 2.2): Saved, Refused, or Failed with the message to show and
// whether the author file was written before the failure (2.5, session step
// 6), so the page's own records are on disk and the next save has none to
// add. A save that went through may carry a warning (2.5 session step 5).
public sealed record ManuscriptSaveResult
{
    private ManuscriptSaveResult(ManuscriptSaveOutcome outcome, string message, bool authorLibraryWritten, string warning = "")
    {
        Outcome = outcome;
        Message = message;
        AuthorLibraryWritten = authorLibraryWritten;
        Warning = warning;
    }

    public static ManuscriptSaveResult Saved { get; } = new(ManuscriptSaveOutcome.Saved, string.Empty, authorLibraryWritten: false);

    public static ManuscriptSaveResult Refused { get; } = new(ManuscriptSaveOutcome.Refused, string.Empty, authorLibraryWritten: false);

    public ManuscriptSaveOutcome Outcome { get; }

    // Empty unless Failed.
    public string Message { get; }

    public bool AuthorLibraryWritten { get; }

    // Empty unless Saved with the repository's warning (LastSaveWarning): the
    // library was written, but a file in use kept a managed folder in place.
    // It goes after "Saved locally - h:mm tt" in the notice (2.5 step 5;
    // today Form1.vb:1623-1639); the next save tries the folder again.
    public string Warning { get; }

    // Saved, with the save's warning when it has one.
    public static ManuscriptSaveResult SavedWith(string? warning) =>
        string.IsNullOrWhiteSpace(warning)
            ? Saved
            : new(ManuscriptSaveOutcome.Saved, string.Empty, authorLibraryWritten: false, warning);

    public static ManuscriptSaveResult Failed(string message, bool authorLibraryWritten)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        return new(ManuscriptSaveOutcome.Failed, message, authorLibraryWritten);
    }
}
