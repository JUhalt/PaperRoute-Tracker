using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage.NewManuscript.TitlePage;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview;

// The Overview's fields of a new manuscript (#425, build 10), shown only
// while the page is new (ManuscriptEditorViewModel.IsNewManuscript), in the
// Add Manuscript dialog's order (AddManuscriptForm.vb:88-160): the target
// journal as plain text (the Overview's journal chooser replaces it when its
// build joins), the starting stage, Idea or Draft only, and the first
// deadline. Each writes the working copy through its edit door at once, so
// Save, Discard, the bar and the question cover them with no code of their
// own:
// - the starting stage is the copy's own stage, not a held one, so a new
//   manuscript gets no "Stage changed" event, only its created event
//   (WorkingCopy.StampNew);
// - the first deadline is an ordinary reminder in Reminders, as today's
//   AddManuscript adds it (AddManuscriptForm.vb:459-472): while "Remind me"
//   is checked the copy holds one reminder under this part's id, its title
//   the label typed, trimmed, or "First deadline", due on the date's day.
//   The label and the date are kept while it is unchecked, as today's boxes
//   keep theirs, and start again with each new page.
public sealed partial class OverviewSection
{
    // The dialog's texts (AddManuscriptForm.vb:120-150, 318-331).
    public const string StartingStageLabel = "Starting stage";

    public const string FirstDeadlineLabel = "First deadline";

    public const string RemindMeText = "Remind me";

    public const string DeadlinePlaceholder = "e.g. Send draft to coauthors";

    public const string DeadlineDateName = "First deadline due date";

    // A blank label's title (AddManuscriptForm.vb:466-470).
    public const string DefaultDeadlineTitle = "First deadline";

    // The date's start: two weeks from today (AddManuscriptForm.vb:328).
    public const int DeadlineDaysAhead = 14;

    private TypedText? _newTargetJournal;
    private Guid _reminderId = Guid.NewGuid();
    private int _newToken = -1;
    private bool _remindMe;
    private string _deadlineText = string.Empty;
    private DateTime? _deadlineDate;

    private TitlePagePanel? _titlePage;

    // The page is a new manuscript's.
    public bool IsNewManuscript => _frame.IsNewManuscript;

    // The "From a draft" row and its Paste a Title Page panel (TITLEPAGE,
    // #425), between the starting stage and the first deadline as today's
    // dialog orders them (AddManuscriptForm.vb:159-176).
    public TitlePagePanel TitlePage => _titlePage ??= MakeTitlePage();

    // The Current stage row is a saved record's only.
    public bool ShowsCurrentStage => !IsNewManuscript;

    // The Target journal box of a new manuscript: plain text, as today's.
    public TypedText NewTargetJournal => _newTargetJournal ??= new TypedText(_frame.Copy, TypedField.TargetJournal);

    // Idea and Draft, in that order (AddManuscriptForm.vb:123-131).
    public IReadOnlyList<StageChoice> StartingStages { get; } =
    [
        new StageChoice(PaperStage.Idea, BoardRules.FormatStage(PaperStage.Idea)),
        new StageChoice(PaperStage.Draft, BoardRules.FormatStage(PaperStage.Draft)),
    ];

    // The copy's stage; Draft when a new page starts. Only Idea or Draft
    // can be chosen; a choice refused while a save writes is put back.
    public StageChoice? SelectedStartingStage
    {
        get => StartingStages.FirstOrDefault(choice => choice.Stage == _frame.Copy.Working.CurrentStage);
        set
        {
            if (value is null || value == SelectedStartingStage || !StartingStages.Contains(value))
            {
                return;
            }

            if (!_frame.Copy.Edit(working => working.CurrentStage = value.Stage))
            {
                OnPropertyChanged();
            }
        }
    }

    // "Remind me": the copy holds the first deadline's reminder.
    public bool RemindMe
    {
        get => _remindMe;
        set
        {
            if (value == _remindMe)
            {
                return;
            }

            bool done = value
                ? _frame.Copy.Edit(working => working.Reminders.Add(new ManuscriptReminder
                {
                    Id = _reminderId,
                    Title = DeadlineTitle(_deadlineText),
                    DueDate = DeadlineDay,
                }))
                : _frame.Copy.Edit(working => working.Reminders.RemoveAll(reminder => reminder.Id == _reminderId));
            if (!done)
            {
                OnPropertyChanged();
            }
        }
    }

    // The label box and the date are on only while "Remind me" is checked
    // (AddManuscriptForm.vb:333-339), and never on a library that cannot save.
    public bool CanEditDeadline => IsEditable && RemindMe;

    // The label as typed.
    public string DeadlineText
    {
        get => _deadlineText;
        set
        {
            string typed = value ?? string.Empty;
            if (string.Equals(typed, _deadlineText, StringComparison.Ordinal))
            {
                return;
            }

            _deadlineText = typed;
            OnPropertyChanged();
            EditReminder(reminder => reminder.Title = DeadlineTitle(typed));
        }
    }

    // The due date; a cleared date takes back the one before.
    public DateTime? DeadlineDate
    {
        get => _deadlineDate;
        set
        {
            if (value is not DateTime date)
            {
                OnPropertyChanged();
                return;
            }

            if (_deadlineDate == date.Date)
            {
                return;
            }

            _deadlineDate = date.Date;
            OnPropertyChanged();
            EditReminder(reminder => reminder.DueDate = date.Date);
        }
    }

    // The reminder's title for a label: trimmed, or "First deadline".
    public static string DeadlineTitle(string? label) =>
        string.IsNullOrWhiteSpace(label) ? DefaultDeadlineTitle : label.Trim();

    private DateTime DeadlineDay => (_deadlineDate ?? CoreClock.Now.Date.AddDays(DeadlineDaysAhead)).Date;

    // The reminder in the copy, changed while "Remind me" is checked.
    private void EditReminder(Action<ManuscriptReminder> change)
    {
        if (!_remindMe)
        {
            return;
        }

        _frame.Copy.Edit(working =>
        {
            if (working.Reminders.FirstOrDefault(reminder => reminder.Id == _reminderId) is { } reminder)
            {
                change(reminder);
            }
        });
    }

    // After each change to the copy: a new start (a new page, a discard)
    // clears the label and sets the date two weeks ahead under a new
    // reminder id; "Remind me" follows the copy.
    partial void RefreshNewManuscript()
    {
        WorkingCopy copy = _frame.Copy;
        if (copy.Token != _newToken)
        {
            _newToken = copy.Token;
            if (!copy.Working.Reminders.Any(reminder => reminder.Id == _reminderId))
            {
                _reminderId = Guid.NewGuid();
                _deadlineText = string.Empty;
                _deadlineDate = CoreClock.Now.Date.AddDays(DeadlineDaysAhead);
            }
        }

        _remindMe = copy.Working.Reminders.Any(reminder => reminder.Id == _reminderId);
        OnPropertyChanged(nameof(RemindMe));
        OnPropertyChanged(nameof(CanEditDeadline));
        OnPropertyChanged(nameof(DeadlineText));
        OnPropertyChanged(nameof(DeadlineDate));
        OnPropertyChanged(nameof(SelectedStartingStage));
    }

    partial void FrameChangedForNewManuscript(string? property)
    {
        if (property is nameof(ManuscriptEditorViewModel.IsNewManuscript) or nameof(ManuscriptEditorViewModel.IsLoaded))
        {
            OnPropertyChanged(nameof(IsNewManuscript));
            OnPropertyChanged(nameof(ShowsCurrentStage));
            OnPropertyChanged(nameof(CanEditDeadline));
        }
    }

    // == The open Paste a Title Page panel's text is pending input (TITLEPAGE, #425) ==
    // As the decision editor's typed values are (TargetJournalDeadline.cs):
    // today's dialog was modal, so its text could not be left behind.

    partial void HasPendingInTitlePage(ref bool pending) => pending |= _titlePage?.HasInput == true;

    // Save (step 3): an open panel with nothing in it closes; a draft takes
    // nothing, as text not yet used is not in the copy.
    partial void ApplyPendingOfTitlePage(PendingUse use)
    {
        if (use == PendingUse.Save)
        {
            _titlePage?.CloseIfUntouched();
        }
    }

    partial void ClearPendingOfTitlePage() => _titlePage?.ClearPending();

    partial void ProblemsOfTitlePage(List<FieldProblem> found) => _titlePage?.AddProblems(found);

    private TitlePagePanel MakeTitlePage()
    {
        var panel = new TitlePagePanel(_frame);
        panel.PendingChanged += (_, _) => RaisePendingChanged();
        return panel;
    }
}
