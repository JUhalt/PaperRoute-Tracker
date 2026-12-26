using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

// One journal of the shortlist as its row shows it (ShortlistEntryFor,
// EditManuscriptForm.vb:1993-2030; JournalShortlistList.vb): its place and
// status, its name, its details on a line of their own, its facts and its
// evidence, and what its Edit... and its more menu do. A row stands for the
// candidate's id, never the candidate object, because Working is a new object
// graph after each load, discard and save.
public sealed partial class ShortlistRow : ObservableObject
{
    private readonly JournalShortlist _card;
    private bool _canMoveUp;
    private bool _canMoveDown;
    private bool _isTarget;

    [ObservableProperty]
    private string _journalName = string.Empty;

    [ObservableProperty]
    private string _statusText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsPreferred), nameof(IsRuledOut))]
    private CandidateStatus _status;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasDetails))]
    private string _detailsText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFacts))]
    private string _factsText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasEvidence))]
    private string _evidenceText = string.Empty;

    [ObservableProperty]
    private string _evidenceTip = string.Empty;

    [ObservableProperty]
    private string _automationName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsEditing))]
    private CandidateEditor? _editor;

    internal ShortlistRow(JournalShortlist card, Guid id)
    {
        _card = card;
        Id = id;
    }

    public Guid Id { get; }

    // Preferred in the accent; Ruled out muted, its name struck out.
    public bool IsPreferred => Status == CandidateStatus.Preferred;

    public bool IsRuledOut => Status == CandidateStatus.RuledOut;

    public bool HasDetails => DetailsText.Length > 0;

    public bool HasFacts => FactsText.Length > 0;

    public bool HasEvidence => EvidenceText.Length > 0;

    public bool IsEditing => Editor is not null;

    public string EditName => ShortlistTexts.EditName(JournalName);

    public string MoreName => ShortlistTexts.MoreName(JournalName);

    // The buttons are on while the card may change the shortlist.
    public bool CanAct => _card.CanAct;

    // Why the buttons are off now: the library cannot be written, or an
    // editor of the page is open.
    public string WhyOff => _card.WhyWaits;

    // What the more button says: why it is off, or its name.
    public string MoreTip => WhyOff.Length > 0 ? WhyOff : MoreName;

    // The row as the working copy holds the candidate at index, of count.
    internal void Show(JournalCandidate candidate, int index, int count, Manuscript working, AuthorLibraryData library, DateTime today)
    {
        JournalName = candidate.JournalName ?? string.Empty;
        Status = candidate.Status;
        StatusText = ShortlistTexts.StatusText(index, candidate.Status);
        _isTarget = ShortlistTexts.SameJournal(candidate.JournalName, working.TargetJournal);

        List<string> details = [];
        if (_isTarget)
        {
            details.Add(ShortlistTexts.TargetDetail);
        }

        string submitted = JournalShortlistService.SubmissionText(working, candidate, today);
        if (submitted.Length > 0)
        {
            details.Add(submitted);
        }

        string note = ShortlistTexts.ShortNote(candidate.Notes);
        if (note.Length > 0)
        {
            details.Add(note);
        }

        string checks = JournalChoiceGuide.Summary(candidate);
        if (checks.Length > 0)
        {
            details.Add(checks);
        }

        DetailsText = string.Join(ShortlistTexts.DetailSeparator, details);
        FactsText = JournalFactsService.OneLine(JournalShortlist.RecordFor(candidate, library)) ?? string.Empty;
        EvidenceText = JournalShortlistService.EvidenceLine(candidate.Evidence) ?? string.Empty;
        EvidenceTip = ShortlistTexts.EvidenceTip(candidate.Evidence);
        AutomationName = string.Join(", ", new[] { StatusText, JournalName, DetailsText, FactsText, EvidenceText }.Where(part => part.Length > 0));
        _canMoveUp = index > 0;
        _canMoveDown = index < count - 1;
        OnPropertyChanged(nameof(EditName));
        OnPropertyChanged(nameof(MoreName));
        NotifyCommands();
    }

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanAct));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(MoreTip));
        EditCommand.NotifyCanExecuteChanged();
        MakeTargetCommand.NotifyCanExecuteChanged();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
    }

    // Edit... (and a double-click on the row): the editor opens under the row.
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Edit() => _card.OpenEditor(this);

    // Off for the target journal (MenuOpening, JournalShortlistList.vb:617).
    [RelayCommand(CanExecute = nameof(CanMakeTarget))]
    private void MakeTarget() => _card.MakeTarget(Id);

    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => _card.Move(this, -1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => _card.Move(this, 1);

    [RelayCommand(CanExecute = nameof(CanAct))]
    private Task Remove() => _card.RemoveAsync(this);

    private bool CanMakeTarget() => CanAct && !_isTarget;

    private bool CanMoveUp() => CanAct && _canMoveUp;

    private bool CanMoveDown() => CanAct && _canMoveDown;
}
