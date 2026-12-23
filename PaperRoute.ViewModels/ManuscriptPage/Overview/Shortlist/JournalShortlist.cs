using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Overview.Shortlist;

// Where the view puts the keyboard when the card asks.
public enum ShortlistFocus
{
    // A row's Edit... and its more button.
    Edit,
    More,

    // Add Journal....
    Add,

    // The open editor's journal box, and its Add or OK.
    EditorJournal,
    EditorOk,
}

// A request for the keyboard: a part of a row (RowId), or of the card.
public sealed record ShortlistFocusRequest(Guid? RowId, ShortlistFocus Part);

// The Overview's Journal shortlist card (#424, build 9, SHORTLIST; target map
// 5a row 15 and 5b row 70), as 1.0.x has it (EditManuscriptForm.vb:1801-2136):
// the offer of the next journal after a rejection or a withdrawal, the rows in
// the person's order, the empty text, and Add Journal.... Add Journal... and
// a row's Edit... open the candidate editor in place (CandidateEditor), under
// the list or under the row, where today's window was modal. A row's more
// menu holds Make Target Journal, Move Up, Move Down and Remove from
// Shortlist. Every change goes into the frame's working copy through its edit
// door and waits for the page's Save; Discard drops it.
//
// One editor is open at a time, as today's window was modal: while it is
// open, and while the Overview's revision deadline editor or an editor of the
// Submissions or Readiness & Packets section is open, the card's commands are off. While the library
// cannot be written now (read-only, a save writes, library work runs) every
// command is off and the line under the buttons says why (LibraryWrites, the
// section's WhyNoWrite).
//
// Find Journals... (inventory row 71) is the online lookup of #422's Stage
// panel and is not shown here until that panel brings it. The "How to choose
// a journal" link, here and in the editor, opens the Help panel at that topic.
public sealed partial class JournalShortlist : ObservableObject
{
    // Save stopped on the open editor's typed values, under this name.
    public const string EditorField = "Overview.Shortlist.Editor";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly OverviewSection _section;
    private readonly Dictionary<Guid, ShortlistRow> _rows = [];
    private CandidateEditor? _editor;
    private LibraryStatistics? _statistics;
    private Guid? _offerId;
    private string _offerText = string.Empty;
    private SubmissionsSection? _submissions;
    private bool _listening;

    internal JournalShortlist(ManuscriptEditorViewModel frame, OverviewSection section)
    {
        _frame = frame;
        _section = section;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;

        // The library became read-only or writable again.
        frame.CanSaveChanged += (_, _) => NotifyCommands();
        Refresh();
    }

    // The editor's typed values began or ended, or it opened or closed.
    public event EventHandler? PendingChanged;

    // The view moves the keyboard as asked, once the rows are laid out.
    public event EventHandler<ShortlistFocusRequest>? FocusRequested;

    public static string Title => ShortlistTexts.CardTitle;

    // The rows, in the person's order.
    public SyncedCollection<ShortlistRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    public bool IsEmpty => Rows.Count == 0;

    // The editor open, if any; Add Journal...'s shows under the list.
    public CandidateEditor? Editor
    {
        get => _editor;
        private set
        {
            if (SetProperty(ref _editor, value))
            {
                OnPropertyChanged(nameof(NewEditor));
                OnPropertyChanged(nameof(IsAdding));
                OnPropertyChanged(nameof(IsEditing));
                _frame.OverviewEditorChanged();
            }
        }
    }

    public CandidateEditor? NewEditor => Editor is { IsNew: true } editor ? editor : null;

    public bool IsAdding => NewEditor is not null;

    public bool IsEditing => Editor is not null;

    // After a rejection or a withdrawal, the next journal to try.
    public string OfferText
    {
        get => _offerText;
        private set
        {
            if (SetProperty(ref _offerText, value))
            {
                OnPropertyChanged(nameof(HasOffer));
            }
        }
    }

    public bool HasOffer => OfferText.Length > 0;

    // The library may be written now: a record is loaded, the library can
    // be saved, no save writes and no library work runs.
    public bool CanWrite =>
        _frame.IsLoaded && !_frame.IsReadOnly && !_frame.IsInputBlocked && !_frame.IsSaving && !_frame.IsLibraryBusy;

    // The card's commands may run: the library may be written and no editor
    // is open here or elsewhere on the page.
    public bool CanAct => CanWrite && Editor is null && !OtherEditorOpen;

    // Why the commands are off: the read-only line, or the saving line.
    public string WhyOff => CanWrite ? string.Empty : _section.WhyNoWrite is { Length: > 0 } line ? line : LibrarySaveReport.SavingText;

    public bool HasWhyOff => WhyOff.Length > 0;

    // Another editor of the page is open: the Overview's revision deadline
    // editor or a related link's (TAGSLINKS), one of the Submissions
    // section's (its list is off then), or one of the Readiness & Packets
    // section's: a requirement's notes, a packet's or a packet file's (PACKETS).
    private bool OtherEditorOpen =>
        _section.IsEditingRevisionDeadline || _section.IsEditingLink || _submissions is { IsListEnabled: false } || _frame.IsReadinessEditing;

    private static DateTime Today => CoreClock.Now.Date;

    private AuthorLibraryData Library => _frame.Copy.Library;

    // The candidate's Journal Library record: by its link, by its evidence's
    // ISSNs, else by name (ShortlistRecord, EditManuscriptForm.vb:2037-2049).
    public static JournalRecord? RecordFor(JournalCandidate candidate, AuthorLibraryData library)
    {
        ArgumentNullException.ThrowIfNull(candidate);
        ArgumentNullException.ThrowIfNull(library);
        List<JournalRecord> journals = [.. (library.Journals ?? []).OfType<JournalRecord>()];
        if (candidate.JournalId is Guid id && journals.FirstOrDefault(item => item.Id == id) is { } linked)
        {
            return linked;
        }

        if (candidate.Evidence is { Issns.Count: > 0 } evidence &&
            journals.FirstOrDefault(item => IssnService.NormalizeList(item.Issns).Intersect(evidence.Issns).Any()) is { } byIssn)
        {
            return byIssn;
        }

        return journals.FirstOrDefault(item => ShortlistTexts.SameJournal(item.Name, candidate.JournalName));
    }

    // After the copy's Changed, a load, a discard or a save: the rows by id,
    // the offer, and the open editor's history and hints.
    internal void Refresh()
    {
        Listen();
        Manuscript working = _frame.Copy.Working;
        List<JournalCandidate> list = [.. (working.JournalShortlist ?? []).OfType<JournalCandidate>()];
        DateTime today = Today;
        var wanted = new List<ShortlistRow>(list.Count);
        var kept = new HashSet<Guid>();
        for (int index = 0; index < list.Count; index++)
        {
            JournalCandidate candidate = list[index];
            if (!kept.Add(candidate.Id))
            {
                continue;
            }

            if (!_rows.TryGetValue(candidate.Id, out ShortlistRow? row))
            {
                row = new ShortlistRow(this, candidate.Id);
                _rows[candidate.Id] = row;
            }

            row.Show(candidate, index, list.Count, working, Library, today);
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(id => !kept.Contains(id)).ToList())
        {
            if (Editor is { CandidateId: Guid editing } && editing == gone)
            {
                CloseEditor();
            }

            _rows.Remove(gone);
        }

        Rows.SyncInto(wanted, int.MaxValue);
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(IsEmpty));

        RerouteOffer? offer = JournalShortlistService.RerouteOfferFor(working, today);
        _offerId = offer?.NextCandidate?.Id;
        OfferText = offer is null ? string.Empty : ShortlistTexts.OfferText(offer);
        Editor?.Refresh();
        NotifyCommands();
    }

    // A new record, a discard, a save, or a No on leaving: the editor closes.
    internal void Clear() => CloseEditor();

    internal bool HasPendingInput() => Editor?.HasInput == true;

    internal void AddProblems(List<FieldProblem> found)
    {
        if (Editor is { HasInput: true } editor)
        {
            found.Add(new FieldProblem(EditorField, editor.Unfinished));
        }
    }

    // Save (step 3): an editor with nothing changed closes, its row's Edit
    // taking the keyboard back.
    internal void CloseIfUntouched()
    {
        if (Editor is { HasInput: false } editor)
        {
            CloseEditor();
            FocusAfter(editor);
        }
    }

    // The person's history with the journal named, as Insights computes it
    // (PromptCandidate, EditManuscriptForm.vb:2064-2070).
    internal string HistoryFor(string name)
    {
        _statistics ??= RouteAnalyticsService.ForLibrary(_frame.LibraryManuscripts, Today, Library.Journals ?? []);
        return RouteAnalyticsService.DescribeHistory(RouteAnalyticsService.FindHistory(_statistics, name, LibraryRecordNamed(name)?.Id));
    }

    // The Journal Library's record of that name.
    internal JournalRecord? LibraryRecordNamed(string name) =>
        (Library.Journals ?? []).FirstOrDefault(item => item is not null && ShortlistTexts.SameJournal(item.Name, name));

    internal Task<bool> OpenLinkAsync(Uri address) => _frame.PageInteractions.OpenLinkAsync(address);

    // How to choose a journal (EditManuscriptForm.vb:1893-1899): Help at that
    // topic (#435, build 20, HELP). It changes nothing, so it is never off.
    [RelayCommand]
    internal void ShowGuide() => _frame.ShowHelp(Help.HelpPlaces.ChoosingAJournal);

    // Add Journal...: the editor opens under the list, empty, Considering.
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Add()
    {
        if (CanAct)
        {
            OpenEditorFor(null);
        }
    }

    // Make It the Target Journal on the offer: only the target journal changes.
    [RelayCommand(CanExecute = nameof(CanTakeOffer))]
    private void TakeOffer()
    {
        if (CanTakeOffer() && _offerId is Guid id)
        {
            MakeTarget(id);
            RequestFocus(id, ShortlistFocus.Edit);
        }
    }

    private bool CanTakeOffer() => CanAct && _offerId is not null;

    // Edit... on a row: the editor opens under it with the candidate's values.
    internal void OpenEditor(ShortlistRow row)
    {
        if (CanAct)
        {
            OpenEditorFor(row.Id);
        }
    }

    // Add or OK (AddShortlistCandidate and EditShortlistCandidate,
    // EditManuscriptForm.vb:2088-2113): a new journal joins once, linked to
    // its library record when the name matches one, and takes the status,
    // the reasons and the checks; an edited one renamed is linked again by
    // its new name and loses Find Journals' evidence.
    internal void Commit(CandidateEditor editor)
    {
        if (!CanWrite || !ReferenceEquals(editor, Editor) || editor.JournalName.Length == 0)
        {
            return;
        }

        string name = editor.JournalName;
        CandidateStatus status = editor.SelectedStatus.Status;
        string notes = (editor.Notes ?? string.Empty).Trim();
        List<string> checks = editor.CheckedIds();
        List<JournalRecord> journals = [.. (Library.Journals ?? []).OfType<JournalRecord>()];
        Guid? kept = null;
        bool done = _frame.Copy.Edit(working =>
        {
            JournalCandidate? candidate;
            if (editor.CandidateId is Guid id)
            {
                candidate = (working.JournalShortlist ?? []).FirstOrDefault(item => item is not null && item.Id == id);
                if (candidate is null)
                {
                    return;
                }

                if (!ShortlistTexts.SameJournal(name, candidate.JournalName))
                {
                    JournalRecord? record = journals.FirstOrDefault(item => ShortlistTexts.SameJournal(item.Name, name));
                    candidate.JournalName = record?.Name ?? name;
                    candidate.JournalId = record?.Id;
                    candidate.Evidence = null;
                }
            }
            else
            {
                candidate = JournalShortlistService.Add(working, name, journals, status);
            }

            candidate.Status = status;
            candidate.Notes = notes;
            candidate.Checks = checks;
            kept = candidate.Id;
        });
        if (done)
        {
            CloseEditor();
            RequestFocus(kept, kept is null ? ShortlistFocus.Add : ShortlistFocus.Edit);
        }
    }

    // Cancel, and Esc in the editor: nothing is kept.
    internal void CancelEditor(CandidateEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        CloseEditor();
        FocusAfter(editor);
    }

    // Make Target Journal (MakeShortlistTarget, :2129-2136): the target
    // journal's text and link become the candidate's, and the box shows it.
    internal void MakeTarget(Guid id)
    {
        if (CanAct)
        {
            _frame.Copy.MakeShortlistTarget(id);
        }
    }

    // Move Up and Move Down (JournalShortlistService.Move): the keyboard
    // stays on the moved row's more button.
    internal void Move(ShortlistRow row, int by)
    {
        if (!CanAct)
        {
            return;
        }

        Guid id = row.Id;
        if (_frame.Copy.Edit(working =>
        {
            if ((working.JournalShortlist ?? []).FirstOrDefault(item => item is not null && item.Id == id) is { } candidate)
            {
                JournalShortlistService.Move(working, candidate, by);
            }
        }))
        {
            RequestFocus(id, ShortlistFocus.More);
        }
    }

    // Remove from Shortlist, after Yes to the question (No the default): the
    // keyboard goes to the next row's Edit..., or the last row's, or to Add
    // Journal... when none is left.
    internal async Task RemoveAsync(ShortlistRow row)
    {
        if (!CanAct)
        {
            return;
        }

        Guid id = row.Id;
        int token = _frame.Copy.Token;
        int at = Rows.IndexOf(row);
        if (!await _frame.PageInteractions.ConfirmRemoveFromShortlistAsync(ShortlistTexts.RemoveQuestion(row.JournalName)) || !CanAct)
        {
            RequestFocus(id, ShortlistFocus.More);
            return;
        }

        if (!_frame.Copy.Edit(token, working => working.JournalShortlist?.RemoveAll(item => item is not null && item.Id == id)))
        {
            return;
        }

        RequestFocus(Rows.Count == 0 ? null : Rows[Math.Clamp(at, 0, Rows.Count - 1)].Id, Rows.Count == 0 ? ShortlistFocus.Add : ShortlistFocus.Edit);
    }

    private void OpenEditorFor(Guid? id)
    {
        Manuscript working = _frame.Copy.Working;
        JournalCandidate? candidate = id is Guid wanted ? (working.JournalShortlist ?? []).FirstOrDefault(item => item is not null && item.Id == wanted) : null;
        if (id is not null && candidate is null)
        {
            return;
        }

        _statistics = null;
        var editor = new CandidateEditor(this, candidate, candidate is null ? null : RecordFor(candidate, Library), JournalNames());
        editor.InputStateChanged += (_, _) => PendingChanged?.Invoke(this, EventArgs.Empty);
        Editor = editor;
        if (candidate is not null && _rows.TryGetValue(candidate.Id, out ShortlistRow? row))
        {
            row.Editor = editor;
        }

        NotifyCommands();
        PendingChanged?.Invoke(this, EventArgs.Empty);
        RequestFocus(id, ShortlistFocus.EditorJournal);
    }

    private void CloseEditor()
    {
        if (Editor is not { } editor)
        {
            return;
        }

        if (editor.CandidateId is Guid id && _rows.TryGetValue(id, out ShortlistRow? row))
        {
            row.Editor = null;
        }

        Editor = null;
        NotifyCommands();
        PendingChanged?.Invoke(this, EventArgs.Empty);
    }

    // The keyboard back where the editor was opened from.
    private void FocusAfter(CandidateEditor editor) =>
        RequestFocus(editor.CandidateId, editor.CandidateId is null ? ShortlistFocus.Add : ShortlistFocus.Edit);

    // The names the journal box offers.
    private List<string> JournalNames()
    {
        List<string> names = [.. (Library.Journals ?? []).OfType<JournalRecord>().Select(item => item.Name ?? string.Empty)];
        foreach (Manuscript manuscript in _frame.LibraryManuscripts.OfType<Manuscript>())
        {
            names.Add(manuscript.TargetJournal ?? string.Empty);
            names.AddRange((manuscript.Submissions ?? []).OfType<JournalSubmission>().Select(item => item.JournalName ?? string.Empty));
        }

        return [.. names.Where(name => !string.IsNullOrWhiteSpace(name))
            .Distinct(StringComparer.CurrentCultureIgnoreCase)
            .Order(StringComparer.CurrentCultureIgnoreCase)];
    }

    // The Links card's editor opened or closed (OverviewSection, TAGSLINKS).
    internal void LinkEditorChanged() => NotifyCommands();

    private void RequestFocus(Guid? rowId, ShortlistFocus part) => FocusRequested?.Invoke(this, new ShortlistFocusRequest(rowId, part));

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(CanWrite));
        OnPropertyChanged(nameof(CanAct));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(HasWhyOff));
        AddCommand.NotifyCanExecuteChanged();
        TakeOfferCommand.NotifyCanExecuteChanged();
        foreach (ShortlistRow row in Rows)
        {
            row.NotifyCommands();
        }

        Editor?.NotifyCommands();
    }

    // The other editors of the page, heard once the frame's sections exist.
    private void Listen()
    {
        if (_listening || _frame.Sections is null)
        {
            return;
        }

        _listening = true;
        _section.RevisionDeadline.PropertyChanged += OnOtherEditorChanged;
        _submissions = _frame.Sections.OfType<SubmissionsSection>().FirstOrDefault();
        if (_submissions is not null)
        {
            _submissions.PropertyChanged += OnOtherEditorChanged;
        }
    }

    private void OnOtherEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        // The deadline editor's IsEditing, the section's IsListEnabled.
        if (e.PropertyName is nameof(SubmissionsSection.IsListEnabled) or nameof(IsEditing))
        {
            NotifyCommands();
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
            case nameof(ManuscriptEditorViewModel.IsReadOnly):
            case nameof(ManuscriptEditorViewModel.WhyReadOnly):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
            case nameof(ManuscriptEditorViewModel.IsLibraryBusy):
                NotifyCommands();
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                Editor?.ShowUnfinished();
                break;
        }
    }

    // Save stopped on the editor's typed values: the Overview is shown, and
    // the keyboard goes to the editor's Add or OK, its line under it.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && Editor is { } editor)
        {
            _frame.ShowSection(OverviewSection.SectionKey);
            editor.ShowUnfinished();
            RequestFocus(editor.CandidateId, ShortlistFocus.EditorOk);
        }
    }
}
