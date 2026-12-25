using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;

// Where the Correspondence & Files' view puts the keyboard when it asks.
public enum CorrespondenceFocus
{
    // + Add Item.
    Add,

    // The list, on its selected row.
    List,
}

// The selected submission's Correspondence & Files tab (#427, build 12,
// CORRESPONDENCE; target map rows 22 and 88), in place of today's tab
// (SubmissionDetailsForm.vb:1508-2470): today's help line, the list of
// letters, reviews and files (today's rows) beside the selected one's
// details, and today's buttons in today's order: Open File, Open Source,
// Edit and Remove for the selected item, then Link Files..., Copy to
// Library... and + Add Item. + Add Item and Edit open the editor
// (CorrespondenceEditor, AddCorrespondenceForm.vb) in place of the list.
// Files dropped on the list ask today's question: copy into the PaperRoute
// Library, or link where they are.
//
// Every change goes through the frame's working copy (Copy.Edit), so the
// page's Save writes it and Discard drops it. A file is never copied here:
// an item marked for the Library keeps the path of the file chosen until the
// page is saved, and the core's save copies it then
// (ManagedLibraryService.CommitManagedCopiesForSave: to the Library's
// <manuscript>/<submission>/<item>/ folder, under the file's name with eight
// characters added, so no name clashes) and takes the copy back when the
// save fails. So Cancel, Discard and leaving without saving leave no copy
// behind. Remove takes the record out and deletes no file, as today's
// question says; the core's save moves a Library copy to the Library's
// removed folder only with its whole manuscript, after that save went through.
// Rows hold ids; a new record, a discard or a save closes the editor. The
// editor and the section's other editors lock each other: only one is open
// at a time.
//
// While the library is read-only, or a save writes, or library work runs,
// every control that writes is off and says why (the section's WhyNoWrite),
// and refuses when it runs anyway. Open File and Open Source write nothing
// and stay on. Nothing here is the assistant's: reading a letter into a
// decision or into reviewer comments comes with #422.
public sealed partial class CorrespondenceList : ObservableObject
{
    // Save stopped on the editor's typed values, under this name.
    public const string EditorField = "Submissions.Correspondence.Editor";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly SubmissionsSection _section;
    private readonly Dictionary<Guid, CorrespondenceRow> _rows = [];
    private Guid? _submissionId;
    private CorrespondenceRow? _selected;
    private CorrespondenceEditor? _editor;
    private string _message = string.Empty;
    private string _detailsText = string.Empty;

    internal CorrespondenceList(ManuscriptEditorViewModel frame, SubmissionsSection section)
    {
        _frame = frame;
        _section = section;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
    }

    // The view moves the keyboard as asked, once laid out.
    public event EventHandler<CorrespondenceFocus>? FocusRequested;

    // The items, in the stored order, as today's list.
    public SyncedCollection<CorrespondenceRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    // The line over the buttons, and the list's hint when it is empty.
    public string HelpText => HasRows ? CorrespondenceTexts.HelpWithItems : CorrespondenceTexts.HelpEmpty;

    public bool ShowsEmptyHint => !HasRows && _submissionId is not null;

    // The row selected, kept by id; none at first and after Remove, as today.
    public CorrespondenceRow? SelectedRow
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
            RaiseSelection();
        }
    }

    public bool HasSelection => SelectedRow is not null;

    // Open File shows for an item with a file, Open Source for one with a
    // source address, as today's buttons did (UpdateCorrespondenceButtons).
    public bool HasFile => !string.IsNullOrWhiteSpace(Selected()?.LocalFilePath);

    public bool HasSource => !string.IsNullOrWhiteSpace(Selected()?.SourceUrl);

    // The selected item's details, or today's line for none selected.
    public string DetailsText
    {
        get => _detailsText;
        private set => SetProperty(ref _detailsText, value);
    }

    // The editor open in place of the list, if any.
    public CorrespondenceEditor? Editor
    {
        get => _editor;
        private set
        {
            CorrespondenceEditor? old = _editor;
            if (SetProperty(ref _editor, value))
            {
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
                _section.CorrespondenceEditorChanged();
            }
        }
    }

    public bool IsEditing => Editor is not null;

    public bool ShowsList => !IsEditing;

    // What a step said: the files added and skipped, or why a file or a
    // source could not be opened (today's message boxes).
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

    // The editor's button may change the copy now.
    internal bool CanChange => _section.CanChange;

    // The submission shown, as the section's list selects it: another
    // submission closes the editor and selects nothing.
    internal void Show(Guid? submissionId)
    {
        if (_submissionId == submissionId)
        {
            return;
        }

        _submissionId = submissionId;
        CloseEditor();
        _selected = null;
        Message = string.Empty;
        Refresh();
    }

    // After the copy's Changed (RefreshCorrespondenceList, :1819-1856): rows
    // reconciled by id, the selection kept while its item is there.
    internal void Refresh()
    {
        Manuscript working = _frame.Copy.Working;
        JournalSubmission? submission = Submission();
        var wanted = new List<CorrespondenceRow>();
        var kept = new HashSet<Guid>();
        foreach (CorrespondenceItem item in Items(submission))
        {
            if (!kept.Add(item.Id))
            {
                continue;
            }

            if (!_rows.TryGetValue(item.Id, out CorrespondenceRow? row))
            {
                row = new CorrespondenceRow(item.Id);
                _rows[item.Id] = row;
            }

            row.Show(CorrespondenceTexts.Row(working, submission!, item, Exists(item)));
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(id => !kept.Contains(id)).ToList())
        {
            _rows.Remove(gone);
        }

        Guid? selectedId = _selected?.Id;
        Rows.SyncInto(wanted, int.MaxValue);
        if (Editor is { } open && (_submissionId != open.SubmissionId || (open.ItemId is Guid editing && !kept.Contains(editing))))
        {
            CloseEditor();
        }

        _selected = selectedId is Guid keep && _rows.TryGetValue(keep, out CorrespondenceRow? same) ? same : null;
        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(HelpText));
        OnPropertyChanged(nameof(ShowsEmptyHint));
        RaiseSelection();
    }

    // A new record, a discard, a save, or a No on leaving: the editor closes.
    internal void Clear()
    {
        CloseEditor();
        Message = string.Empty;
    }

    internal bool HasPendingInput() => Editor?.HasInput == true;

    internal void AddProblems(List<FieldProblem> found)
    {
        if (Editor is { HasInput: true } editor)
        {
            found.Add(new FieldProblem(EditorField, editor.DateTyped.IsRefused ? editor.DateTyped.Message : editor.Unfinished));
        }
    }

    // Save (step 3): an editor with nothing typed closes; one with typed
    // values stays and is a problem.
    internal void CloseIfUntouched()
    {
        Editor?.DateTyped.Take();
        if (Editor is { HasInput: false })
        {
            CloseEditor();
        }
    }

    // + Add Item (AddCorrespondence, :2305-2324).
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Add()
    {
        if (!CanOpen() || _submissionId is not Guid submissionId)
        {
            return;
        }

        Message = string.Empty;
        Editor = CorrespondenceEditor.ForNew(this, submissionId, CoreClock.Now.Date);
        NotifyCommands();
        Editor.RequestFocus(CorrespondenceEditorFocus.Type);
    }

    // Edit (EditSelectedCorrespondence, :2327-2371).
    [RelayCommand(CanExecute = nameof(CanUseSelected))]
    private void Edit()
    {
        if (!CanUseSelected() || _submissionId is not Guid submissionId || Selected() is not { } item)
        {
            return;
        }

        Message = string.Empty;
        Editor = CorrespondenceEditor.ForEdit(this, submissionId, item);
        NotifyCommands();
        Editor.RequestFocus(CorrespondenceEditorFocus.Type);
    }

    // Remove (RemoveSelectedCorrespondence, :2374-2406): today's question,
    // No the default; on Yes the record leaves the working copy and nothing
    // is selected. No file is deleted.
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
        var question = new WindowQuestion(CorrespondenceTexts.RemoveCaption, CorrespondenceTexts.RemoveQuestion(item.Title), CorrespondenceTexts.RemoveChoices, 1, 1);
        if (await _frame.Dialogs.AskAsync(question) != 0 || !CanChange)
        {
            return;
        }

        bool removed = _frame.Copy.Edit(token, working =>
            Find(working, submissionId)?.Correspondence?.RemoveAll(found => found is not null && found.Id == itemId));
        if (removed)
        {
            RequestFocus(Rows.Count > 0 ? CorrespondenceFocus.List : CorrespondenceFocus.Add);
        }
    }

    // Link Files... (LinkFiles, :2058-2088): the files chosen stay where
    // they are.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task LinkFiles() => ChooseAndAddAsync(CorrespondenceTexts.LinkPickerTitle, managedCopy: false);

    // Copy to Library... (CopyFilesToLibrary, :2090-2120): the files chosen
    // are copied into the PaperRoute Library when the page is saved.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task CopyFiles() => ChooseAndAddAsync(CorrespondenceTexts.CopyPickerTitle, managedCopy: true);

    // Open File (OpenSelectedFile, :2409-2447), through the page's way of
    // opening a file: a file that is not there says so; a program or script
    // is opened only after the person says Yes (FileOpenService, #117).
    [RelayCommand(CanExecute = nameof(CanOpenFile))]
    private async Task OpenFile()
    {
        if (!CanOpenFile() || Selected() is not { } item)
        {
            return;
        }

        string path = item.LocalFilePath;
        if (!File.Exists(path))
        {
            Message = CorrespondenceTexts.FileNotFound(path);
            return;
        }

        if (ProgramFileRule.AsksBeforeOpening(path) && !await _frame.PageInteractions.ConfirmOpenProgramAsync(path))
        {
            Message = string.Empty;
            return;
        }

        Message = await _frame.PageInteractions.OpenVersionFileAsync(path) ? string.Empty : CorrespondenceTexts.FileNotOpened;
    }

    // Open Source (OpenSelectedSource, :2450-2470), through the page's way
    // of opening a link: only a web address opens (#117).
    [RelayCommand(CanExecute = nameof(CanOpenSource))]
    private async Task OpenSource()
    {
        if (!CanOpenSource() || Selected() is not { } item)
        {
            return;
        }

        string address = item.SourceUrl.Trim();
        Message = UrlSafetyService.IsSafeHttpUrl(address) && await _frame.PageInteractions.OpenLinkAsync(new Uri(address, UriKind.Absolute))
            ? string.Empty
            : CorrespondenceTexts.SourceNotOpened;
    }

    // A double-click on a row: today it opened the item's file (:1664); a
    // row with no file, where today's double-click did nothing, opens the
    // editor.
    // True when it did either.
    public bool Activate()
    {
        System.Windows.Input.ICommand command = HasFile ? OpenFileCommand : EditCommand;
        if (!command.CanExecute(null))
        {
            return false;
        }

        command.Execute(null);
        return true;
    }

    // Files dropped on the list (CorrespondenceDragDrop, :2140-2200):
    // today's question, Yes to copy into the PaperRoute Library on save, No
    // to link them where they are, Cancel for nothing; then they join as
    // Link Files... and Copy to Library... add them.
    public async Task DropFilesAsync(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count == 0 || !CanOpen() || _submissionId is not Guid submissionId)
        {
            return;
        }

        int token = _frame.Copy.Token;
        var question = new WindowQuestion(CorrespondenceTexts.DropCaption, CorrespondenceTexts.DropQuestion(paths.Count), CorrespondenceTexts.DropChoices, 0, 2);
        int answer = await _frame.Dialogs.AskAsync(question);
        if (answer is not (0 or 1) || !CanOpen())
        {
            return;
        }

        AddFiles(token, submissionId, paths, managedCopy: answer == 0);
    }

    // The picker Browse... opens in the editor, through the window.
    internal Task<string?> ChooseFileAsync() => _frame.Dialogs.ChooseCorrespondenceFileAsync();

    // The editor's Add Item or Save Changes: the item checked and built as
    // today's window did before its OK, then added at the end of the list
    // or put in place of the one edited, and selected.
    internal void Commit(CorrespondenceEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return;
        }

        if (Find(_frame.Copy.Working, editor.SubmissionId) is not { } submission ||
            (editor.ItemId is Guid editing && !Items(submission).Any(item => item.Id == editing)))
        {
            CloseEditor();
            return;
        }

        if (editor.Build() is not { } built)
        {
            return;
        }

        bool kept = _frame.Copy.Edit(working =>
        {
            if (Find(working, editor.SubmissionId) is not { } target)
            {
                return;
            }

            target.Correspondence ??= [];
            int at = editor.ItemId is Guid id ? target.Correspondence.FindIndex(item => item is not null && item.Id == id) : -1;
            if (at >= 0)
            {
                target.Correspondence[at] = built;
            }
            else if (!editor.IsEdit)
            {
                target.Correspondence.Add(built);
            }
        });
        if (!kept)
        {
            return;
        }

        CloseEditor();
        Select(built.Id);
        RequestFocus(CorrespondenceFocus.List);
    }

    // The editor's Cancel: nothing is kept; the keyboard goes back.
    internal void Cancel(CorrespondenceEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        CloseEditor();
        RequestFocus(HasSelection ? CorrespondenceFocus.List : CorrespondenceFocus.Add);
    }

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        AddCommand.NotifyCanExecuteChanged();
        EditCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        LinkFilesCommand.NotifyCanExecuteChanged();
        CopyFilesCommand.NotifyCanExecuteChanged();
        OpenFileCommand.NotifyCanExecuteChanged();
        OpenSourceCommand.NotifyCanExecuteChanged();
        Editor?.NotifyCommands();
    }

    // Off while any editor of the section is open, the Overview's revision
    // deadline editor, the Reviewer Responses' export panel and a
    // requirement's notes (READINESS) included, so that opening one never
    // drops what was typed into another.
    private bool CanOpen() =>
        CanChange && _submissionId is not null && Editor is null &&
        !_section.IsEditing && !_section.IsEditingDeadline && !_section.Decisions.IsEditing &&
        !_section.Responses.IsEditing && !_section.Responses.IsExporting && !_section.IsOverviewDeadlineEditing && !_section.IsReadinessEditing;

    private bool CanUseSelected() => CanOpen() && SelectedRow is not null;

    // Opening writes nothing: on for a read-only library and while a save
    // or library work runs.
    private bool CanOpenFile() => _frame.IsLoaded && Editor is null && HasFile;

    private bool CanOpenSource() => _frame.IsLoaded && Editor is null && HasSource;

    private async Task ChooseAndAddAsync(string title, bool managedCopy)
    {
        if (!CanOpen() || _submissionId is not Guid submissionId)
        {
            return;
        }

        Message = string.Empty;
        int token = _frame.Copy.Token;
        IReadOnlyList<string> paths = await _frame.Dialogs.ChooseCorrespondenceFilesAsync(title);
        if (paths.Count == 0 || !CanOpen())
        {
            return;
        }

        AddFiles(token, submissionId, paths, managedCopy);
    }

    // A file for each path (AddFiles, :2202-2278): one that is not there, or
    // that an item of this submission already names, is skipped; the others
    // join dated today as Other under the file's name, and the last is
    // selected. Paths are compared as the system compares them
    // (PathComparison): today's comparison ignored case, as Windows does.
    private void AddFiles(int token, Guid submissionId, IReadOnlyList<string> paths, bool managedCopy)
    {
        if (Find(_frame.Copy.Working, submissionId) is not { } submission)
        {
            return;
        }

        var taken = new HashSet<string>(
            Items(submission).Select(item => item.LocalFilePath).Where(path => !string.IsNullOrWhiteSpace(path)),
            StringComparer.FromComparison(PathComparison.Comparison));
        List<CorrespondenceItem> added = [];
        int skipped = 0;
        DateTime today = CoreClock.Now.Date;
        foreach (string path in paths)
        {
            if (string.IsNullOrWhiteSpace(path) || !File.Exists(path) || !taken.Add(path))
            {
                skipped++;
                continue;
            }

            var item = new CorrespondenceItem
            {
                ItemDate = today,
                Type = CorrespondenceType.Other,
                Title = Path.GetFileName(path),
                Notes = string.Empty,
                LocalFilePath = path,
                SourceUrl = string.Empty,
                IsManagedCopy = managedCopy,
            };
            ChronologyProvenanceService.StampCreated(item);
            added.Add(item);
        }

        if (added.Count > 0)
        {
            bool kept = _frame.Copy.Edit(token, working =>
            {
                if (Find(working, submissionId) is { } target)
                {
                    target.Correspondence ??= [];
                    target.Correspondence.AddRange(added);
                }
            });
            if (!kept)
            {
                return;
            }

            Select(added[^1].Id);
            RequestFocus(CorrespondenceFocus.List);
        }

        Message = skipped == 0 ? string.Empty
            : added.Count == 0 ? CorrespondenceTexts.NoFilesAdded
            : CorrespondenceTexts.FilesAdded(added.Count, skipped);
    }

    private void Select(Guid itemId)
    {
        if (_rows.TryGetValue(itemId, out CorrespondenceRow? row))
        {
            _selected = null;
            SelectedRow = row;
        }
    }

    private JournalSubmission? Submission() => _submissionId is Guid id ? Find(_frame.Copy.Working, id) : null;

    private CorrespondenceItem? Selected() =>
        SelectedRow is { } row ? Items(Submission()).FirstOrDefault(item => item.Id == row.Id) : null;

    private static IEnumerable<CorrespondenceItem> Items(JournalSubmission? submission) =>
        (submission?.Correspondence ?? []).Where(item => item is not null);

    private static JournalSubmission? Find(Manuscript manuscript, Guid submissionId) =>
        (manuscript.Submissions ?? []).FirstOrDefault(item => item is not null && item.Id == submissionId);

    // Whether the item's file is there now, as today's row and details asked.
    private static bool Exists(CorrespondenceItem item) =>
        !string.IsNullOrWhiteSpace(item.LocalFilePath) && File.Exists(item.LocalFilePath);

    private void RequestFocus(CorrespondenceFocus part) => FocusRequested?.Invoke(this, part);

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

    private void RaiseSelection()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(HasFile));
        OnPropertyChanged(nameof(HasSource));
        DetailsText = Selected() is { } item && Submission() is { } submission
            ? CorrespondenceTexts.Details(_frame.Copy.Working, submission, item, Exists(item))
            : HasRows ? CorrespondenceTexts.DetailsNoneSelected
            : CorrespondenceTexts.DetailsEmpty;
        NotifyCommands();
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(CorrespondenceEditor.HasInput))
        {
            _section.NotePendingInput();
        }
    }

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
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

    // Save stopped on the editor's typed values: the section is shown on this
    // tab, and the keyboard goes where the editor stopped: its button, or the date box.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field == EditorField && Editor is { } editor)
        {
            _frame.ShowSection(SubmissionsSection.SectionKey);
            _section.ShowCorrespondenceTab();
            editor.FocusWhereItStopped();
        }
    }
}
