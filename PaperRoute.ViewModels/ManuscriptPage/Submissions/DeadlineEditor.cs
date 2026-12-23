using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions;

// The revision deadline's Set / Edit... (EditManuscriptForm.vb:2426-2620),
// beside the latest submission's dates: today it opens Edit Editorial
// Decision on the latest decision, whose deadline row (AddDecisionForm.vb:
// 181-191, 594-600) this editor brings into the page: "Set deadline" and
// its date, on only while ticked, thirty days ahead by default. Save Changes
// writes the deadline into the latest decision through the working copy's
// edit door and puts the manuscript right from it (ApplyDecision), as
// today's OK does; Cancel drops it. The rest of the decision (its kind, its
// date, its notes) is the decision editor's, which wave 4 of #427 builds.
public sealed partial class DeadlineEditor : ObservableObject
{
    public const string SetDeadlineText = "Set deadline";

    public const string DateName = "Revision deadline";

    public const string SaveChangesText = "Save Changes";

    public const string CancelText = "Cancel";

    public const int DefaultDays = 30;

    // Save stopped on a deadline changed and not kept yet.
    public const string Unfinished = "Choose Save Changes to keep this deadline, or Cancel.";

    private readonly SubmissionsSection _section;
    private readonly bool _openedSet;
    private readonly DateTime _openedDate;
    private DateTime _date;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private bool _isSet;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    internal DeadlineEditor(SubmissionsSection section, Guid submissionId, Guid decisionId, DateTime? deadline, DateTime today)
    {
        _section = section;
        SubmissionId = submissionId;
        DecisionId = decisionId;
        _openedSet = deadline.HasValue;
        _openedDate = (deadline ?? today.Date.AddDays(DefaultDays)).Date;
        _isSet = _openedSet;
        _date = _openedDate;
        DateTyped = new TypedDate(() => Date, date => Date = date, () => OnPropertyChanged(nameof(HasInput)));
    }

    public Guid SubmissionId { get; }

    public Guid DecisionId { get; }

    // The deadline; a cleared date takes back the one before.
    public DateTime? Date
    {
        get => _date;
        set
        {
            if (value is not DateTime date)
            {
                OnPropertyChanged();
                return;
            }

            if (_date == date.Date)
            {
                return;
            }

            _date = date.Date;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
        }
    }

    // What is typed in the date box and not taken yet.
    public TypedDate DateTyped { get; }

    // The date box, while its text is no date; it counts only while ticked.
    internal TypedDate? RefusedDate => IsSet && DateTyped.IsRefused ? DateTyped : null;

    // The deadline the editor writes: the date while ticked, else none.
    public DateTime? Deadline => IsSet ? _date : null;

    public bool HasInput => IsSet != _openedSet || (IsSet && DateTyped.DiffersFrom(_openedDate));

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Save stopped on this editor: the date box says what it needs, else the
    // line under the buttons.
    internal void ShowUnfinished()
    {
        RefusedDate?.ShowProblem();
        UnfinishedProblem = HasInput && RefusedDate is null ? Unfinished : string.Empty;
    }

    // A date typed is taken; text that is no date stays.
    internal void TakeDates()
    {
        if (IsSet)
        {
            DateTyped.Take();
        }
    }

    [RelayCommand(CanExecute = nameof(CanSave))]
    private void Save() => _section.CommitDeadline(this);

    private bool CanSave() => _section.CanChange;

    [RelayCommand]
    private void Cancel() => _section.CancelDeadline(this);

    internal void NotifyCommands() => SaveCommand.NotifyCanExecuteChanged();
}
