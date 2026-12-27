using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.ViewModels.Deadlines.Reminders;

// A manuscript a reminder can belong to, as the add row's list names it.
public sealed record ReminderManuscriptOption(Guid Id, string Name)
{
    public override string ToString() => Name;
}

// Add Reminder and Edit Reminder (target map 5b, row 50), today's window
// (Forms\ReminderEditForm.vb) as an add row at the top of the Deadlines list
// and as an editor inside a reminder's row: the manuscript (chosen only when
// adding; shown, off, when editing, as today's), the due date, the reminder's
// short description and its notes, in today's order, then Cancel and the
// button that saves. Save checks the manuscript and the description and shows
// each problem beside its field, as the map says (rows 161, 162), in place of
// today's boxes; a problem shown goes as its field is put right. Cancel and
// Esc close it and change nothing. Saving is the page's: the reminder is
// written to its manuscript and the library saved at once
// (DeadlinesViewModel.SaveReminderAsync).
public sealed partial class ReminderEditorViewModel : ObservableObject
{
    // The earliest date today's picker held (DateTimePicker.MinimumDateTime);
    // a reminder dated before it opens on today, as SafePickerDate does (:450-464).
    private static readonly DateTime s_earliest = new(1753, 1, 1);

    private readonly DeadlinesViewModel _page;

    // What the fields held as the editor opened, so IsEdited can tell.
    private readonly (Guid? Manuscript, DateTime? DueDate, string Text, string Notes) _openedWith;
    private bool _checked;

    internal ReminderEditorViewModel(
        DeadlinesViewModel page,
        IReadOnlyList<ReminderManuscriptOption> manuscripts,
        ReminderManuscriptOption? chosen,
        ManuscriptReminder? existing,
        DateTime today,
        string? rowKey = null)
    {
        _page = page;
        Manuscripts = manuscripts;
        Existing = existing;
        RowKey = rowKey;
        SaveCommand = new AsyncRelayCommand(() => _page.SaveReminderAsync(this), () => CanSave);
        CancelCommand = new RelayCommand(() => _page.CloseReminderEditor(this));
        DueDateTyped = new TypedDate(() => DueDate, date => DueDate = date, OnDueDateTyped, mayBeEmpty: true, TypedDate.Enter);

        // LoadValues (:296-346): the manuscript chosen, else the first; a week from today.
        SelectedManuscript = chosen ?? (manuscripts.Count > 0 ? manuscripts[0] : null);
        DueDate = today.Date.AddDays(7);
        if (existing is not null)
        {
            DueDate = existing.DueDate < s_earliest ? today.Date : existing.DueDate.Date;
            ReminderText = existing.Title ?? string.Empty;
            Notes = existing.Notes ?? string.Empty;
        }

        _openedWith = (SelectedManuscript?.Id, DueDate, ReminderText, Notes);
    }

    // The person changed a field since it opened: leaving the page, or
    // opening another row's editor, would lose it (the page's leave guard).
    public bool IsEdited =>
        DueDateTyped.DiffersFrom(_openedWith.DueDate) ||
        _openedWith != (SelectedManuscript?.Id, _openedWith.DueDate, ReminderText, Notes);

    // Raised when Save found a problem: the field's name (ManuscriptLabel or
    // ReminderLabel), so the view can put the keyboard there, as today's
    // window put it in the reminder's box (:403-412).
    public event EventHandler<string>? ProblemShown;

    public bool IsNew => Existing is null;

    // The row it edits (DeadlineRowViewModel.Key); null for the add row.
    public string? RowKey { get; }

    internal ManuscriptReminder? Existing { get; }

    public string Heading => IsNew ? ReminderEditWords.AddHeading : ReminderEditWords.EditHeading;

    public string ManuscriptLabel => ReminderEditWords.ManuscriptLabel;

    public string DueDateLabel => ReminderEditWords.DueDateLabel;

    public string ReminderLabel => ReminderEditWords.ReminderLabel;

    public string NotesLabel => ReminderEditWords.NotesLabel;

    public string SaveText => IsNew ? ReminderEditWords.AddButton : ReminderEditWords.SaveButton;

    public string CancelText => ReminderEditWords.Cancel;

    // Every manuscript of the library by title (:51-66).
    public IReadOnlyList<ReminderManuscriptOption> Manuscripts { get; }

    // A reminder stays with its manuscript: the list is off when editing (:342-343).
    public bool CanChooseManuscript => IsNew;

    [ObservableProperty]
    private ReminderManuscriptOption? _selectedManuscript;

    // What is typed in the date field and not taken yet.
    public TypedDate DueDateTyped { get; }

    // The date field; empty, there is no date to save.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private DateTime? _dueDate;

    [ObservableProperty]
    private string _reminderText = string.Empty;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasManuscriptProblem))]
    private string _manuscriptProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasReminderProblem))]
    private string _reminderProblem = string.Empty;

    // Why the save button is off now (the read-only rule's line); empty while it can act.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanSave), nameof(Tip))]
    [NotifyCanExecuteChangedFor(nameof(SaveCommand))]
    private string _whyOff = string.Empty;

    public bool HasManuscriptProblem => ManuscriptProblem.Length > 0;

    public bool HasReminderProblem => ReminderProblem.Length > 0;

    // The save button's tooltip: why it is off, or none.
    public string? Tip => WhyOff.Length > 0 ? WhyOff : null;

    // On while the field's text is not read yet: Save says what is wrong with it.
    public bool CanSave => WhyOff.Length == 0 && (DueDate is not null || DueDateTyped.Text is not null);

    public IAsyncRelayCommand SaveCommand { get; }

    public IRelayCommand CancelCommand { get; }

    // SaveReminder's two checks (:380-412), in today's order, and between
    // them the date typed is taken, or refused when it is none (today's field
    // held only dates); each problem beside its field. True when there is none.
    internal bool Check()
    {
        _checked = true;
        Recheck();
        bool dated = DueDateTyped.Take() && DueDate is not null;
        if (!dated)
        {
            DueDateTyped.ShowProblem();
        }

        if (HasManuscriptProblem)
        {
            ProblemShown?.Invoke(this, ReminderEditWords.ManuscriptLabel);
        }
        else if (!dated)
        {
            DueDateTyped.RequestFocus();
        }
        else if (HasReminderProblem)
        {
            ProblemShown?.Invoke(this, ReminderEditWords.ReminderLabel);
        }

        return dated && !HasManuscriptProblem && !HasReminderProblem;
    }

    // The reminder Save writes (:414-441): the same Id, done state and done
    // date when editing; the date's day; the description and notes trimmed.
    internal ManuscriptReminder Build() => new()
    {
        Id = Existing?.Id ?? Guid.NewGuid(),
        DueDate = (DueDate ?? DateTime.Today).Date,
        Title = ReminderText.Trim(),
        Notes = Notes.Trim(),
        IsCompleted = Existing?.IsCompleted ?? false,
        CompletedDate = Existing?.CompletedDate,
    };

    partial void OnSelectedManuscriptChanged(ReminderManuscriptOption? value) => Recheck();

    partial void OnReminderTextChanged(string value) => Recheck();

    private void OnDueDateTyped()
    {
        OnPropertyChanged(nameof(IsEdited));
        OnPropertyChanged(nameof(CanSave));
        SaveCommand.NotifyCanExecuteChanged();
    }

    // Once Save has checked, a problem goes as its field is put right.
    private void Recheck()
    {
        if (!_checked)
        {
            return;
        }

        ManuscriptProblem = SelectedManuscript is null ? ReminderEditWords.SelectManuscript : string.Empty;
        ReminderProblem = string.IsNullOrWhiteSpace(ReminderText) ? ReminderEditWords.EnterDescription : string.Empty;
    }
}
