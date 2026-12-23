using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

// One status in the editor's Status list, named as the core names it.
public sealed record StatusChoice(CandidateStatus Status, string Name)
{
    public override string ToString() => Name;
}

// One line of what is known beside a question: a fact, or a link to open
// in the system's browser (OpenCommand, with Url as its parameter).
public sealed class HintLine
{
    internal HintLine(string text, string url, System.Windows.Input.ICommand open)
    {
        Text = text;
        Url = url;
        OpenCommand = open;
    }

    public string Text { get; }

    public string Url { get; }

    public System.Windows.Input.ICommand OpenCommand { get; }

    public bool IsLink => Url.Length > 0;

    public bool IsText => Url.Length == 0;
}

// One trust or fit question with its check box and what is known beside it
// (ChecksCard and RefreshHints, JournalCandidateForm.vb:236-344). Nothing is
// ticked for the person.
public sealed partial class CheckChoice : ObservableObject
{
    private readonly CandidateEditor _editor;

    [ObservableProperty]
    private bool _isChecked;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasHints))]
    private IReadOnlyList<HintLine> _hints = [];

    internal CheckChoice(CandidateEditor editor, JournalCheck check, bool isChecked)
    {
        _editor = editor;
        Id = check.Id;
        Text = check.Text;
        _isChecked = isChecked;
    }

    public string Id { get; }

    public string Text { get; }

    public bool HasHints => Hints.Count > 0;

    partial void OnIsCheckedChanged(bool value) => _editor.InputChanged();
}

// The shortlist's candidate editor in place (target map 5b, row 70: "an
// editor that expands under the shortlist row"), today's Add Journal to
// Shortlist and Shortlisted Journal window (JournalCandidateForm.vb) in its
// order: the journal, suggested from the Journal Library and past
// submissions; its status; the person's history with it, as Insights
// computes it; why it is considered; the trust questions with their
// attribution and the fit questions with their source, each with what the
// Journals page knows beside it. Add (OK when editing) is on once a journal
// is named, as today; Cancel keeps nothing. What it keeps goes into the
// working copy and waits for the page's Save.
public sealed partial class CandidateEditor : ObservableObject
{
    private readonly JournalShortlist _card;
    private readonly string _openedName;
    private readonly CandidateStatus _openedStatus;
    private readonly string _openedNotes;
    private readonly HashSet<string> _openedChecks;
    private readonly CandidateEvidence? _evidence;
    private readonly string _evidenceKey;
    private readonly JournalRecord? _ownRecord;
    private bool _inputSaid;

    [ObservableProperty]
    private string _journalText;

    [ObservableProperty]
    private StatusChoice _selectedStatus;

    [ObservableProperty]
    private string _notes;

    [ObservableProperty]
    private string _historyText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLinkMessage))]
    private string _linkMessage = string.Empty;

    internal CandidateEditor(JournalShortlist card, JournalCandidate? candidate, JournalRecord? ownRecord, IReadOnlyList<string> journalNames)
    {
        _card = card;
        CandidateId = candidate?.Id;
        _openedName = candidate?.JournalName ?? string.Empty;
        _openedStatus = candidate?.Status ?? CandidateStatus.Considering;
        _openedNotes = candidate?.Notes ?? string.Empty;
        _openedChecks = JournalChoiceGuide.Answered(candidate);
        _evidence = candidate?.Evidence;
        _evidenceKey = candidate is null ? string.Empty : ShortlistTexts.NameKey(candidate.JournalName);
        _ownRecord = ownRecord;
        JournalNames = journalNames;
        _journalText = _openedName;
        _notes = _openedNotes;
        _selectedStatus = Statuses.Single(choice => choice.Status == _openedStatus);
        TrustChecks = [.. JournalChoiceGuide.TrustChecks.Select(check => new CheckChoice(this, check, _openedChecks.Contains(check.Id)))];
        FitChecks = [.. JournalChoiceGuide.FitChecks.Select(check => new CheckChoice(this, check, _openedChecks.Contains(check.Id)))];
        RefreshJournal();
    }

    // Raised when the typed values begin or end being different from those
    // the editor opened with.
    public event EventHandler? InputStateChanged;

    // Null for Add Journal...; the candidate's id for Edit.
    public Guid? CandidateId { get; }

    public bool IsNew => CandidateId is null;

    public string Heading => IsNew ? ShortlistTexts.AddHeading : ShortlistTexts.EditHeading;

    public string OkText => IsNew ? ShortlistTexts.AddButtonText : ShortlistTexts.OkButtonText;

    // Where Save's problem is filed, and the editor's buttons' ids.
    public string AutomationKey => IsNew ? "Manuscript.Shortlist.Editor.New" : "Manuscript.Shortlist.Editor";

    // The names offered: the Journal Library's, every target journal and
    // every journal submitted to, once each, in order (PromptCandidate,
    // EditManuscriptForm.vb:2056-2062; JournalCandidateForm.vb:111-113).
    public IReadOnlyList<string> JournalNames { get; }

    // The four statuses in the core's order (JournalCandidateForm.vb:123-126).
    public static IReadOnlyList<StatusChoice> Statuses { get; } =
        [.. Enum.GetValues<CandidateStatus>().Select(status => new StatusChoice(status, JournalShortlistService.StatusName(status)))];

    public IReadOnlyList<CheckChoice> TrustChecks { get; }

    public IReadOnlyList<CheckChoice> FitChecks { get; }

    public static string TrustHeading => JournalChoiceGuide.TrustHeading;

    public static string FitHeading => JournalChoiceGuide.FitHeading;

    public static string Attribution => JournalChoiceGuide.Attribution;

    public static string FitSource => JournalChoiceGuide.FitSource;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    public bool HasLinkMessage => LinkMessage.Length > 0;

    // The journal named, trimmed (Accept, :386).
    public string JournalName => (JournalText ?? string.Empty).Trim();

    // Something differs from what the editor opened with: a new editor with
    // anything typed, chosen or ticked; an open one with any change.
    public bool HasInput =>
        !string.Equals(JournalName, _openedName.Trim(), StringComparison.Ordinal) ||
        SelectedStatus.Status != _openedStatus ||
        !string.Equals((Notes ?? string.Empty).Trim(), _openedNotes.Trim(), StringComparison.Ordinal) ||
        !_openedChecks.SetEquals(CheckedIds());

    // Save's line for typed values.
    public string Unfinished => IsNew ? ShortlistTexts.AddUnfinished : ShortlistTexts.EditUnfinished;

    // The ids of the questions ticked, trust first, in the guide's order.
    public List<string> CheckedIds() => [.. TrustChecks.Concat(FitChecks).Where(check => check.IsChecked).Select(check => check.Id)];

    // Save stopped on this editor: its line under the buttons.
    internal void ShowUnfinished() => UnfinishedProblem = HasInput ? Unfinished : string.Empty;

    internal void NotifyCommands()
    {
        OkCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
    }

    // The library or the session changed: the history and the hints are read again.
    internal void Refresh() => RefreshJournal();

    internal void InputChanged()
    {
        if (!HasInput)
        {
            UnfinishedProblem = string.Empty;
        }

        bool now = HasInput;
        if (now != _inputSaid)
        {
            _inputSaid = now;
            OnPropertyChanged(nameof(HasInput));
            InputStateChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // Add or OK: on once a journal is named (RefreshJournal, :327).
    [RelayCommand(CanExecute = nameof(CanOk))]
    private void Ok() => _card.Commit(this);

    private bool CanOk() => JournalName.Length > 0 && _card.CanWrite;

    [RelayCommand]
    private void Cancel() => _card.CancelEditor(this);

    // A hint's link, the attribution's source or its license, opened in the
    // system's browser; a line under the questions says when it did not open.
    [RelayCommand]
    private async Task OpenLink(string? address)
    {
        LinkMessage = string.Empty;
        if (address is null || !UrlSafetyService.IsSafeHttpUrl(address) || !await _card.OpenLinkAsync(new Uri(address.Trim(), UriKind.Absolute)))
        {
            LinkMessage = ShortlistTexts.CouldNotOpenLink;
        }
    }

    // How to choose a journal (JournalCandidateForm.ShowGuide): Help beside
    // the editor, which stays open with what is typed.
    [RelayCommand]
    private void ShowGuide() => _card.ShowGuide();

    [RelayCommand]
    private Task OpenSource() => OpenLink(JournalChoiceGuide.SourceUrl);

    [RelayCommand]
    private Task OpenLicense() => OpenLink(JournalChoiceGuide.LicenseUrl);

    partial void OnJournalTextChanged(string value)
    {
        RefreshJournal();
        OkCommand.NotifyCanExecuteChanged();
        InputChanged();
    }

    partial void OnSelectedStatusChanged(StatusChoice value) => InputChanged();

    partial void OnNotesChanged(string value) => InputChanged();

    // The history line and the hints follow the journal named
    // (RefreshJournal, :325-331): the candidate's own record while the name
    // is still its own, else the Journal Library's by name; its evidence only
    // while the box still names it.
    private void RefreshJournal()
    {
        string name = JournalName;
        HistoryText = name.Length == 0 ? ShortlistTexts.ChooseJournal : ShortlistTexts.HistoryPrefix + _card.HistoryFor(name);
        bool own = CandidateId is not null && string.Equals(ShortlistTexts.NameKey(name), _evidenceKey, StringComparison.Ordinal);
        JournalRecord? record = name.Length == 0 ? null : own ? _ownRecord : _card.LibraryRecordNamed(name);
        CandidateEvidence? evidence = name.Length > 0 && own ? _evidence : null;
        foreach (CheckChoice check in TrustChecks.Concat(FitChecks))
        {
            check.Hints = [.. JournalFactsService.HintFor(check.Id, record, evidence).Select(part => new HintLine(part.Text ?? string.Empty, part.Url ?? string.Empty, OpenLinkCommand))];
        }
    }
}
