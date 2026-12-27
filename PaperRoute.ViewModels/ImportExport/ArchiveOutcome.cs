namespace PaperRoute.ViewModels.ImportExport;

// How a piece of the library's archive work ended (#434): a backup written,
// a backup read, or a library restored from one.
public enum ArchiveOutcomeKind
{
    // The work ran and went through: Value holds what it gave.
    Done,

    // The work did not start and nothing changed: another piece of library
    // work ran, the library had not been read, or this kind of library may
    // not do it. Today's refusal shows nothing (Form1.LibraryWork.vb:64-66).
    Refused,

    // The work ran and failed: Message says why.
    Failed,
}

// What the session's BackupAsync, InspectBackupAsync and RestoreAsync give
// back: the kind, the value of a piece of work that went through, and the
// failure's message. Explained is true when that message is the core's own
// full account of a restore that failed during the swap
// (RestoreFailedException: what was put back, and where the emergency copy
// is), which today's window shows as it stands (Form1.vb:4486-4500).
public sealed record ArchiveOutcome<T>(ArchiveOutcomeKind Kind, T? Value, string Message, bool Explained)
    where T : class
{
    public static ArchiveOutcome<T> Refused { get; } = new(ArchiveOutcomeKind.Refused, null, string.Empty, false);

    public static ArchiveOutcome<T> Done(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(ArchiveOutcomeKind.Done, value, string.Empty, false);
    }

    public static ArchiveOutcome<T> Failed(string message, bool explained = false) =>
        new(ArchiveOutcomeKind.Failed, null, message ?? string.Empty, explained);
}
