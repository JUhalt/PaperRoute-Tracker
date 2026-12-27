using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Stage;

// One review row of the fixed shape (build 7's design, 2.3 (3)): a Use box,
// one text (read only or editable), up to four facts, a status, a group and
// its row actions. Id names the record or item the row stands for, never an
// object of the session: a run reads only its snapshot (rule 12), and the
// door finds the record by id when it applies.
//
// A row that cannot be used stays a row a person reaches and reads; only its
// box is off, and Reason says why (3.1 row 12). Such a row is never checked:
// IsChecked refuses true, from the adapter as from the person.
public sealed class UseRow : ObservableObject
{
    // Today's widest review rows show four facts beside the text (2.3 (3)).
    public const int MostFacts = 4;

    private bool _isChecked;
    private string _text;
    private string _status;
    private object? _detail;

    public UseRow(
        object id,
        string text,
        bool canUse = true,
        string reason = "",
        bool startsChecked = false,
        IReadOnlyList<RowFact>? facts = null,
        string status = "",
        string group = "",
        bool textIsEditable = false,
        IReadOnlyList<RowAction>? actions = null)
    {
        ArgumentNullException.ThrowIfNull(id);
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(reason);
        ArgumentNullException.ThrowIfNull(status);
        ArgumentNullException.ThrowIfNull(group);
        facts ??= [];
        if (facts.Count > MostFacts)
        {
            throw new ArgumentException($"A review row shows at most {MostFacts} facts.", nameof(facts));
        }

        if (!canUse && string.IsNullOrWhiteSpace(reason))
        {
            throw new ArgumentException("A row that cannot be used says why.", nameof(reason));
        }

        Id = id;
        _text = text;
        CanUse = canUse;
        Reason = reason;
        _isChecked = canUse && startsChecked;
        Facts = facts;
        _status = status;
        Group = group;
        TextIsEditable = textIsEditable;
        Actions = actions ?? [];
    }

    public object Id { get; }

    // The row's one text, which also names its Use box.
    public string Text
    {
        get => _text;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!TextIsEditable)
            {
                throw new InvalidOperationException("This row's text is read only.");
            }

            if (SetProperty(ref _text, value))
            {
                OnPropertyChanged(nameof(AutomationName));
            }
        }
    }

    public bool TextIsEditable { get; }

    public bool CanUse { get; private set; }

    // Why the row cannot be used: its help text. Empty for a usable row.
    public string Reason { get; private set; }

    public bool IsChecked
    {
        get => _isChecked;
        set => SetProperty(ref _isChecked, value && CanUse);
    }

    public IReadOnlyList<RowFact> Facts { get; private set; }

    // == What the row's view shows (StageUseList, ST5) ==
    // The facts in words, on one line that wraps: "Field: Volume  ·  Now: empty".
    public string FactsLine => string.Join("  ·  ", Facts.Select(fact => fact.Label + ": " + fact.Value));

    public bool HasFacts => Facts.Count > 0;

    // The row's name for a screen reader: its text and its facts, since rows
    // of one record share their text.
    public string AutomationName => string.Join(", ", Facts.Select(fact => fact.Label + ": " + fact.Value).Prepend(Text));

    // The line under the facts, which is also the row's help text: why the
    // row cannot be used, else its status.
    public string Note => CanUse ? Status : Reason;

    public bool HasNote => Note.Length > 0;

    // The row brings something of its own under the list while it is the
    // selected one: its text to edit, or its actions.
    public bool HasPart => TextIsEditable || Actions.Count > 0 || Detail is not null;

    // The row's own part under the list while it is the selected one (a
    // journal's example articles, #422, FINDDOI), shown through a data
    // template of its host's; null for none. Set on the interface thread.
    public object? Detail
    {
        get => _detail;
        set
        {
            if (SetProperty(ref _detail, value))
            {
                OnPropertyChanged(nameof(HasPart));
            }
        }
    }

    // The group's name on the first row of the group; set by StageReview.
    public string GroupHeading { get; internal set; } = string.Empty;

    public bool HasGroupHeading => GroupHeading.Length > 0;

    // "In the letter", "Ignored. Later checks will not show this match again."
    public string Status
    {
        get => _status;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (SetProperty(ref _status, value))
            {
                OnPropertyChanged(nameof(Note));
                OnPropertyChanged(nameof(HasNote));
            }
        }
    }

    // A headed section or a tab (ORCID's Profile and Works); empty for none.
    public string Group { get; }

    public IReadOnlyList<RowAction> Actions { get; private set; }

    // The row is settled (PUBCHECK: Check for Publications' Ignore, and a
    // match whose recording did not hold): its box goes off for good and is
    // cleared, reason says why in the place of its status, and only the
    // actions given stay. The row itself stays, reached and read as before.
    public void Settle(string reason, IReadOnlyList<RowAction>? actions = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        IsChecked = false;
        CanUse = false;
        Reason = reason;
        Actions = actions ?? [];
        OnPropertyChanged(nameof(CanUse));
        OnPropertyChanged(nameof(Reason));
        OnPropertyChanged(nameof(Note));
        OnPropertyChanged(nameof(HasNote));
        OnPropertyChanged(nameof(Actions));
        OnPropertyChanged(nameof(HasPart));
    }

    // The row's text read anew from its own part, where it is edited beside
    // more than the text (ASSISTBASE: a proposed requirement).
    public void ShowText(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (SetProperty(ref _text, text, nameof(Text)))
        {
            OnPropertyChanged(nameof(AutomationName));
        }
    }

    // The row's facts read anew (FINDDOI: what the manuscript has now, edited
    // while the review is open). The box and the text stay.
    public void ShowFacts(IReadOnlyList<RowFact> facts)
    {
        ArgumentNullException.ThrowIfNull(facts);
        if (facts.Count > MostFacts)
        {
            throw new ArgumentException($"A review row shows at most {MostFacts} facts.", nameof(facts));
        }

        if (facts.SequenceEqual(Facts))
        {
            return;
        }

        Facts = facts;
        OnPropertyChanged(nameof(Facts));
        OnPropertyChanged(nameof(FactsLine));
        OnPropertyChanged(nameof(HasFacts));
        OnPropertyChanged(nameof(AutomationName));
    }
}
