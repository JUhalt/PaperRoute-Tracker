using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.ViewModels.Deadlines;

// What an action of a row does (Form1.Deadlines.vb:312-353).
public enum DeadlineActionKind
{
    Open,
    OpenManuscript,
    OpenReadiness,
    Postpone,
    SetDeadline,
    ClearFollowUp,
    Done,
    EditReminder,
    DeleteReminder,
    ReviewMatch,
    MarkPublished,
    IgnoreMatch,
}

// One action of a row (DeadlineRow.vb:94-108): its text, whether it shows as
// a button or only in the row's menu, and whether it can act now and why not
// (the page's, DeadlinesViewModel.WhyOff, read again whenever library work
// begins or ends). The first button is also Enter's.
public sealed partial class DeadlineActionViewModel : ObservableObject
{
    private readonly DeadlinesViewModel _page;

    internal DeadlineActionViewModel(DeadlinesViewModel page, DeadlineRowViewModel row, DeadlineActionKind kind, string text, bool menuOnly)
    {
        _page = page;
        Row = row;
        Kind = kind;
        Text = text;
        MenuOnly = menuOnly;
        RunCommand = new AsyncRelayCommand(() => _page.RunAsync(this), () => IsEnabled);
    }

    public DeadlineRowViewModel Row { get; }

    public DeadlineActionKind Kind { get; }

    public string Text { get; }

    public bool MenuOnly { get; }

    // Every action is built (the reminders and the publication matches by
    // DEADLINEREMIND); an action a later step builds would be off, saying so.
    public bool IsBuilt => true;

    // It changes a record and saves (Postpone and Set Deadline through their date choices).
    public bool Writes => Kind is DeadlineActionKind.Postpone or DeadlineActionKind.SetDeadline or DeadlineActionKind.ClearFollowUp or DeadlineActionKind.Done
        or DeadlineActionKind.EditReminder or DeadlineActionKind.DeleteReminder or DeadlineActionKind.MarkPublished or DeadlineActionKind.IgnoreMatch;

    [ObservableProperty]
    [NotifyCanExecuteChangedFor(nameof(RunCommand))]
    private bool _isEnabled = true;

    // Why it is off; empty while it can act. The button's tooltip and help text.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HelpText), nameof(Tip))]
    private string _whyOff = string.Empty;

    // The tooltip: why it is off, or none.
    public string? Tip => WhyOff.Length > 0 ? WhyOff : null;

    // A button is described by its row, as each button was (DeadlineList.vb:1119-1137); an off one says why.
    public string HelpText => WhyOff.Length > 0 ? WhyOff : Row.AccessibleName;

    public IAsyncRelayCommand RunCommand { get; }

    public string AutomationId => Row.AutomationKey + "." + Kind.ToString();

    public override string ToString() => Text;

    internal void SetWhyOff(string whyOff)
    {
        WhyOff = whyOff;
        IsEnabled = whyOff.Length == 0;
    }
}

// One row of the Deadlines page (DeadlineRow.vb): when (month, day and how
// far away), the kind's badge, what and for which manuscript, any progress,
// and its actions; the date choices of Postpone open inside it.
public sealed partial class DeadlineRowViewModel : DeadlineEntryViewModel
{
    // The width of the progress bar (DeadlineRow.vb:396).
    public const double ProgressBarWidth = 120;

    internal DeadlineRowViewModel(DeadlinesViewModel page, DeadlineItem item, DateTime today, int position)
    {
        ArgumentNullException.ThrowIfNull(item);
        Item = item;
        Today = today.Date;
        Group = item.Group;
        Kind = item.Kind;
        AutomationKey = "Deadlines.Row." + position.ToString(CultureInfo.InvariantCulture);
        AccessibleName = DeadlineWords.Describe(item, Today);
        Actions = [.. Build(page, item)];
        Buttons = [.. Actions.Where(action => !action.MenuOnly)];
    }

    public DeadlineItem Item { get; }

    public DateTime Today { get; }

    public DeadlineGroup Group { get; }

    public DeadlineKind Kind { get; }

    public override bool IsStop => true;

    // Which row this is, for the record it belongs to, across fills (the date choices stay open).
    public string Key => KeyOf(Item);

    // The same for an item whose row a chip or the filter hides.
    public static string KeyOf(DeadlineItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        return string.Join(
            "|",
            item.Kind.ToString(),
            item.Group == DeadlineGroup.Done ? "done" : "open",
            item.ManuscriptId.ToString(),
            item.SubmissionId?.ToString() ?? string.Empty,
            item.DecisionId?.ToString() ?? string.Empty,
            item.ReminderId?.ToString() ?? string.Empty,
            item.PacketId?.ToString() ?? string.Empty,
            item.PublicationMatchId?.ToString() ?? string.Empty);
    }

    public string AutomationKey { get; }

    public string Title => Item.Title;

    // For which manuscript, and at which journal when the title does not name it.
    public string ManuscriptTitle => Item.ManuscriptTitle;

    public string JournalText => DeadlineWords.JournalText(Item);

    public string Context => ManuscriptTitle + JournalText;

    // The date drawn at the left: month and day, or a dash for no date and for Done.
    public bool HasDate => Item.DueDate.HasValue && Group != DeadlineGroup.Done;

    public string MonthText => HasDate ? Item.DueDate!.Value.ToString("MMM", CultureInfo.CurrentCulture).ToUpperInvariant() : string.Empty;

    public string DayText => HasDate ? Item.DueDate!.Value.Day.ToString(CultureInfo.CurrentCulture) : "—";

    public string WhenText => DeadlineWords.WhenText(Item, Today);

    // The inks the row picks by its group (DeadlineRow.vb:436-451).
    public bool IsOverdue => Group == DeadlineGroup.Overdue;

    public bool IsDueToday => Group == DeadlineGroup.Today;

    public bool IsDone => Group == DeadlineGroup.Done;

    public bool HasStripe => IsOverdue || IsDueToday;

    // The day in primary text from tomorrow on, else in the when ink.
    public bool DayIsPrimary => Group is DeadlineGroup.Next7Days or DeadlineGroup.Later;

    // The kind's badge follows the board's stage pills (DeadlineRow.vb:453-472).
    public string KindClass => Kind switch
    {
        DeadlineKind.Revision => "stage-revision",
        DeadlineKind.FollowUp => "stage-submitted",
        DeadlineKind.Preparation => "stage-under-review",
        DeadlineKind.Publication => "stage-published",
        _ => "stage-draft",
    };

    public string KindGlyph => Kind switch
    {
        DeadlineKind.Revision => "Revision",
        DeadlineKind.FollowUp => "FollowUp",
        DeadlineKind.Preparation => "Checklist",
        DeadlineKind.Publication => "Publication",
        _ => "Reminders",
    };

    public bool HasProgress => Item.ProgressTotal > 0;

    public string ProgressText => HasProgress ? DeadlineWords.ProgressText(Item) : string.Empty;

    public double ProgressDoneWidth => HasProgress ? ProgressBarWidth * Item.ProgressDone / Item.ProgressTotal : 0;

    public double ProgressActiveWidth => HasProgress ? ProgressBarWidth * Item.ProgressActive / Item.ProgressTotal : 0;

    public string AccessibleName { get; }

    public string MoreName => DeadlineWords.MoreName(Item);

    // Every action, in menu order; the buttons; Enter's; whether ⋯ shows.
    public IReadOnlyList<DeadlineActionViewModel> Actions { get; }

    public IReadOnlyList<DeadlineActionViewModel> Buttons { get; }

    // A done row has no button: Enter opens its manuscript, its one action.
    public DeadlineActionViewModel? Primary => Buttons.Count > 0 ? Buttons[0] : Actions.FirstOrDefault();

    public bool HasMore => Actions.Count > Buttons.Count;

    // Space's action: Done, on a reminder.
    public DeadlineActionViewModel? DoneAction => Actions.FirstOrDefault(action => action.Kind == DeadlineActionKind.Done);

    // The date choices, while Postpone or Set Deadline is open in the row.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPostponing))]
    private DeadlinePostponeViewModel? _postpone;

    public bool IsPostponing => Postpone is not null;

    public DeadlineActionViewModel Action(DeadlineActionKind kind) =>
        Actions.FirstOrDefault(action => action.Kind == kind)
        ?? throw new InvalidOperationException($"The row \"{Title}\" has no action {kind}.");

    public override string ToString() => AccessibleName;

    // Each kind has its own actions; the first button is also Enter's (Form1.Deadlines.vb:311-353).
    private IEnumerable<DeadlineActionViewModel> Build(DeadlinesViewModel page, DeadlineItem item)
    {
        DeadlineActionViewModel Make(DeadlineActionKind kind, string text, bool menuOnly = false) => new(page, this, kind, text, menuOnly);

        if (item.Group == DeadlineGroup.Done)
        {
            yield return Make(DeadlineActionKind.OpenManuscript, DeadlineWords.OpenManuscript, menuOnly: true);
            yield break;
        }

        switch (item.Kind)
        {
            case DeadlineKind.Revision when !item.DueDate.HasValue:
                yield return Make(DeadlineActionKind.SetDeadline, DeadlineWords.SetDeadline);
                yield return Make(DeadlineActionKind.Open, DeadlineWords.Open);
                break;
            case DeadlineKind.Revision:
                yield return Make(DeadlineActionKind.Open, DeadlineWords.Open);
                yield return Make(DeadlineActionKind.Postpone, DeadlineWords.Postpone);
                break;
            case DeadlineKind.FollowUp:
                yield return Make(DeadlineActionKind.Open, DeadlineWords.Open);
                yield return Make(DeadlineActionKind.Postpone, DeadlineWords.Postpone);
                yield return Make(DeadlineActionKind.ClearFollowUp, DeadlineWords.ClearFollowUp, menuOnly: true);
                break;
            case DeadlineKind.Reminder:
                yield return Make(DeadlineActionKind.Done, DeadlineWords.Done);
                yield return Make(DeadlineActionKind.Postpone, DeadlineWords.Postpone);
                yield return Make(DeadlineActionKind.EditReminder, DeadlineWords.EditReminder, menuOnly: true);
                yield return Make(DeadlineActionKind.DeleteReminder, Reminders.ReminderEditWords.DeleteReminder, menuOnly: true);
                yield return Make(DeadlineActionKind.OpenManuscript, DeadlineWords.OpenManuscript, menuOnly: true);
                break;
            case DeadlineKind.Publication:
                yield return Make(DeadlineActionKind.ReviewMatch, DeadlineWords.ReviewMatch);
                yield return Make(DeadlineActionKind.MarkPublished, DeadlineWords.MarkPublished);
                yield return Make(DeadlineActionKind.IgnoreMatch, DeadlineWords.IgnoreMatch, menuOnly: true);
                yield return Make(DeadlineActionKind.OpenManuscript, DeadlineWords.OpenManuscript, menuOnly: true);
                break;
            default:
                yield return Make(DeadlineActionKind.OpenReadiness, DeadlineWords.OpenReadiness);
                break;
        }
    }
}

// One of the three near dates (DeadlineDateForm.vb:75-85).
public sealed partial class DeadlineDateChoiceViewModel : ObservableObject
{
    private readonly DeadlinePostponeViewModel _owner;

    internal DeadlineDateChoiceViewModel(DeadlinePostponeViewModel owner, int days, string label, DateTime today)
    {
        _owner = owner;
        Days = days;
        Date = today.AddDays(days);
        Text = DeadlineWords.ChoiceText(label, Date);
    }

    public int Days { get; }

    public DateTime Date { get; }

    public string Text { get; }

    [ObservableProperty]
    private bool _isChecked;

    partial void OnIsCheckedChanged(bool value)
    {
        if (value)
        {
            _owner.Chosen(this);
        }
    }
}

// Postpone or Set Deadline, inline in the row (target map 5b, row 49): today's
// window's heading, the item and its manuscript, a few near dates or any
// date, the note on which record the date belongs to, and the button that
// says exactly what will happen, "Postpone to Oct 4" (DeadlineDateForm.vb;
// Form1.Deadlines.vb:394-428). Cancel and Esc close it and change nothing.
public sealed partial class DeadlinePostponeViewModel : ObservableObject
{
    private readonly DeadlinesViewModel _page;
    private readonly DateTime _today;
    private readonly DateTime? _openedWith;
    private bool _choosing;

    internal DeadlinePostponeViewModel(DeadlinesViewModel page, DeadlineItem item, DateTime today)
    {
        _page = page;
        Item = item;
        _today = today.Date;
        ApplyCommand = new AsyncRelayCommand(() => _page.ApplyPostponeAsync(this), () => CanApply);
        CancelCommand = new RelayCommand(() => _page.ClosePostpone());
        PickedTyped = new TypedDate(() => PickedDate, date => PickedDate = date, OnPickedTyped, mayBeEmpty: true, TypedDate.Enter);
        (Heading, Note, Verb) = DeadlineWords.PostponeWords(item);
        Context = item.Title + "  ·  " + item.ManuscriptTitle;
        Choices =
        [
            new(this, 1, "Tomorrow", _today),
            new(this, 7, "In 1 week", _today),
            new(this, 14, "In 2 weeks", _today),
        ];

        DateTime? current = item.DueDate?.Date;
        _choosing = true;
        PickedDate = current.HasValue && current.Value > _today ? current.Value : _today.AddDays(7);
        _choosing = false;
        _openedWith = PickedDate;
        Choices[current.HasValue && current.Value >= _today ? 1 : 0].IsChecked = true;
    }

    public DeadlineItem Item { get; }

    public string Heading { get; }

    public string Context { get; }

    public string Note { get; }

    public string Verb { get; }

    public string NewDateName => DeadlineWords.NewDateName;

    public string PickName => DeadlineWords.PickADate;

    public string CancelText => DeadlineWords.Cancel;

    public IReadOnlyList<DeadlineDateChoiceViewModel> Choices { get; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDate), nameof(ApplyText), nameof(CanApply))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private bool _isPickChosen;

    // The date field (the window's date picker); choosing a date chooses it.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedDate), nameof(ApplyText), nameof(CanApply))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private DateTime? _pickedDate;

    // What is typed in the date field and not taken yet; typing chooses it.
    public TypedDate PickedTyped { get; }

    // Another date picked or typed, or text that is none: leaving the page,
    // or opening another row's choices, would lose it (the page's leave guard).
    public bool IsEdited =>
        IsPickChosen && (PickedTyped.IsRefused || (PickedTyped.Value is DateTime picked && picked != _openedWith?.Date));

    // Why the apply button is off now (the read-only rule's line); empty while it can act.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanApply), nameof(Tip))]
    [NotifyCanExecuteChangedFor(nameof(ApplyCommand))]
    private string _whyOff = string.Empty;

    // The apply button's tooltip: why it is off, or none.
    public string? Tip => WhyOff.Length > 0 ? WhyOff : null;

    // The date chosen (DeadlineDateForm.vb:149-157).
    public DateTime SelectedDate =>
        IsPickChosen ? (PickedTyped.Value ?? _today.AddDays(7)).Date
        : Choices.FirstOrDefault(choice => choice.IsChecked)?.Date ?? _today.AddDays(7);

    public string ApplyText => DeadlineWords.ApplyText(Verb, SelectedDate);

    // A date field left empty has no date to apply; while its text is not
    // read yet, applying says what is wrong with it.
    public bool CanApply => WhyOff.Length == 0 && !(IsPickChosen && PickedDate is null && PickedTyped.Text is null);

    public IAsyncRelayCommand ApplyCommand { get; }

    public IRelayCommand CancelCommand { get; }

    // The date typed is taken; false, with the field's words beside it and
    // the keyboard in it, when the field is chosen and holds no date.
    internal bool TakePicked()
    {
        if (!IsPickChosen || (PickedTyped.Take() && PickedDate is not null))
        {
            return true;
        }

        PickedTyped.Ask();
        return false;
    }

    private void OnPickedTyped()
    {
        if (PickedTyped.Text is not null && PickedTyped.DiffersFrom(PickedDate))
        {
            IsPickChosen = true;
        }

        OnPropertyChanged(nameof(SelectedDate));
        OnPropertyChanged(nameof(ApplyText));
        OnPropertyChanged(nameof(CanApply));
        ApplyCommand.NotifyCanExecuteChanged();
    }

    internal void Chosen(DeadlineDateChoiceViewModel chosen)
    {
        if (_choosing)
        {
            return;
        }

        _choosing = true;
        try
        {
            foreach (DeadlineDateChoiceViewModel choice in Choices.Where(choice => !ReferenceEquals(choice, chosen)))
            {
                choice.IsChecked = false;
            }

            IsPickChosen = false;
        }
        finally
        {
            _choosing = false;
        }

        OnPropertyChanged(nameof(SelectedDate));
        OnPropertyChanged(nameof(ApplyText));
        OnPropertyChanged(nameof(CanApply));
        ApplyCommand.NotifyCanExecuteChanged();
    }

    partial void OnIsPickChosenChanged(bool value)
    {
        if (!value || _choosing)
        {
            return;
        }

        _choosing = true;
        try
        {
            foreach (DeadlineDateChoiceViewModel choice in Choices)
            {
                choice.IsChecked = false;
            }
        }
        finally
        {
            _choosing = false;
        }
    }

    // A new date in the field chooses it (DeadlineDateForm.vb:96-99); the
    // same day again, as a date picker may write back, does not.
    partial void OnPickedDateChanged(DateTime? oldValue, DateTime? newValue)
    {
        if (!_choosing && newValue.HasValue && oldValue?.Date != newValue.Value.Date)
        {
            IsPickChosen = true;
        }
    }
}
