namespace PaperRoute.ViewModels.Stage;

// What a run found, as the person reviews it (build 7's design, 2.3 (3) and
// (4)): the rows with their Use boxes, one optional extra part above them
// (a failure list such as "Not looked up:"), one optional live summary line
// and the adapter's review actions. Result is the adapter's own result, kept
// for its apply.
public sealed class StageReview
{
    private readonly Func<StageReview, string>? _summary;

    public StageReview(
        object result,
        IReadOnlyList<UseRow> rows,
        object? extraPart = null,
        Func<StageReview, string>? summary = null,
        IReadOnlyList<ReviewAction>? actions = null)
    {
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(rows);
        Result = result;
        Rows = rows;
        ExtraPart = extraPart;
        _summary = summary;
        Actions = actions ?? [];

        // The first row of each group carries the group's name as a heading.
        string group = string.Empty;
        foreach (UseRow row in rows)
        {
            row.GroupHeading = string.Equals(row.Group, group, StringComparison.Ordinal) ? string.Empty : row.Group;
            group = row.Group;
        }
    }

    public object Result { get; }

    public IReadOnlyList<UseRow> Rows { get; }

    public object? ExtraPart { get; }

    public IReadOnlyList<ReviewAction> Actions { get; }

    // What the panel's line says as the review arrives, after the line of a
    // run stopped early; null for the texts' NothingFound when no row was
    // found, and for nothing otherwise.
    public string? Line { get; init; }

    // Why the run was stopped, as the panel's line says it before Line: the
    // person's Stop or the gate's reason; empty when it was not. Set by the
    // machine as the review arrives, for an adapter whose recording on
    // arrival replaces that line (Check for Publications).
    public string StoppedLine { get; internal set; } = string.Empty;

    // The run ended itself early (a rate limit, a refusal), so that Back is
    // offered to try again even when it found no row.
    public bool EndedEarly { get; init; }

    // The adapter's apply does something with no row checked, and with no
    // row at all, so Apply shows and can be pressed whatever is checked.
    // Three surfaces set it: Look Up Facts (#431: Save marks the facts found
    // again as checked today, JournalFactsForm.vb:395-400, 429-441), the
    // ORCID import (#430: Apply Selected keeps the iD looked up and when,
    // OrcidLookupForm.vb:420-421), and Update from OpenAlex where it lists
    // works (#433: Save with none checked is a choice of its own). False for
    // every other surface, whose apply needs a checked row.
    public bool AppliesWithNothingChecked { get; init; }

    public IEnumerable<UseRow> CheckedRows => Rows.Where(row => row.IsChecked);

    // The live summary line for the rows as they are checked now
    // ("Checked: 12 works · ..."); empty when the adapter has none.
    public string Summarise() => _summary?.Invoke(this) ?? string.Empty;
}
