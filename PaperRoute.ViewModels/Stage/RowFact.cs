namespace PaperRoute.ViewModels.Stage;

// One labelled fact of a review row (build 7's design, 2.3 (3)): "Journal",
// "Year". A row has at most UseRow.MostFacts of them.
public sealed record RowFact
{
    public RowFact(string label, string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(value);
        Label = label;
        Value = value;
    }

    public string Label { get; }

    public string Value { get; }
}
