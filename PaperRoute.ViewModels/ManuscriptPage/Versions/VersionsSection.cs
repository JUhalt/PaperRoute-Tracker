using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.ManuscriptPage.Versions;

// The Versions section (#426, build 11; target map rows 17 and 61), in place
// of today's Versions tab (ManuscriptVersionHistoryControl.vb, hosted by
// EditManuscriptForm.vb:531-556) and its Add / Edit Manuscript Version
// window: the info line, the version list oldest to newest with the current
// one marked, the details of the selected version, and Add Version, Edit
// Details, Open File, Set Current and Delete Version. Edit Details and Add
// Version open the details pane's edit mode (VersionEditor) in place of the
// window; Delete Version still asks first (a destructive confirmation), and
// the failures today's message boxes showed are the section's message line.
//
// Every change goes through the frame's edit door and the core's version
// service, as today's tab changed the working manuscript. A file marked for
// the PaperRoute Library is copied only by the page's Save, inside the
// repository's save (ManuscriptRepository.Save), which takes the copy back
// when the save fails; nothing here copies or writes a file. Rows hold ids.
//
// While the library is read-only, or a save writes, or library work runs,
// the commands that change the record are off and say why (the frame's
// WhyReadOnly); Open File, which changes nothing, stays.
public sealed partial class VersionsSection : ObservableObject, IManuscriptSection
{
    public const string SectionKey = ManuscriptSectionKeys.Versions;

    // The fields a check names (FieldProblem.Field); the view's controls
    // carry them as "Manuscript." + field.
    public const string LabelField = "Versions.Label";

    public const string DateField = "Versions.Date";

    public const string FileField = "Versions.File";

    public const string StorageField = "Versions.Storage";

    // A change the core refused, from an editor the page's Save applied.
    public const string EditorField = "Versions.Editor";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly Dictionary<Guid, VersionRow> _rows = [];
    private Guid? _selectedId;
    private bool _refreshing;
    private bool _pendingSaid;
    private bool _unkeptSaid;

    public VersionsSection(ManuscriptEditorViewModel frame)
    {
        ArgumentNullException.ThrowIfNull(frame);
        _frame = frame;
        frame.PropertyChanged += OnFrameChanged;
        frame.ProblemFocusRequested += OnProblemFocusRequested;
        frame.Editors.Join(this, nameof(Editor), () => IsEditing, PageEditors.FinishOrCancel(Title));
        frame.Editors.Changed += (_, _) => NotifyCommands();
    }

    public event EventHandler? PendingChanged;

    // The view moves the keyboard to the control with this automation id.
    public event EventHandler<string>? FocusRequested;

    public string Key => SectionKey;

    public string Title => SectionKey;

    public string CardTitle => VersionTexts.CardTitle;

    public SyncedCollection<VersionRow> Rows { get; } = [];

    [ObservableProperty]
    private VersionRow? _selectedRow;

    // The edit mode open, if any: Add Version's or Edit Details'.
    public VersionEditor? Editor { get; private set; }

    public bool IsEditing => Editor is not null;

    public bool IsShowingDetails => Editor is null;

    public bool HasVersions => Rows.Count > 0;

    public bool IsEmpty => Rows.Count == 0;

    public string InfoText => VersionTexts.Info(Rows.Count);

    public string DetailsText => Details();

    // A failure of the last command, or empty.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = string.Empty;

    public bool HasMessage => Message.Length > 0;

    public bool IsReadOnly => _frame.IsReadOnly;

    // What a control that writes says while it is off on a library that
    // cannot be saved: the frame's line.
    public string ReadOnlyLine => _frame.IsLoaded && IsReadOnly ? _frame.WhyReadOnly : string.Empty;

    public bool HasReadOnlyLine => ReadOnlyLine.Length > 0;

    // Why Add Version, Edit Details, Set Current and Delete Version are off
    // now: the library cannot be written, or an editor of the page is open
    // (PageEditors).
    public string WhyOff =>
        HasReadOnlyLine ? ReadOnlyLine
        : _frame.IsLoaded && _frame.IsInputBlocked ? LibrarySaveReport.SavingText
        : _frame.Editors.WhyWaits;

    // Why Submission Packets... is off: the edit mode is open.
    public string PacketsHint => IsEditing ? _frame.Editors.WhyWaits : string.Empty;

    // A command may change the copy now.
    internal bool CanChange => _frame.IsLoaded && !_frame.IsReadOnly && !_frame.IsInputBlocked;

    private ManuscriptVersion? Selected => _selectedId is Guid id ? Find(_frame.Copy.Working, id) : null;

    public void Attach(WorkingCopy copy)
    {
        // The selection stays across a save; another record has none of its ids.
        CloseEditor();
        Message = string.Empty;
        Refresh();
    }

    // The rows by id, oldest to newest; the selection kept, else the
    // current version, else the newest (RefreshVersions).
    public void Refresh()
    {
        Manuscript working = _frame.Copy.Working;
        List<ManuscriptVersion> versions = Chronological(working);
        var wanted = new List<VersionRow>(versions.Count);
        foreach (ManuscriptVersion version in versions)
        {
            if (!_rows.TryGetValue(version.Id, out VersionRow? row))
            {
                row = new VersionRow(version.Id);
                _rows[version.Id] = row;
            }

            row.Show(ListText(working, version));
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(id => !versions.Any(version => version.Id == id)).ToList())
        {
            _rows.Remove(gone);
        }

        _refreshing = true;
        try
        {
            Rows.SyncInto(wanted, int.MaxValue);
            Guid? keep = _selectedId is Guid id && _rows.ContainsKey(id) ? id
                : working.CurrentVersionId is Guid current && _rows.ContainsKey(current) ? current
                : wanted.Count > 0 ? wanted[^1].Id
                : null;
            _selectedId = keep;
            SelectedRow = keep is Guid shown ? _rows[shown] : null;
        }
        finally
        {
            _refreshing = false;
        }

        OnPropertyChanged(nameof(InfoText));
        OnPropertyChanged(nameof(HasVersions));
        OnPropertyChanged(nameof(IsEmpty));
        OnPropertyChanged(nameof(DetailsText));
        NotifyCommands();
    }

    // An edit mode with something changed in it.
    public bool HasPendingInput() => Editor is { HasChanges: true };

    // One Save stops at; a complete one is applied by it (ApplyPending).
    public bool HasUnkeptInput() => Editor is { StopsSave: true };

    // Save (step 3): an edit mode whose values pass today's checks is applied
    // as Add Version or Save Changes would apply it, and closes; one with
    // nothing changed closes; one that fails a check stays open and is a
    // problem (Problems). For a draft, complete values join the draft and
    // nothing on the page changes.
    public void ApplyPending(Manuscript target, PendingUse use)
    {
        ArgumentNullException.ThrowIfNull(target);
        if (Editor is not { } editor)
        {
            return;
        }

        if (use == PendingUse.Draft)
        {
            if (editor.HasChanges && editor.Check(fix: false, forDraft: true) is null)
            {
                Apply(target, editor, out _);
            }

            return;
        }

        editor.DateTyped.Take();
        if (!editor.HasChanges)
        {
            CloseEditor();
            return;
        }

        if (editor.Check(fix: true) is not null)
        {
            return;
        }

        if (Apply(target, editor, out Guid? id) is { } failure)
        {
            Message = failure;
            return;
        }

        _selectedId = id;
        CloseEditor();
    }

    public void ClearPending()
    {
        CloseEditor();
        Refresh();
    }

    // A Route waypoint's version selected (ApplyPendingRouteNavigation's
    // SelectVersionById); an open edit mode stays as it is.
    public bool TryShow(ManuscriptRouteWaypoint waypoint)
    {
        ArgumentNullException.ThrowIfNull(waypoint);
        if (waypoint.VersionId is not Guid id || !_rows.TryGetValue(id, out VersionRow? row))
        {
            return false;
        }

        SelectedRow = row;
        return true;
    }

    public IReadOnlyList<FieldProblem> Problems()
    {
        if (Editor is not { HasChanges: true } editor)
        {
            return [];
        }

        FieldProblem? problem = editor.Check(fix: false) ?? (HasMessage ? new FieldProblem(EditorField, Message) : null);
        editor.ShowProblem(problem);
        return problem is null ? [] : [problem];
    }

    // Add Version: an empty edit mode, dated today, metadata only, made
    // current (LoadVersion with no version).
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void AddVersion()
    {
        if (!CanAdd())
        {
            return;
        }

        Message = string.Empty;
        OpenEditor(new VersionEditor(this, _frame.Copy.Working, existing: null, isCurrent: false, isLibrarySnapshot: false, ManuscriptPipeline.CoreClock.Now));
    }

    // Edit Details (and a double-click on a row): the selected version's
    // values in the edit mode.
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private void EditDetails()
    {
        if (!CanEditSelected() || Selected is not { } version)
        {
            return;
        }

        Message = string.Empty;
        Manuscript working = _frame.Copy.Working;
        OpenEditor(new VersionEditor(this, working, version, IsCurrent(working, version), IsLibrarySnapshot(working, version), ManuscriptPipeline.CoreClock.Now));
    }

    // Open File: the file in the system's own program, through the page.
    // A file that is not there says so, and the record stays. A program or
    // script is opened only after the person says Yes (FileOpenService,
    // #117): a restored backup can put any path behind the button.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private async Task OpenFileAsync()
    {
        if (!CanOpen() || Selected is not { } version)
        {
            return;
        }

        string path = version.LocalFilePath;
        if (!File.Exists(path))
        {
            Message = VersionTexts.FileNotFound + Environment.NewLine + Environment.NewLine + path + Environment.NewLine + Environment.NewLine + VersionTexts.RecordPreserved;
            return;
        }

        if (ProgramFileRule.AsksBeforeOpening(path) && !await _frame.PageInteractions.ConfirmOpenProgramAsync(path))
        {
            Message = string.Empty;
            return;
        }

        Message = await _frame.PageInteractions.OpenVersionFileAsync(path) ? string.Empty : VersionTexts.CouldNotOpen;
    }

    [RelayCommand(CanExecute = nameof(CanSetSelectedCurrent))]
    private void SetCurrent()
    {
        if (!CanSetSelectedCurrent() || _selectedId is not Guid id)
        {
            return;
        }

        string failure = string.Empty;
        if (_frame.Copy.Edit(working =>
        {
            try
            {
                ManuscriptVersionService.SetCurrentVersion(working, id);
            }
            catch (ArgumentException refused)
            {
                failure = refused.Message;
            }
        }))
        {
            Message = failure;
            BackToTheList(failure);
        }
    }

    // Set Current goes off with what it did, and Delete Version with the last
    // version: the keyboard goes to the version selected now, or to Add Version
    // when none is left. After a refusal it stays on the button.
    private void BackToTheList(string failure)
    {
        if (failure.Length == 0)
        {
            FocusRequested?.Invoke(this, HasVersions ? "Manuscript.Versions.List" : "Manuscript.Versions.Add");
        }
    }

    // Delete Version, after the question (Yes, No; No by default). A version
    // a Submission Packet uses stays, and the core's words say why.
    [RelayCommand(CanExecute = nameof(CanEditSelected))]
    private async Task DeleteVersionAsync()
    {
        if (!CanEditSelected() || Selected is not { } version)
        {
            return;
        }

        Guid id = version.Id;
        int token = _frame.Copy.Token;
        string question = DeleteQuestion(_frame.Copy.Working, version);
        if (!await _frame.PageInteractions.ConfirmDeleteVersionAsync(question) || !CanChange)
        {
            return;
        }

        string failure = string.Empty;
        if (_frame.Copy.Edit(token, working =>
        {
            try
            {
                ManuscriptVersionService.DeleteVersion(working, id);
            }
            catch (Exception refused) when (refused is InvalidOperationException or ArgumentException)
            {
                failure = VersionTexts.Failure(VersionTexts.NotDeleted, refused.Message);
            }
        }))
        {
            Message = failure;
            BackToTheList(failure);
        }
    }

    // The question Delete Version asks (DeleteSelectedVersion).
    public static string DeleteQuestion(Manuscript manuscript, ManuscriptVersion version)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(version);
        string blank = Environment.NewLine + Environment.NewLine;
        string text = "Delete the version '" + VersionTexts.LabelOf(version) + "' from this manuscript's Version History?" + blank +
            (IsLibrarySnapshot(manuscript, version) ? "Its snapshot " + VersionTexts.MovesToRemovedOnSave
            : !string.IsNullOrWhiteSpace(version.LocalFilePath) ? VersionTexts.LinkedNotDeleted
            : VersionTexts.MetadataRecordRemoved) +
            blank + VersionTexts.DiscardLeavesLibrary;
        return IsCurrent(manuscript, version) ? text + blank + VersionTexts.CurrentWillMove : text;
    }

    // A version whose file is a PaperRoute Library snapshot: marked for the
    // Library, in the folder a save copies it to (the managed root's
    // <manuscript>/versions/<version>/). Today's tab asked whether the path
    // was under the managed root (IsManagedPath); a page has no managed root,
    // so it asks for the folder the copy goes to, which a file waiting for
    // its copy is never in.
    public static bool IsLibrarySnapshot(Manuscript manuscript, ManuscriptVersion version)
    {
        ArgumentNullException.ThrowIfNull(manuscript);
        ArgumentNullException.ThrowIfNull(version);
        if (!version.IsManagedCopy || string.IsNullOrWhiteSpace(version.LocalFilePath))
        {
            return false;
        }

        string? folder = Path.GetDirectoryName(version.LocalFilePath.Trim());
        if (string.IsNullOrEmpty(folder))
        {
            return false;
        }

        string[] parts = folder.Split([Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar], StringSplitOptions.RemoveEmptyEntries);
        return parts.Length >= 3
            && string.Equals(parts[^1], version.Id.ToString("N"), StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[^2], "versions", StringComparison.OrdinalIgnoreCase)
            && string.Equals(parts[^3], manuscript.Id.ToString("N"), StringComparison.OrdinalIgnoreCase);
    }

    // The picker Browse... opens, through the page.
    internal Task<string?> ChooseFileAsync() => _frame.PageInteractions.ChooseVersionFileAsync();

    // Add Version or Save Changes in the edit mode: the checks, then the
    // values through the edit door; the edit mode closes and the version is
    // selected. A change the core refuses keeps the edit mode open, and the
    // message line gives the core's words.
    internal void Finish(VersionEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return;
        }

        editor.DateTyped.Take();
        if (editor.Check(fix: true) is { } problem)
        {
            editor.ShowProblem(problem);
            FocusRequested?.Invoke(this, "Manuscript." + problem.Field);
            return;
        }

        editor.ShowProblem(null);
        string? failure = null;
        Guid? id = null;
        if (!_frame.Copy.Edit(working => failure = Apply(working, editor, out id)))
        {
            return;
        }

        if (failure is not null)
        {
            Message = failure;
            return;
        }

        Message = string.Empty;
        _selectedId = id;
        CloseEditor();
        Refresh();
        FocusRequested?.Invoke(this, "Manuscript.Versions.List");
    }

    // Cancel: the edit mode closes and nothing changes.
    internal void CancelEditor(VersionEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        bool adding = editor.IsNew;
        CloseEditor();
        FocusRequested?.Invoke(this, adding ? "Manuscript.Versions.Add" : "Manuscript.Versions.List");
    }

    internal void NoteEditorChanged()
    {
        bool now = HasPendingInput();
        bool unkept = HasUnkeptInput();
        if (now != _pendingSaid || unkept != _unkeptSaid)
        {
            _pendingSaid = now;
            _unkeptSaid = unkept;
            PendingChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    // The editor's values into a manuscript, as today's tab gave them to the
    // core (CreateVersion; UpdateVersion, then SetCurrentVersion when asked).
    // Returns the failure line, or null.
    private static string? Apply(Manuscript target, VersionEditor editor, out Guid? id)
    {
        id = editor.VersionId;
        try
        {
            if (editor.VersionId is not Guid existing)
            {
                ManuscriptVersion made = ManuscriptVersionService.CreateVersion(
                    target, editor.LabelValue, editor.NotesValue, editor.FilePathValue, editor.IsManagedCopyValue,
                    editor.SubmissionIdValue, editor.DecisionIdValue, editor.RevisionRoundValue, editor.MakeCurrentValue, editor.VersionDateValue);
                id = made.Id;
                return null;
            }

            ManuscriptVersionService.UpdateVersion(
                target, existing, editor.LabelValue, editor.NotesValue, editor.VersionDateValue, editor.FilePathValue, editor.IsManagedCopyValue,
                editor.SubmissionIdValue, editor.DecisionIdValue, editor.RevisionRoundValue);
            if (editor.MakeCurrentValue)
            {
                ManuscriptVersionService.SetCurrentVersion(target, existing);
            }

            return null;
        }
        catch (Exception refused) when (refused is InvalidOperationException or ArgumentException)
        {
            return VersionTexts.Failure(editor.IsNew ? VersionTexts.NotAdded : VersionTexts.NotUpdated, refused.Message);
        }
    }

    private void OpenEditor(VersionEditor editor)
    {
        Editor = editor;
        RaiseEditor();
        FocusRequested?.Invoke(this, "Manuscript." + LabelField);
    }

    private void CloseEditor()
    {
        if (Editor is null)
        {
            return;
        }

        Editor = null;
        RaiseEditor();
    }

    private void RaiseEditor()
    {
        OnPropertyChanged(nameof(Editor));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsShowingDetails));
        NoteEditorChanged();
        NotifyCommands();
    }

    private bool CanAdd() => CanChange && !_frame.Editors.IsAnyOpen;

    private bool CanEditSelected() => CanAdd() && Selected is not null;

    private bool CanSetSelectedCurrent() => CanEditSelected() && Selected is { } version && !IsCurrent(_frame.Copy.Working, version);

    private bool CanOpen() => _frame.IsLoaded && Selected is { } version && !string.IsNullOrWhiteSpace(version.LocalFilePath);

    private void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(PacketsHint));
        ShowPacketsCommand.NotifyCanExecuteChanged();
        AddVersionCommand.NotifyCanExecuteChanged();
        EditDetailsCommand.NotifyCanExecuteChanged();
        OpenFileCommand.NotifyCanExecuteChanged();
        SetCurrentCommand.NotifyCanExecuteChanged();
        DeleteVersionCommand.NotifyCanExecuteChanged();
        Editor?.NotifyCommands();
    }

    partial void OnSelectedRowChanged(VersionRow? value)
    {
        if (_refreshing)
        {
            return;
        }

        _selectedId = value?.Id;
        OnPropertyChanged(nameof(DetailsText));
        NotifyCommands();
    }

    // The details of the selected version (RefreshVersionDetails).
    private string Details()
    {
        Manuscript working = _frame.Copy.Working;
        if (Selected is not { } version)
        {
            return Rows.Count == 0 ? string.Empty : VersionTexts.SelectAVersion;
        }

        List<string> lines =
        [
            "Version date: " + VersionTexts.LongDate(version.CreatedDate),
            "Current: " + (IsCurrent(working, version) ? "Yes" : "No"),
        ];
        FileLines(lines, working, version);
        WorkflowLines(lines, working, version);
        lines.Add("Recorded in PaperRoute: " + VersionTexts.AuditTime(version.RecordedAtUtc, VersionTexts.NoRecordedTime));
        lines.Add("Last edited: " + VersionTexts.AuditTime(version.LastModifiedAtUtc, VersionTexts.NoLaterEdit));
        lines.Add(string.Empty);
        lines.Add("Notes:");
        lines.Add(string.IsNullOrWhiteSpace(version.Notes) ? "No notes were recorded." : version.Notes);
        return string.Join(Environment.NewLine, lines);
    }

    private static void FileLines(List<string> lines, Manuscript working, ManuscriptVersion version)
    {
        if (string.IsNullOrWhiteSpace(version.LocalFilePath))
        {
            lines.Add("Storage: Metadata only");
            lines.Add("File: No file attached");
            return;
        }

        string label;
        if (!version.IsManagedCopy)
        {
            lines.Add("Storage: Linked to original file");
            label = "Linked file: ";
        }
        else if (IsLibrarySnapshot(working, version))
        {
            lines.Add("Storage: PaperRoute Library immutable snapshot");
            label = "Managed snapshot: ";
        }
        else
        {
            lines.Add("Storage: Will copy into the PaperRoute Library when you save this manuscript");
            label = "Source selected for snapshot: ";
        }

        lines.Add(label + version.LocalFilePath + (File.Exists(version.LocalFilePath) ? string.Empty : "   [FILE NOT FOUND]"));
    }

    private static void WorkflowLines(List<string> lines, Manuscript working, ManuscriptVersion version)
    {
        if (version.SubmissionId is Guid submissionId)
        {
            JournalSubmission? submission = (working.Submissions ?? []).FirstOrDefault(item => item?.Id == submissionId);
            lines.Add("Submission link on version: " + (submission is null
                ? "Historical link is unresolved"
                : VersionTexts.ShortDate(submission.SubmittedDate) + " — " + VersionTexts.JournalOf(submission)));
        }
        else
        {
            lines.Add("Submission link on version: None");
        }

        if (working.SubmissionPackets is { } all)
        {
            List<SubmissionPacket> packets = [.. all.Where(packet => packet is not null && packet.ManuscriptVersionId == version.Id)];
            lines.Add("Submission packets: " + packets.Count.ToString(System.Globalization.CultureInfo.CurrentCulture) + " (" +
                packets.Count(packet => packet.SubmissionId.HasValue).ToString(System.Globalization.CultureInfo.CurrentCulture) + " linked to recorded submissions)");
            if (packets.Count > 0)
            {
                lines.Add("Use Submission Packets to view each preparation or submission association.");
            }
        }

        if (version.DecisionId is Guid decisionId)
        {
            EditorialDecisionEvent? decision = (working.Submissions ?? [])
                .Where(submission => submission?.Decisions is not null)
                .SelectMany(submission => submission.Decisions)
                .FirstOrDefault(item => item?.Id == decisionId);
            lines.Add("Decision: " + (decision is null
                ? "Historical link is unresolved"
                : VersionTexts.ShortDate(decision.DecisionDate) + " — " + VersionTexts.Decision(decision.Decision)));
        }
        else
        {
            lines.Add("Decision: None");
        }

        lines.Add("Revision round: " + (version.RevisionRoundNumber is int round ? round.ToString(System.Globalization.CultureInfo.CurrentCulture) : "Not specified"));
    }

    // A row's line (FormatVersionListItem).
    private static string ListText(Manuscript working, ManuscriptVersion version) =>
        VersionTexts.ShortDate(version.CreatedDate) + " — " + VersionTexts.LabelOf(version) +
        (IsCurrent(working, version) ? VersionTexts.CurrentMark : string.Empty) +
        (string.IsNullOrWhiteSpace(version.LocalFilePath) ? VersionTexts.MetadataOnlyMark
        : !version.IsManagedCopy ? VersionTexts.LinkedMark
        : IsLibrarySnapshot(working, version) ? VersionTexts.InLibraryMark
        : VersionTexts.PendingCopyMark);

    private static bool IsCurrent(Manuscript manuscript, ManuscriptVersion version) => manuscript.CurrentVersionId == version.Id;

    private static List<ManuscriptVersion> Chronological(Manuscript manuscript) =>
        manuscript.Versions is null ? [] : ManuscriptVersionService.GetChronologicalVersions(manuscript);

    private static ManuscriptVersion? Find(Manuscript manuscript, Guid id) => manuscript.Versions?.FirstOrDefault(version => version?.Id == id);

    private void OnFrameChanged(object? sender, PropertyChangedEventArgs e)
    {
        switch (e.PropertyName)
        {
            case nameof(ManuscriptEditorViewModel.IsLoaded):
            case nameof(ManuscriptEditorViewModel.IsInputBlocked):
            case nameof(ManuscriptEditorViewModel.IsSaving):
                OnPropertyChanged(nameof(IsReadOnly));
                OnPropertyChanged(nameof(ReadOnlyLine));
                OnPropertyChanged(nameof(HasReadOnlyLine));
                NotifyCommands();
                break;
        }
    }

    // Save stopped on the edit mode: this section is shown, so the view can
    // put the keyboard on the field.
    private void OnProblemFocusRequested(object? sender, FieldProblem problem)
    {
        if (problem.Field.StartsWith("Versions.", StringComparison.Ordinal))
        {
            _frame.ShowSection(SectionKey);
            if (problem.Field == DateField)
            {
                Editor?.DateTyped.RequestFocus();
            }
        }
    }
}
