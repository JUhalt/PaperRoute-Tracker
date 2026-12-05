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
    }

    public object Result { get; }

    public IReadOnlyList<UseRow> Rows { get; }

    public object? ExtraPart { get; }

    public IReadOnlyList<ReviewAction> Actions { get; }

    public IEnumerable<UseRow> CheckedRows => Rows.Where(row => row.IsChecked);

    // The live summary line for the rows as they are checked now
    // ("Checked: 12 works · ..."); empty when the adapter has none.
    public string Summarise() => _summary?.Invoke(this) ?? string.Empty;
}
