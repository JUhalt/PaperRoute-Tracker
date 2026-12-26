using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Responses;

// Where the Reviewer Responses' view puts the keyboard when it asks.
public enum ResponsesFocus
{
    // Add Comment...
    Add,

    // The list, on its selected row.
    List,

    // Export Markdown...
    Export,
}

// The selected submission's Reviewer Responses tab (#427, build 12, REVIEWS;
// target map rows 21, 92 and 93), in place of today's inline matrix
// (ReviewerResponseMatrixForm.vb with inline:=True, SubmissionDetailsForm.vb:
// 530-548): Show status and the count, the list of comments (today's drawn
// rows) above the selected one's details, Add Comment..., Edit..., Remove,
// Move Up and Move Down, today's line about saving, and Export Markdown....
// Add Comment... and Edit... open the reviewer comment editor
// (ResponseEditor, ReviewerResponseItemForm.vb) in place of the list; Export
// Markdown... opens the export panel (ResponseExport) in its place.
//
// Every change goes through the frame's working copy (Copy.Edit) with the
// core's own steps (ReviewerResponseService.AddItem, UpdateItem, RemoveItem,
// MoveItem), so the page's Save writes it and Discard drops it, as today's
// inline matrix edited the page's copy. Rows hold ids; a new record, a
// discard or a save closes the editor. Reordering uses the complete stored
// order, so Move Up and Move Down work only under All statuses, as today.
// The comment editor and the section's other editors (the submission's, the
// revision deadline's, the decision editors) lock each other: only one is
// open at a time. The export panel holds the submission list, the tabs and
// those editors too while it is open, as today's window stood over them.
//
// While the library is read-only, or a save writes, or library work runs,
// every control that writes is off and says why (the section's WhyNoWrite),
// and refuses when it runs anyway. Export writes no library: it is off only
// while a save writes or library work runs. Add from Letter... (the
// assistant's) is in ReviewerResponsesList.Letter.cs (#422).
public sealed partial class ReviewerResponsesList : ObservableObject
{
    // Save stopped on the editor's typed values, under this name.
    public const string EditorField = "Submissions.Responses.Editor";

    // Save stopped on the export's text the person changed, under this name.
    public const string ExportField = "Submissions.Responses.Export";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly SubmissionsSection _section;
    private readonly Dictionary<Guid, ResponseRow> _rows = [];
    private Guid? _submissionId;
    private ResponseRow? _selected;
    private ResponseStatusChoice _filter = ResponseTexts.Filters[0];
    private ResponseEditor? _editor;
    private ResponseExport? _export;
    private string _message = string.Empty;
    private string _countText = string.Empty;
    private string _addressedText = string.Empty;
    private string _hint = string.Empty;
    private string _detailsText = string.Empty;

    internal ReviewerResponsesList(ManuscriptEditorViewModel frame, SubmissionsSection section)
    {
        _frame = frame;
        _section = section;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
        frame.Editors.Join(this, nameof(Editor), () => IsEditing, PageEditors.FinishOrCancel(SubmissionsSection.SectionKey));
        frame.Editors.Join(this, nameof(Export), () => IsExporting, PageEditors.FinishOrClose(SubmissionsSection.SectionKey));
    }

    // The view moves the keyboard as asked, once laid out.
    public event EventHandler<ResponsesFocus>? FocusRequested;

    // The comments shown, in the stored order, under the status chosen.
    public SyncedCollection<ResponseRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    public IReadOnlyList<ResponseStatusChoice> Filters => ResponseTexts.Filters;

    // Show status: All statuses at first; another status shows only its
    // comments, the selection kept when it is among them.
    public ResponseStatusChoice SelectedFilter
    {
        get => _filter;
        set
        {
            if (value is null || ReferenceEquals(_filter, value))
            {
                OnPropertyChanged();
                return;
            }

            _filter = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(IsAllStatuses));
            Refresh();
        }
    }

    public bool IsAllStatuses => _filter.Status is null;

    // "3 shown / 4 comments", then how many are addressed.
    public string CountText
    {
        get => _countText;
        private set => SetProperty(ref _countText, value);
    }

    public string AddressedText
    {
        get => _addressedText;
        private set
        {
            if (SetProperty(ref _addressedText, value))
            {
                OnPropertyChanged(nameof(HasAddressedText));
            }
        }
    }

    public bool HasAddressedText => AddressedText.Length > 0;

    // The list's line when it shows nothing (today's EmptyHint).
    public string Hint
    {
        get => _hint;
        private set
        {
            if (SetProperty(ref _hint, value))
            {
                OnPropertyChanged(nameof(HasHint));
            }
        }
    }

    public bool HasHint => Hint.Length > 0;

    // The row selected, kept by id; else the first shown, as today.
    public ResponseRow? SelectedRow
    {
        get => _selected;
        set
        {
            if (ReferenceEquals(_selected, value))
            {
                return;
            }

            if (value is null && IsEditing && _selected is not null)
            {
                // The list keeps its row while the editor is open.
                OnPropertyChanged();
                return;
            }

            _selected = value;
            Message = string.Empty;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasSelection));
            RaiseDetails();
            NotifyCommands();
        }
    }

    public bool HasSelection => SelectedRow is not null;

    // The selected comment's details; empty with none.
    public string DetailsText
    {
        get => _detailsText;
        private set => SetProperty(ref _detailsText, value);
    }

    // The comment editor open in place of the list, if any.
    public ResponseEditor? Editor
    {
        get => _editor;
        private set
        {
            ResponseEditor? old = _editor;
            if (SetProperty(ref _editor, value))
            {
                _startingPoint?.Abandon();
                if (old is not null)
                {
                    old.PropertyChanged -= OnEditorChanged;
                }

                if (value is not null)
                {
                    value.PropertyChanged += OnEditorChanged;
                }

                OnPropertyChanged(nameof(IsEditing));
                OnPropertyChanged(nameof(ShowsList));
            }
        }
    }

    public bool IsEditing => Editor is not null;

    // The export panel open in place of the list, if any. While it is open
    // the submission list, the tabs and the section's editors wait, as
    // today's window stood over them: its text, which the person may have
    // edited, belongs to the submission shown.
    public ResponseExport? Export
    {
        get => _export;
        private set
        {
            ResponseExport? old = _export;
            if (SetProperty(ref _export, value))
            {
                if (old is not null)
                {
                    old.PropertyChanged -= OnExportChanged;
                }

                if (value is not null)
                {
                    value.PropertyChanged += OnExportChanged;
                }

                OnPropertyChanged(nameof(IsExporting));
                OnPropertyChanged(nameof(ShowsList));
                OnPropertyChanged(nameof(IsLetterShown));
            }
        }
    }

    public bool IsExporting => Export is not null;

    // The filter, the list, the details and the buttons: neither the editor
    // nor the export panel is open.
    public bool ShowsList => !IsEditing && !IsExporting;

    // Why a step was refused, in the core's words (today the step failed
    // with the same words).
    public string Message
    {
        get => _message;
        private set
        {
            if (SetProperty(ref _message, value))
            {
                OnPropertyChanged(nameof(HasMessage));
            }
        }
    }

    public bool HasMessage => Message.Length > 0;

    // Why a control that writes is off now, as the section says it.
    public string WhyNoWrite => _section.WhyNoWrite;

    // Why a button that opens the editor or changes the list is off now.
    public string WhyOff => _section.WhyOff;

    // Why Export Markdown... is off now: a save writes or library work runs.
    public string WhyNoExport =>
        _frame.IsLoaded && (_frame.IsSaving || _frame.IsLibraryBusy || _frame.IsInputBlocked) ? LibrarySaveReport.SavingText : string.Empty;

    // Save Comment may change the copy now.
    internal bool CanChange => _section.CanChange;

    // The submission shown, as the section's list selects it: another
    // submission closes the editor and the export panel and shows all
    // statuses, as today's matrix opened for each submission.
    internal void Show(Guid? submissionId)
    {
        if (_submissionId == submissionId)
        {
            return;
        }

        _submissionId = submissionId;
        CloseEditor();
        Export = null;
        _selected = null;
        Message = string.Empty;
        if (_filter.Status is not null)
        {
            _filter = ResponseTexts.Filters[0];
            OnPropertyChanged(nameof(SelectedFilter));
            OnPropertyChanged(nameof(IsAllStatuses));
        }

        Refresh();
    }

    // After the copy's Changed (RefreshItems, :205-221): rows reconciled by
    // id, the selection kept, else the first row shown.
    internal void Refresh()
    {
        JournalSubmission? submission = Submission();
        List<ReviewerResponseItem> all = submission is null ? [] : [.. ReviewerResponseService.GetItems(submission)];
        var wanted = new List<ResponseRow>(all.Count);
        var kept = new HashSet<Guid>();
        foreach (ReviewerResponseItem item in all)
        {
            if (!kept.Add(item.Id) || (_filter.Status is ReviewerResponseStatus status && item.Status != status))
            {
                continue;
            }

            if (!_rows.TryGetValue(item.Id, out ResponseRow? row))
            {
                row = new ResponseRow(item.Id);
                _rows[item.Id] = row;
            }

            row.Show(item);
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(id => !wanted.Any(row => row.Id == id)).ToList())
        {
            _rows.Remove(gone);
        }

        // The selection is kept by id across the sync: a list lets go of a
        // row that moves, and Move Down must leave the comment moved selected.
        Guid? selectedId = _selected?.Id;
        Rows.SyncInto(wanted, int.MaxValue);
        if (Editor is { } open && (_submissionId != open.SubmissionId || (open.ItemId is Guid editing && !kept.Contains(editing))))
        {
            CloseEditor();
        }

        _selected = selectedId is Guid keep && _rows.TryGetValue(keep, out ResponseRow? same) ? same
            : wanted.Count > 0 ? wanted[0]
            : null;

        int total = all.Count;
        int done = all.Count(item => item.Status is ReviewerResponseStatus.Addressed or ReviewerResponseStatus.NotApplicable);
        CountText = submission is null ? string.Empty : ResponseTexts.Count(wanted.Count, total);
        AddressedText = ResponseTexts.Addressed(done, total);
        Hint = submission is null || wanted.Count > 0 ? string.Empty
            : !(submission.Decisions ?? []).Any(decision => decision is not null) ? ResponseTexts.NoDecisionHint
            : total == 0 ? ResponseTexts.NoCommentsHint
            : ResponseTexts.NoneWithStatusHint;
        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasRows));
        RaiseDetails();
        FollowLetter();
        NotifyCommands();
    }

    // A new record, a discard, a save, or a No on leaving: the editor closes.
    internal void Clear()
    {
        CloseEditor();
        Message = string.Empty;
    }

    // The export panel closed by the section, not by its Close: the detail
    // pane leaves this tab, a Save that needs a submission or a decision
    // moves on (its text is unchanged then), or the page is discarded.
    internal void DropExport()
    {
        Export = null;
        _section.NotePendingInput();
    }

    // Typed values of the editor, or an export's text the person changed and
    // did not save to a file.
    internal bool HasPendingInput() => Editor?.HasInput == true || Export?.HasInput == true;

    internal void AddProblems(List<FieldProblem> found)
    {
        if (Export is { HasInput: true })
        {
            found.Add(new FieldProblem(ExportField, ResponseTexts.ExportUnfinished));
        }

        if (Editor is { HasInput: true })
        {
            found.Add(new FieldProblem(EditorField, ResponseTexts.Unfinished));
        }
    }

    // Save (step 3): an editor with nothing typed closes; one with typed
    // values stays and is a problem.
    internal void CloseIfUntouched()
    {
        if (Editor is { HasInput: false })
        {
            CloseEditor();
        }
    }

    // Add Comment... (AddItem, :376-385): only once the submission has a decision.
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        if (!CanAdd() || Submission() is not { } submission)
        {
            return;
        }

        Message = string.Empty;
        Editor = ResponseEditor.ForNew(this, submission);
        NotifyCommands();
        Editor.RequestFocus(Editor.SelectedDecision is null ? ResponseEditorFocus.Decision : ResponseEditorFocus.Round);
    }

    // Edit..., or a double-click on a row (EditItem, :415-424).
    [RelayCommand(CanExecute = nameof(CanUseSelected))]
    private void Edit()
    {
        if (!CanUseSelected() || Submission() is not { } submission || Selected() is not { } item)
        {
            return;
        }

        Message = string.Empty;
        Editor = ResponseEditor.ForEdit(this, submission, item);
        NotifyCommands();
        Editor.RequestFocus(ResponseEditorFocus.Decision);
    }

    // Remove (RemoveItem, :426-434): today's question, No the default; on Yes
    // the comment and its draft leave the working copy, and the first row is
    // selected.
    [RelayCommand(CanExecute = nameof(CanUseSelected))]
    private async Task Remove()
    {
        if (!CanUseSelected() || _submissionId is not Guid submissionId || Selected() is not { } item)
        {
            return;
        }

        Message = string.Empty;
        Guid itemId = item.Id;
        int token = _frame.Copy.Token;
        if (!await _frame.PageInteractions.ConfirmRemoveReviewerCommentAsync(ResponseTexts.RemoveQuestion) || !CanChange)
        {
            return;
        }

        if (Step(token, working => ReviewerResponseService.RemoveItem(working, itemId), submissionId))
        {
            RequestFocus(Rows.Count > 0 ? ResponsesFocus.List : ResponsesFocus.Add);
        }
    }

    // Move Up and Move Down (MoveItem, :436-442): under All statuses only.
    [RelayCommand(CanExecute = nameof(CanMoveUp))]
    private void MoveUp() => Move(-1);

    [RelayCommand(CanExecute = nameof(CanMoveDown))]
    private void MoveDown() => Move(1);

    // Export Markdown... (ExportResponses, :455-464): the core's Markdown of
    // the whole matrix as the working copy holds it, whatever the filter.
    [RelayCommand(CanExecute = nameof(CanExport))]
    private void OpenExport()
    {
        if (!CanExport() || Submission() is not { } submission)
        {
            return;
        }

        string markdown;
        try
        {
            markdown = ReviewerResponseExportService.ExportMarkdown(_frame.Copy.Working, submission);
        }
        catch (Exception ex) when (ex is InvalidDataException or ArgumentException)
        {
            Message = ex.Message;
            return;
        }

        Message = string.Empty;
        Export = new ResponseExport(submission.Id, markdown, () => _frame.Dialogs, CloseExport);
        Export.RequestFocus();
    }

    // The editor's Save Comment: the comment built and checked by the core on
    // a copy of the submission, as today's window did before its OK; then
    // added (with All statuses shown again) or put in place of the one
    // edited, and selected.
    internal Task CommitAsync(ResponseEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return Task.CompletedTask;
        }

        if (Find(_frame.Copy.Working, editor.SubmissionId) is not { } submission ||
            (editor.ItemId is Guid editing && !(submission.ReviewerResponses ?? []).Any(item => item is not null && item.Id == editing)))
        {
            CloseEditor();
            return Task.CompletedTask;
        }

        if (editor.StopsOnTheSuggestion())
        {
            return Task.CompletedTask;
        }

        ReviewerResponseItem draft = editor.Build();
        try
        {
            JournalSubmission probe = ManuscriptCloneService.CloneSubmission(submission);
            _ = editor.ItemId is Guid id ? ReviewerResponseService.UpdateItem(probe, id, draft) : ReviewerResponseService.AddItem(probe, draft);
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            editor.ShowCheck(draft, ex.Message);
            return Task.CompletedTask;
        }

        editor.ClearChecks();
        Guid keptId = editor.ItemId ?? Guid.Empty;
        bool kept = Step(_frame.Copy.Token, working =>
        {
            if (editor.ItemId is Guid id)
            {
                ReviewerResponseService.UpdateItem(working, id, draft);
            }
            else
            {
                keptId = ReviewerResponseService.AddItem(working, draft).Id;
            }
        }, editor.SubmissionId);
        if (!kept)
        {
            return Task.CompletedTask;
        }

        CloseEditor();
        if (editor.IsEdit)
        {
            Select(keptId);
        }
        else
        {
            ShowAdded(keptId);
        }

        return Task.CompletedTask;
    }

    // A comment added: under All statuses, selected, with the keyboard on it;
    // the first of those added from a decision letter too (#422).
    internal void ShowAdded(Guid id)
    {
        if (_filter.Status is not null)
        {
            _filter = ResponseTexts.Filters[0];
            OnPropertyChanged(nameof(SelectedFilter));
            OnPropertyChanged(nameof(IsAllStatuses));
            Refresh();
        }

        Select(id);
    }

    private void Select(Guid id)
    {
        if (_rows.TryGetValue(id, out ResponseRow? row))
        {
            SelectedRow = row;
        }

        RequestFocus(ResponsesFocus.List);
    }

    // The editor's Cancel: nothing is kept; the keyboard goes back.
    internal void Cancel(ResponseEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        CloseEditor();
        RequestFocus(Rows.Count > 0 ? ResponsesFocus.List : ResponsesFocus.Add);
    }

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(WhyNoExport));
        AddCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        MoveUpCommand.NotifyCanExecuteChanged();
        MoveDownCommand.NotifyCanExecuteChanged();
        OpenExportCommand.NotifyCanExecuteChanged();
        NotifyLetter();
        Editor?.NotifyCommands();
    }

    // Off while any editor of the page is open (PageEditors), so that opening
    // one never drops what was typed into another.
    private bool CanOpen() => CanChange && _submissionId is not null && !_frame.Editors.IsAnyOpen;

    private bool CanAdd() => CanOpen() && Submission() is { } submission && (submission.Decisions ?? []).Any(decision => decision is not null);

    private bool CanUseSelected() => CanOpen() && SelectedRow is not null;

    private bool CanMoveUp() => CanUseSelected() && IsAllStatuses && StoredIndex() > 0;

    private bool CanMoveDown() => CanUseSelected() && IsAllStatuses && StoredIndex() is int at && at >= 0 && at < StoredCount() - 1;

    // Export Markdown... changes nothing in the record, so it opens beside
    // another tab's editor too: both stay, and the page waits for both.
    private bool CanExport() => _frame.IsLoaded && _submissionId is not null && Editor is null && Export is null && WhyNoExport.Length == 0;

    private void Move(int offset)
    {
        if (!(offset < 0 ? CanMoveUp() : CanMoveDown()) || _submissionId is not Guid submissionId || SelectedRow is not { } row)
        {
            return;
        }

        Guid itemId = row.Id;
        if (Step(_frame.Copy.Token, working => ReviewerResponseService.MoveItem(working, itemId, offset), submissionId))
        {
            RequestFocus(ResponsesFocus.List);
        }
    }

    // A step of the core on the working copy's submission, through the edit
    // door; the core changes the submission only when the whole matrix
    // stays valid, so a refusal changes nothing and is said in its words.
    private bool Step(int token, Action<JournalSubmission> change, Guid submissionId)
    {
        try
        {
            return _frame.Copy.Edit(token, working =>
            {
                if (Find(working, submissionId) is { } submission)
                {
                    change(submission);
                }
            });
        }
        catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or InvalidDataException)
        {
            Message = ex.Message;
            return false;
        }
    }

    private void CloseExport(ResponseExport export)
    {
        if (!ReferenceEquals(export, Export))
        {
            return;
        }

        DropExport();
        RequestFocus(ResponsesFocus.Export);
    }

    private JournalSubmission? Submission() => _submissionId is Guid id ? Find(_frame.Copy.Working, id) : null;

    private ReviewerResponseItem? Selected() =>
        SelectedRow is { } row && Submission() is { } submission
            ? (submission.ReviewerResponses ?? []).FirstOrDefault(item => item is not null && item.Id == row.Id)
            : null;

    private int? StoredIndex() =>
        SelectedRow is { } row && Submission() is { } submission
            ? (submission.ReviewerResponses ?? []).FindIndex(item => item is not null && item.Id == row.Id)
            : null;

    private int StoredCount() => Submission()?.ReviewerResponses?.Count ?? 0;

    private static JournalSubmission? Find(Manuscript manuscript, Guid submissionId) =>
        (manuscript.Submissions ?? []).FirstOrDefault(item => item is not null && item.Id == submissionId);

    private void RequestFocus(ResponsesFocus part) => FocusRequested?.Invoke(this, part);

    private void CloseEditor()
    {
        if (Editor is null)
        {
            return;
        }

        Editor = null;
        NotifyCommands();
        _section.NotePendingInput();
    }

    private void RaiseDetails() =>
        DetailsText = Selected() is { } item && Submission() is { } submission ? ResponseTexts.Details(submission, item) : string.Empty;

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResponseEditor.HasInput))
        {
            _section.NotePendingInput();
        }
    }

    private void OnExportChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ResponseExport.HasInput))
        {
            _section.NotePendingInput();
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
                FollowLetter();
                NotifyCommands();
                break;

            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
            case nameof(ManuscriptEditorViewModel.IsLibraryBusy):
                NotifyCommands();
                break;

            case nameof(ManuscriptEditorViewModel.Problems):
                Editor?.ShowUnfinished();
                if (_frame.Problems.Any(problem => problem.Field == ExportField))
                {
                    Export?.ShowUnfinished();
                }

                break;
        }
    }

    // Save stopped on the editor's typed values: the section is shown on this
    // tab, and the keyboard goes to the editor's button, its line under it.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && Editor is { } editor)
        {
            _frame.ShowSection(SubmissionsSection.SectionKey);
            _section.ShowResponsesTab();
            editor.RequestFocus(ResponseEditorFocus.Save);
        }
        else if (problem.Field == ExportField && Export is { } export)
        {
            _frame.ShowSection(SubmissionsSection.SectionKey);
            _section.ShowResponsesTab();
            export.RequestFocus();
        }
    }
}
