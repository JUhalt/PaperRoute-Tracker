namespace PaperRoute.ViewModels.Stage;

public enum StageOutcomeKind
{
    // The change was made (and, through a library door, saved).
    Done,

    // The door would not make the change (a save already running, a
    // read-only library); nothing was changed.
    Refused,

    // The change was tried and did not hold; the door put everything back.
    Failed,
}

// What an apply, a row action, a review action or a recording on arrival
// ended in (build 7's design, 2.2). Message is the sentence shown: after a
// successful Apply it goes to the window's status line, because the panel
// has closed; otherwise it shows in the panel's line.
public sealed record StageOutcome
{
    private StageOutcome(StageOutcomeKind kind, string message)
    {
        Kind = kind;
        Message = message;
    }

    public StageOutcomeKind Kind { get; }

    public string Message { get; }

    public bool Succeeded => Kind == StageOutcomeKind.Done;

    public static StageOutcome Done(string? notice) => new(StageOutcomeKind.Done, notice ?? string.Empty);

    public static StageOutcome Refused(string sentence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sentence);
        return new(StageOutcomeKind.Refused, sentence);
    }

    public static StageOutcome Failed(string sentence)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(sentence);
        return new(StageOutcomeKind.Failed, sentence);
    }
}

// The panel closed. Notice is the outcome of a successful Apply, for the
// window's status line; null after Close and after Abandon, which say nothing.
public sealed class StageClosedEventArgs(string? notice) : EventArgs
{
    public string? Notice { get; } = notice;
}
