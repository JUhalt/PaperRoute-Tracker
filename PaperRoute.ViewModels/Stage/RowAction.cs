namespace PaperRoute.ViewModels.Stage;

// A button on one review row that changes something at once, such as Check
// for Publications' Ignore (build 7's design, 2.2 rule 13). It is a one-row
// apply: the machine runs it only when its button is pressed
// (StageViewModel.PressRowActionAsync), input waits while it runs, and Act
// goes through the adapter's door, which puts its record back when the
// change is refused or fails. The machine then puts the row's box and status
// back as they were, shows the sentence, and returns the keyboard to the row.
public sealed class RowAction
{
    public RowAction(string label, Func<UseRow, Task<StageOutcome>> act)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(label);
        ArgumentNullException.ThrowIfNull(act);
        Label = label;
        Act = act;
    }

    public string Label { get; }

    // On the interface thread, through the adapter's door only.
    public Func<UseRow, Task<StageOutcome>> Act { get; }
}
