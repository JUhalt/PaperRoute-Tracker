namespace PaperRoute.ViewModels.Stage;

// An adapter's words (build 7's design, 2.3): each from today's code, with
// its file and line in the adapter's comment. The machine adds none of a
// surface's words; its own are "Stopping...", "Applying..." and the count
// line.
public sealed record StageTexts
{
    private readonly string? _backName;

    public StageTexts(string title, string runLabel, string stopped, string stoppedEarly, string nothingFound, Func<int, string> applyLabel, string backLabel)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(title);
        ArgumentException.ThrowIfNullOrWhiteSpace(runLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(stopped);
        ArgumentException.ThrowIfNullOrWhiteSpace(stoppedEarly);
        ArgumentNullException.ThrowIfNull(nothingFound);
        ArgumentNullException.ThrowIfNull(applyLabel);
        ArgumentException.ThrowIfNullOrWhiteSpace(backLabel);
        Title = title;
        RunLabel = runLabel;
        Stopped = stopped;
        StoppedEarly = stoppedEarly;
        NothingFound = nothingFound;
        ApplyLabel = applyLabel;
        BackLabel = backLabel;
    }

    // The panel's title, its name and heading: "Fill Blanks from Crossref".
    public string Title { get; }

    // Run's label: "Look Up".
    public string RunLabel { get; }

    // The line after a Stop that keeps nothing: "The lookup was stopped.
    // Nothing was changed."
    public string Stopped { get; }

    // The review's line after a Stop that keeps what was found.
    public string StoppedEarly { get; }

    // The review's line when the run found nothing; empty for none.
    public string NothingFound { get; }

    // Apply's label for the number of checked rows: "Fill 3 Fields".
    public Func<int, string> ApplyLabel { get; }

    // Back's label: "Back", or "Draft Again", "Read Again", "Try Again".
    public string BackLabel { get; }

    // Back's name for a screen reader, where its label is short: "Read the
    // instructions again" for "Read Again" (ASSISTBASE); else the label.
    public string BackName
    {
        get => _backName ?? BackLabel;
        init => _backName = value;
    }

    // What the panel does, above its input, as today's window said it; empty
    // for none.
    public string Lead { get; init; } = string.Empty;

    // The line above a review that has rows ("Uncheck anything you do not
    // want..."); empty for none.
    public string ReviewLead { get; init; } = string.Empty;

    // The close button's label, today's window's: "Close" or "Cancel".
    public string CloseLabel { get; init; } = StageViewModel.CloseText;

    // The review list's label and its name for a screen reader, today's
    // window's (design 6.3): "Changes to make" unless the adapter names
    // another, as Update from OpenAlex names "Works found" (#433, CITATIONS).
    public string ReviewListName { get; init; } = StageViewModel.ReviewListName;
}
