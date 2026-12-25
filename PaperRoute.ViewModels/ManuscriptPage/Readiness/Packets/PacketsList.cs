using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.ManuscriptPage.Submissions;
using PaperRoute.ViewModels.ManuscriptPage.Versions;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// Where the packets' view puts the keyboard when the list asks.
public enum PacketsFocus
{
    // New Packet...
    NewPacket,

    // The packet list, on its selected row.
    List,

    // Delete, after its question was answered No.
    Delete,

    // Add File...
    AddFile,

    // The file list, on its selected row.
    Files,

    // Remove, after its question was answered No.
    Remove,

    // Stop, while a check or a recording runs.
    Stop,

    // Check Files, after a check.
    Check,

    // Record Fingerprint, after a recording.
    Record,

    // Export Packet..., after its panel closed.
    Export,
}

// The packets half of the Readiness & Packets section (#428, build 13,
// PACKETS; target map rows 81 to 83), in place of 1.0.x's Submission Packet
// Vault (SubmissionPacketVaultForm.vb and SubmissionPacketVaultForm.Workflow.vb):
// the packets, the last made first, with the selected one's details; New
// Packet..., Edit and Delete; and the selected packet's files (PacketsList.Files.cs).
// New Packet... and Edit open the packet's editor (PacketEditor) in place of
// the lists, where 1.0.x opened a window.
//
// A scope (PacketScope) shows only the packets of a version, a readiness
// profile or a submission, as the ways into the vault did, says so, and
// offers Show all packets; a new packet starts with what the scope names,
// and one kept outside the scope shows all. The vault's "Save & Go To..." is
// a row of buttons: the exact version, the readiness profile, the actual
// submission, and Record Submission... for a packet that has none, whose
// record joins the packet through the core (SubmissionPacketWorkflowService);
// Manuscript Overview, which it also held, is the page's own tab.
//
// The vault's Save & Close is gone: every change goes through the frame's
// working copy (Copy.Edit) and waits for the page's Save; Discard drops it. A
// file marked for the PaperRoute Library keeps the path chosen until then:
// the core's save copies it, takes the copy back when the save fails, and
// moves a removed one to the Library's dated removed folder only after a
// save that went through (ManagedLibraryService, ManagedPacketDeletionService).
// So nothing here copies, moves or deletes a file. A packet, or a file, is
// taken out of the record as SubmissionPacketService.RemovePacket and
// RemoveFile take it, which ask for a ManagedLibraryService they never use
// and which this page has none of.
//
// While the library cannot be saved, or a save writes, or library work runs,
// every command that changes the record is off and says why (WhyNoWrite).
// Opening a file, the scope and the ways to other sections stay. One inline
// editor of the page is open at a time (PageEditors), and the export panel
// and the reading of a packet's files count as one.
//
// Check Files, Record Fingerprint and Stop are in PacketsList.Integrity.cs
// and Export Packet... in PacketsList.Export.cs (PACKETCHECK, target map rows
// 81 and 84). Not here: Draft Cover Letter... (the assistant's, #422).
public sealed partial class PacketsList : ObservableObject
{
    // Save stopped on an editor's typed values, under these names.
    public const string EditorField = "Readiness.Packets.Editor";

    public const string FileEditorField = "Readiness.Packets.FileEditor";

    private readonly ManuscriptEditorViewModel _frame;
    private readonly ReadinessSection _section;
    private readonly Dictionary<Guid, PacketRow> _rows = [];
    private Guid? _manuscriptId;
    private PacketScope? _scope;
    private bool _showsAll;
    private Guid? _packetId;
    private PacketRow? _selected;
    private PacketEditor? _editor;
    private PacketsFocus? _focusWanted;
    private string _message = string.Empty;
    private bool _refreshing;

    internal PacketsList(ManuscriptEditorViewModel frame, ReadinessSection section)
    {
        _frame = frame;
        _section = section;
        string tab = section.Title;
        frame.Editors.Join(this, nameof(Editor), () => IsEditingPacket, PageEditors.FinishOrCancel(tab));
        frame.Editors.Join(this, nameof(FileEditor), () => IsEditingFile, PageEditors.FinishOrCancel(tab));
        frame.Editors.Join(this, nameof(Export), () => IsExporting, PageEditors.FinishOrCancelExport(tab));
        frame.Editors.Join(this, nameof(IsWorking), () => IsWorking, PacketTexts.WorkWaits);
    }

    // Typed values of an editor began or ended, or an editor opened or closed.
    internal event EventHandler? EditorChanged;

    // The list asks for the keyboard; the view takes it once shown.
    public event EventHandler? FocusRequested;

    // The packets shown, the last made first (RefreshPackets).
    public SyncedCollection<PacketRow> Rows { get; } = [];

    public bool HasRows => Rows.Count > 0;

    // The line in the list's place while it is empty.
    public string EmptyText => HasRows ? string.Empty : IsScoped ? PacketTexts.NoneInScope : PacketTexts.NoPackets;

    // The packet selected, kept by id; else the first, as 1.0.x's list.
    public PacketRow? SelectedRow
    {
        get => _selected;
        set
        {
            if (_refreshing || value is null || ReferenceEquals(_selected, value) || IsEditing)
            {
                // The list never shows no packet while it has one, and keeps
                // its packet while an editor is open.
                OnPropertyChanged();
                return;
            }

            _selected = value;
            _packetId = value.Id;
            Say();
            OnPropertyChanged();
            RefreshFiles();
            RaiseSelection();
        }
    }

    public bool HasSelection => SelectedRow is not null;

    // The selected packet's details, or nothing for none.
    public string DetailsText => Selected() is { } packet ? PacketTexts.PacketDetails(_frame.Copy.Working, packet) : string.Empty;

    // The line that says which packets the list shows, for a list opened
    // from a version, a profile or a submission; else nothing.
    public string ScopeText => _scope is null ? string.Empty : _showsAll ? PacketTexts.ShowingAll : PacketTexts.Showing(_scope);

    public bool HasScopeText => _scope is not null;

    // Only some of the manuscript's packets are shown.
    public bool IsScoped => _scope is not null && !_showsAll;

    // The packet editor open in place of the lists, if any.
    public PacketEditor? Editor
    {
        get => _editor;
        private set
        {
            PacketEditor? old = _editor;
            if (SetProperty(ref _editor, value))
            {
                Follow(old, value);
                RaiseEditors();
            }
        }
    }

    public bool IsEditingPacket => Editor is not null;

    public bool ShowsLists => !IsEditingPacket;

    // One of the two editors or the export panel is open, or files are being
    // read: nothing else of the page's opens meanwhile.
    public bool IsEditing => IsEditingPacket || IsEditingFile || IsExporting || IsWorking;

    // The lists are not changed meanwhile, as 1.0.x's windows were modal and
    // its lists off while files were read.
    public bool IsListEnabled => !IsEditing;

    // What a step on a packet said: 1.0.x's message boxes. A step on a file
    // says it beside the files (FileMessage); one line shows at a time.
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

    // Why a button that opens an editor or changes the packets is off now.
    public string WhyOff => _section.WhyOff;

    // Why Show all packets and the ways to other sections are off: an editor
    // here is open, or files are being read.
    public string GoHint => IsEditing ? _frame.Editors.WhyWaits : string.Empty;

    // Why Go to: Readiness is off: the same, or a requirement's notes are
    // open in this section, whose profile stays the one shown meanwhile.
    public string GoToReadinessHint => _section.ViewHint;

    // An editor's button may change the copy now.
    internal bool CanChange => _section.CanChange;

    // The section is the one the page shows: only then are the files looked
    // at on the disk, as the vault looked at them only while it was open.
    private bool IsShown => ReferenceEquals(_frame.SelectedSection, _section);

    // The keyboard asked for, if the view has not taken it yet.
    public PacketsFocus? TakeFocusWanted()
    {
        PacketsFocus? wanted = _focusWanted;
        _focusWanted = null;
        return wanted;
    }

    // Another record starts with no scope; the same one, saved or
    // discarded, keeps it and its selections. The editors close.
    internal void Attach()
    {
        CloseEditors();
        Say();
        Guid id = _frame.Copy.Working.Id;
        if (_manuscriptId != id)
        {
            _manuscriptId = id;
            _scope = null;
            _showsAll = false;
            _packetId = null;
            _selected = null;
            _fileId = null;
        }

        Refresh();
    }

    // The packets of a version, a profile or a submission, or all of them.
    // While an editor is open its list stays as it is.
    internal void Show(PacketScope? scope)
    {
        if (IsEditing)
        {
            return;
        }

        _scope = scope;
        _showsAll = false;
        Say();
        Refresh();
        RequestFocus(HasRows ? PacketsFocus.List : PacketsFocus.NewPacket);
    }

    // After the copy's Changed: the rows by id, the selection kept, else the
    // first.
    internal void Refresh()
    {
        Manuscript working = _frame.Copy.Working;
        KeepScope(working);
        List<SubmissionPacket> packets = [.. Packets(working).Where(packet => !IsScoped || _scope!.Matches(packet)).OrderByDescending(packet => packet.CreatedAtUtc)];
        var wanted = new List<PacketRow>(packets.Count);
        var kept = new HashSet<Guid>();
        foreach (SubmissionPacket packet in packets)
        {
            if (!kept.Add(packet.Id))
            {
                continue;
            }

            if (!_rows.TryGetValue(packet.Id, out PacketRow? row))
            {
                row = new PacketRow(packet.Id);
                _rows[packet.Id] = row;
            }

            row.Show(PacketTexts.PacketRow(packet));
            wanted.Add(row);
        }

        foreach (Guid gone in _rows.Keys.Where(id => !kept.Contains(id)).ToList())
        {
            _rows.Remove(gone);
        }

        _refreshing = true;
        try
        {
            Rows.SyncInto(wanted, int.MaxValue);
        }
        finally
        {
            _refreshing = false;
        }

        _packetId = _packetId is Guid id && _rows.ContainsKey(id) ? id : wanted.Count > 0 ? wanted[0].Id : null;
        _selected = _packetId is Guid shown ? _rows[shown] : null;
        CloseEditorsOfTheGone(working);
        OnPropertyChanged(nameof(SelectedRow));
        OnPropertyChanged(nameof(HasRows));
        OnPropertyChanged(nameof(EmptyText));
        OnPropertyChanged(nameof(ScopeText));
        OnPropertyChanged(nameof(HasScopeText));
        OnPropertyChanged(nameof(IsScoped));
        RefreshFiles();
        RaiseSelection();
    }

    // The section was shown: the files are looked at again.
    internal void Shown() => RefreshFiles();

    internal bool HasPendingInput() => Editor?.HasInput == true || FileEditor?.HasInput == true;

    // Save (step 3): an editor with nothing typed closes; one with typed
    // values stays and is a problem. The export panel stays until a save has
    // written the record (Attach), whose files' places may be new.
    internal void CloseIfUntouched()
    {
        if (!HasPendingInput())
        {
            CloseRecordEditors();
        }
    }

    internal void AddProblems(List<FieldProblem> found)
    {
        if (Editor is { HasInput: true } packet)
        {
            found.Add(new FieldProblem(EditorField, packet.Unfinished));
        }

        if (FileEditor is { HasInput: true } file)
        {
            found.Add(new FieldProblem(FileEditorField, file.Unfinished));
        }

        if (IsWorking)
        {
            found.Add(new FieldProblem(WorkField, IsExporting ? PacketExportTexts.Unfinished : PacketTexts.WorkUnfinished));
        }
    }

    // Discard, a No on leaving, or a new visit: the editors close and what
    // reads files stops, nothing is kept, and what a check saw is forgotten,
    // as it was with 1.0.x's window.
    internal void Clear()
    {
        StopWork();
        _seen.Clear();
        CloseEditors();
        Say();
    }

    internal void ShowUnfinished()
    {
        Editor?.ShowUnfinished();
        FileEditor?.ShowUnfinished();
        if (_frame.Problems.Any(problem => problem.Field == WorkField))
        {
            Export?.ShowUnfinished();
            Say(fileMessage: IsChecking ? PacketTexts.WorkUnfinished : string.Empty);
        }
    }

    // Save stopped on an editor's typed values: the keyboard goes to its
    // button, its line under it.
    internal void FocusProblem(string field)
    {
        if (field == EditorField)
        {
            Editor?.RequestFocus(PacketEditorFocus.Save);
        }
        else if (field == FileEditorField)
        {
            FileEditor?.RequestFocus(PacketFileEditorFocus.Save);
        }
        else if (field == WorkField && Export is { } export)
        {
            export.RequestFocus(PacketExportFocus.Stop);
        }
        else if (field == WorkField)
        {
            RequestFocus(PacketsFocus.Stop);
        }
    }

    // New Packet... (NewPacket): the editor with the defaults and what the
    // scope names, all packets shown or not. A manuscript with no version
    // cannot have a packet yet, and the list says so.
    [RelayCommand(CanExecute = nameof(CanOpenEditor))]
    private void NewPacket()
    {
        if (!CanOpenEditor())
        {
            return;
        }

        Manuscript working = _frame.Copy.Working;
        if (!(working.Versions ?? []).Any(version => version is not null))
        {
            Say(PacketTexts.VersionRequired);
            return;
        }

        Say();
        Editor = PacketEditor.ForNew(this, working, _scope);
        Editor.RequestFocus(PacketEditorFocus.Name);
    }

    // Edit, and a double-click on a packet (EditPacket).
    [RelayCommand(CanExecute = nameof(CanUsePacket))]
    private void EditPacket()
    {
        if (!CanUsePacket() || Selected() is not { } packet)
        {
            return;
        }

        Say();
        Editor = PacketEditor.ForEdit(this, _frame.Copy.Working, packet);
        Editor.RequestFocus(PacketEditorFocus.Name);
    }

    // Delete (DeletePacket): 1.0.x's question, No the default; on Yes the
    // packet leaves the working copy. Its Library copies are the core's to
    // move aside, after a save that went through.
    [RelayCommand(CanExecute = nameof(CanUsePacket))]
    private async Task DeletePacket()
    {
        if (!CanUsePacket() || Selected() is not { } packet)
        {
            return;
        }

        if (PacketTexts.UsedBy(_frame.Copy.Working, packet, [.. FilesOf(packet)], _frame.LibraryManuscripts) is string user)
        {
            Say(PacketTexts.CopyInUse(user));
            return;
        }

        Say();
        Guid id = packet.Id;
        int token = _frame.Copy.Token;
        var question = new WindowQuestion(PacketTexts.DeleteCaption, PacketTexts.DeleteQuestion(_frame.Copy.Working, packet), PacketTexts.YesNo, 1, 1);
        if (await _frame.Dialogs.AskAsync(question) != 0 || !CanOpenEditor())
        {
            RequestFocus(PacketsFocus.Delete);
            return;
        }

        if (_frame.Copy.Edit(token, working => working.SubmissionPackets?.RemoveAll(item => item is not null && item.Id == id)))
        {
            RequestFocus(HasRows ? PacketsFocus.List : PacketsFocus.NewPacket);
        }
    }

    // Show all packets: the scope's filter goes; what a new packet starts
    // with stays, as in 1.0.x.
    [RelayCommand(CanExecute = nameof(CanShowAll))]
    private void ShowAll()
    {
        if (!CanShowAll())
        {
            return;
        }

        _showsAll = true;
        Refresh();
        NotifyCommands();
        RequestFocus(HasRows ? PacketsFocus.List : PacketsFocus.NewPacket);
    }

    // Go to: Exact Version.
    [RelayCommand(CanExecute = nameof(CanGoToVersion))]
    private void GoToVersion()
    {
        if (CanGoToVersion() && Selected() is { } packet && Section<VersionsSection>() is { } versions)
        {
            Guid id = packet.ManuscriptVersionId;
            _frame.ShowSection(versions.Key);
            versions.ShowVersion(id);
        }
    }

    // Go to: Readiness, the packet's profile over in this section.
    [RelayCommand(CanExecute = nameof(CanGoToReadiness))]
    private void GoToReadiness()
    {
        if (CanGoToReadiness() && Selected()?.ReadinessProfileId is Guid id)
        {
            _section.ShowProfile(id);
        }
    }

    // Go to: Actual Submission.
    [RelayCommand(CanExecute = nameof(CanGoToSubmission))]
    private void GoToSubmission()
    {
        if (CanGoToSubmission() && Selected()?.SubmissionId is Guid id && Section<SubmissionsSection>() is { } submissions)
        {
            _frame.ShowSection(submissions.Key);
            submissions.ShowSubmission(id);
            submissions.RequestFocus(SubmissionFocus.List);
        }
    }

    // Record Submission... (RecordPreparedPacketSubmission): the Submissions
    // section's editor at the packet's journal; its Add Submission records
    // the submission and joins the packet to it.
    [RelayCommand(CanExecute = nameof(CanRecordSubmission))]
    private void RecordSubmission()
    {
        if (CanRecordSubmission() && Selected() is { } packet && Section<SubmissionsSection>() is { } submissions)
        {
            _frame.ShowSection(submissions.Key);
            submissions.RecordForPacket(packet);
        }
    }

    // The editor's Create Packet or Save Changes, through the core
    // (SavePacket): a refusal stays in the editor in the core's words. A
    // packet kept outside the scope shows all packets.
    internal void Commit(PacketEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, Editor))
        {
            return;
        }

        editor.ShowProblem(string.Empty);
        if (editor.SelectedVersion?.Id is not Guid versionId)
        {
            editor.ShowProblem(PacketTexts.VersionMissing);
            editor.RequestFocus(PacketEditorFocus.Version);
            return;
        }

        string refusal = string.Empty;
        Guid? id = editor.PacketId;
        string name = (editor.Name ?? string.Empty).Trim();
        string notes = (editor.Notes ?? string.Empty).Trim();
        bool done = _frame.Copy.Edit(working =>
        {
            try
            {
                if (id is Guid existing)
                {
                    SubmissionPacketService.UpdatePacket(working, existing, versionId, name, notes, editor.SelectedProfile.Id, editor.SelectedSubmission.Id, editor.RoundValue);
                }
                else
                {
                    id = SubmissionPacketService.CreatePacket(working, versionId, name, notes, editor.SelectedProfile.Id, editor.SelectedSubmission.Id, editor.RoundValue).Id;
                }
            }
            catch (Exception refused) when (refused is ArgumentException or InvalidOperationException)
            {
                refusal = PacketTexts.Refusal(refused);
            }
        });
        if (!done)
        {
            return;
        }

        if (refusal.Length > 0)
        {
            editor.ShowProblem(refusal);
            return;
        }

        Editor = null;
        Select(id);
        RequestFocus(PacketsFocus.List);
    }

    // The editor's Cancel: nothing is kept; the keyboard goes back.
    internal void Cancel(PacketEditor editor)
    {
        if (!ReferenceEquals(editor, Editor))
        {
            return;
        }

        bool edited = editor.IsEdit;
        Editor = null;
        RequestFocus(edited ? PacketsFocus.List : PacketsFocus.NewPacket);
    }

    // One packet selected and the keyboard on it: a packet just kept, or
    // one whose Record Submission... was cancelled. A packet outside the
    // scope shows all packets first.
    internal void Return(Guid packetId)
    {
        Select(packetId);
        RequestFocus(PacketsFocus.List);
    }

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(GoHint));
        OnPropertyChanged(nameof(GoToReadinessHint));
        NewPacketCommand.NotifyCanExecuteChanged();
        EditPacketCommand.NotifyCanExecuteChanged();
        DeletePacketCommand.NotifyCanExecuteChanged();
        ShowAllCommand.NotifyCanExecuteChanged();
        GoToVersionCommand.NotifyCanExecuteChanged();
        GoToReadinessCommand.NotifyCanExecuteChanged();
        GoToSubmissionCommand.NotifyCanExecuteChanged();
        RecordSubmissionCommand.NotifyCanExecuteChanged();
        NotifyFileCommands();
        Editor?.NotifyCommands();
        FileEditor?.NotifyCommands();
        Export?.NotifyCommands();
    }

    private static IEnumerable<SubmissionPacket> Packets(Manuscript manuscript) =>
        (manuscript.SubmissionPackets ?? []).Where(packet => packet is not null);

    private static SubmissionPacket? Find(Manuscript manuscript, Guid id) => Packets(manuscript).FirstOrDefault(packet => packet.Id == id);

    private SubmissionPacket? Selected() => _packetId is Guid id ? Find(_frame.Copy.Working, id) : null;

    private T? Section<T>()
        where T : class, IManuscriptSection => _frame.Sections?.OfType<T>().FirstOrDefault();

    // An editor opens here only while no other of the page is open.
    private bool CanOpenEditor() => WhyOff.Length == 0;

    private bool CanUsePacket() => CanOpenEditor() && Selected() is not null;

    private bool CanShowAll() => IsScoped && !IsEditing;

    private bool CanGoTo() => _frame.IsLoaded && !IsEditing;

    private bool CanGoToVersion() =>
        CanGoTo() && Selected() is { } packet && (_frame.Copy.Working.Versions ?? []).Any(version => version is not null && version.Id == packet.ManuscriptVersionId);

    private bool CanGoToReadiness() =>
        CanGoTo() && GoToReadinessHint.Length == 0 && Selected()?.ReadinessProfileId is Guid id && (_frame.Copy.Working.ReadinessProfiles ?? []).Any(profile => profile is not null && profile.Id == id);

    private bool CanGoToSubmission() =>
        CanGoTo() && Selected()?.SubmissionId is Guid id && (_frame.Copy.Working.Submissions ?? []).Any(submission => submission is not null && submission.Id == id);

    private bool CanRecordSubmission() => CanUsePacket() && Selected() is { SubmissionId: null };

    // A scope whose version, profile or submission is gone goes with it.
    private void KeepScope(Manuscript working)
    {
        if (_scope is not { } scope)
        {
            return;
        }

        bool there =
            (scope.VersionId is not Guid version || (working.Versions ?? []).Any(item => item is not null && item.Id == version)) &&
            (scope.ReadinessProfileId is not Guid profile || (working.ReadinessProfiles ?? []).Any(item => item is not null && item.Id == profile)) &&
            (scope.SubmissionId is not Guid submission || (working.Submissions ?? []).Any(item => item is not null && item.Id == submission));
        if (!there)
        {
            _scope = null;
            _showsAll = false;
        }
    }

    private void Select(Guid? id)
    {
        if (id is not Guid packetId || Find(_frame.Copy.Working, packetId) is not { } packet)
        {
            return;
        }

        if (IsScoped && !_scope!.Matches(packet))
        {
            _showsAll = true;
        }

        _packetId = packetId;
        Refresh();
    }

    // A discard, or another step, took the packet or the file being edited.
    private void CloseEditorsOfTheGone(Manuscript working)
    {
        if (Editor is { PacketId: Guid edited } && Find(working, edited) is null)
        {
            Editor = null;
        }

        if (FileEditor is { } file && (Find(working, file.PacketId) is not { } packet || (file.FileId is Guid fileId && !FilesOf(packet).Any(item => item.Id == fileId))))
        {
            FileEditor = null;
        }

        if (Export is { } export && Find(working, export.PacketId) is null)
        {
            StopWork();
            Export = null;
        }
    }

    private void CloseEditors()
    {
        CloseRecordEditors();
        Export = null;
    }

    private void CloseRecordEditors()
    {
        Editor = null;
        FileEditor = null;
    }

    // The packets' line and the files' line; with nothing said, both go.
    private void Say(string message = "", string fileMessage = "")
    {
        Message = message;
        FileMessage = fileMessage;
    }

    private void RequestFocus(PacketsFocus part)
    {
        _focusWanted = part;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    private void Follow(ObservableObject? old, ObservableObject? opened)
    {
        if (old is not null)
        {
            old.PropertyChanged -= OnEditorChanged;
        }

        if (opened is not null)
        {
            opened.PropertyChanged += OnEditorChanged;
        }
    }

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(PacketEditor.HasInput))
        {
            _section.NoteEditorChanged();
        }
    }

    private void RaiseEditors()
    {
        OnPropertyChanged(nameof(IsEditingPacket));
        OnPropertyChanged(nameof(IsEditingFile));
        OnPropertyChanged(nameof(IsEditing));
        OnPropertyChanged(nameof(IsExporting));
        OnPropertyChanged(nameof(IsWorking));
        OnPropertyChanged(nameof(IsChecking));
        OnPropertyChanged(nameof(SummaryText));
        OnPropertyChanged(nameof(ShowsLists));
        OnPropertyChanged(nameof(ShowsFiles));
        OnPropertyChanged(nameof(IsListEnabled));
        EditorChanged?.Invoke(this, EventArgs.Empty);
    }

    private void RaiseSelection()
    {
        OnPropertyChanged(nameof(HasSelection));
        OnPropertyChanged(nameof(DetailsText));
        NotifyCommands();
    }
}
