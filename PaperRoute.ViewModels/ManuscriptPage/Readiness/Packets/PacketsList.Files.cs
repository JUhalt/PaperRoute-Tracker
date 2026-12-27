using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Session;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// The selected packet's files (SubmissionPacketVaultForm.vb, its right
// side): the rows by role, then by label, each with what can be said of its
// file without reading it (SubmissionPacketIntegrityService.Inspect), the
// selected one's details, and Add File..., Edit, Remove and Open. Add
// File... and Edit open the file's editor (PacketFileEditor) in place of
// this half. Files dropped on the list, for which the vault had no answer,
// join as Add File... adds one, copied or linked as the person says.
//
// 1.0.x keeps no order of a person's own: the order is the role's and the
// label's, so a file moves in the list when its role or its label changes.
public sealed partial class PacketsList
{
    private readonly Dictionary<Guid, PacketRow> _fileRows = [];
    private readonly Dictionary<Guid, PacketFileIntegrityResult> _states = [];
    private Guid? _fileId;
    private PacketRow? _selectedFile;
    private PacketFileEditor? _fileEditor;
    private string _fileMessage = string.Empty;

    // The selected packet's files, by role, then by label (RefreshFiles).
    public SyncedCollection<PacketRow> Files { get; } = [];

    public bool HasFiles => Files.Count > 0;

    // The file selected, kept by id; else the first.
    public PacketRow? SelectedFile
    {
        get => _selectedFile;
        set
        {
            if (_refreshing || value is null || ReferenceEquals(_selectedFile, value) || IsEditing)
            {
                OnPropertyChanged();
                return;
            }

            _selectedFile = value;
            _fileId = value.Id;
            Say();
            OnPropertyChanged();
            RaiseFile();
        }
    }

    // The selected file's details, or 1.0.x's line for none.
    public string FileDetailsText => !IsShown ? string.Empty
        : Selected() is not { } packet ? PacketTexts.NoPacketSelected
        : SelectedFileRecord() is not { } file ? PacketTexts.NoFiles
        : PacketTexts.FileDetails(file, StateOf(packet.Id, file));

    // What a step on a file said, under the files' buttons.
    public string FileMessage
    {
        get => _fileMessage;
        private set
        {
            if (SetProperty(ref _fileMessage, value))
            {
                OnPropertyChanged(nameof(HasFileMessage));
            }
        }
    }

    public bool HasFileMessage => FileMessage.Length > 0;

    // The file editor open in place of the files, if any.
    public PacketFileEditor? FileEditor
    {
        get => _fileEditor;
        private set
        {
            PacketFileEditor? old = _fileEditor;
            if (SetProperty(ref _fileEditor, value))
            {
                Follow(old, value);
                RaiseEditors();
            }
        }
    }

    public bool IsEditingFile => FileEditor is not null;

    public bool ShowsFiles => !IsEditingFile && !IsExporting;

    // Add File... (AddFile).
    [RelayCommand(CanExecute = nameof(CanUsePacket))]
    private void AddFile()
    {
        if (!CanUsePacket() || _packetId is not Guid packetId)
        {
            return;
        }

        Say();
        FileEditor = PacketFileEditor.ForNew(this, packetId);
        FileEditor.RequestFocus(PacketFileEditorFocus.Role);
    }

    // Edit, and a double-click on a file (EditFile).
    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private void EditFile()
    {
        if (!CanUseFile() || _packetId is not Guid packetId || SelectedFileRecord() is not { } file)
        {
            return;
        }

        Say();
        FileEditor = PacketFileEditor.ForEdit(this, packetId, file);
        FileEditor.RequestFocus(PacketFileEditorFocus.Role);
    }

    // Remove (RemoveFile): 1.0.x's question, No the default; on Yes the
    // file's record leaves the packet. A linked file is never touched, and a
    // Library copy is the core's to move aside, after a save that went through.
    [RelayCommand(CanExecute = nameof(CanUseFile))]
    private async Task RemoveFile()
    {
        if (!CanUseFile() || Selected() is not { } packet || SelectedFileRecord() is not { } file)
        {
            return;
        }

        if (PacketTexts.UsedBy(_frame.Copy.Working, packet, [file], _frame.LibraryManuscripts) is string user)
        {
            Say(fileMessage: PacketTexts.CopyInUse(user));
            return;
        }

        Say();
        Guid packetId = packet.Id;
        Guid fileId = file.Id;
        int token = _frame.Copy.Token;
        var question = new WindowQuestion(PacketTexts.RemoveCaption, PacketTexts.RemoveQuestion(_frame.Copy.Working, packet, file), PacketTexts.YesNo, 1, 1);
        if (await _frame.Dialogs.AskAsync(question) != 0 || !CanOpenEditor())
        {
            RequestFocus(PacketsFocus.Remove);
            return;
        }

        bool removed = _frame.Copy.Edit(token, working =>
        {
            if (Find(working, packetId) is { Files: { } files } kept && files.RemoveAll(item => item is not null && item.Id == fileId) > 0)
            {
                kept.LastModifiedAtUtc = CoreClock.UtcNow;
            }
        });
        if (removed)
        {
            RequestFocus(HasFiles ? PacketsFocus.Files : PacketsFocus.AddFile);
        }
    }

    // Open (OpenFile), through the page's way of opening a file: a file
    // that is not there says so; a program or script is opened only after
    // the person says Yes (FileOpenService, #117).
    [RelayCommand(CanExecute = nameof(CanOpenFile))]
    private async Task OpenFile()
    {
        if (!CanOpenFile() || SelectedFileRecord() is not { } file)
        {
            return;
        }

        string path = file.LocalFilePath;
        if (!File.Exists(path))
        {
            Say(fileMessage: PacketTexts.FileMissing(path));
            return;
        }

        if (ProgramFileRule.AsksBeforeOpening(path) && !await _frame.PageInteractions.ConfirmOpenProgramAsync(path))
        {
            Say();
            return;
        }

        Say(fileMessage: await _frame.PageInteractions.OpenVersionFileAsync(path) ? string.Empty : PacketTexts.FileNotOpened);
    }

    // Files can be dropped now.
    public bool CanDrop => CanUsePacket();

    // Files dropped on the list: Yes copies them into the PaperRoute
    // Library when the page is saved, No links them where they are, Cancel
    // does nothing. Each joins the selected packet as Other under its own
    // name, as Add File... would add it; one that is not there, or is a
    // folder, is skipped, and the line says how many.
    public async Task DropFilesAsync(IReadOnlyList<string> paths)
    {
        ArgumentNullException.ThrowIfNull(paths);
        if (paths.Count == 0 || !CanUsePacket() || _packetId is not Guid packetId)
        {
            return;
        }

        Say();
        int token = _frame.Copy.Token;
        var question = new WindowQuestion(PacketTexts.DropCaption, PacketTexts.DropQuestion(paths.Count), PacketTexts.DropChoices, 0, 2);
        int answer = await _frame.Dialogs.AskAsync(question);
        if (answer is not (0 or 1) || !CanOpenEditor())
        {
            return;
        }

        SubmissionPacketFileStorageMode mode = answer == 0 ? SubmissionPacketFileStorageMode.ManagedCopy : SubmissionPacketFileStorageMode.LinkedExternal;
        List<Guid> added = [];
        bool done = _frame.Copy.Edit(token, working =>
        {
            if (Find(working, packetId) is not { } packet)
            {
                return;
            }

            foreach (string path in paths)
            {
                try
                {
                    added.Add(SubmissionPacketService.AddFile(packet, SubmissionPacketFileRole.Other, string.Empty, string.Empty, path, mode).Id);
                }
                catch (Exception refused) when (IsFileRefusal(refused))
                {
                    // Skipped: the line below counts it.
                }
            }
        });
        if (!done)
        {
            return;
        }

        if (added.Count > 0)
        {
            SelectFile(packetId, added[^1]);
        }

        Say(fileMessage: added.Count == paths.Count ? string.Empty
            : added.Count == 0 ? PacketTexts.NoFilesAdded
            : PacketTexts.FilesAdded(added.Count, paths.Count - added.Count));
        RequestFocus(HasFiles ? PacketsFocus.Files : PacketsFocus.AddFile);
    }

    // The picker Browse... opens in the editor, through the window.
    internal Task<string?> ChooseFileAsync() => _frame.Dialogs.ChoosePacketFileAsync();

    // The file editor's Add File, through the core (SaveFile), whose refusal
    // stays in the editor; or Save Changes, which changes only the role, the
    // label (the role's name when empty) and the notes.
    internal void CommitFile(PacketFileEditor editor)
    {
        if (!CanChange || !ReferenceEquals(editor, FileEditor))
        {
            return;
        }

        string refusal = string.Empty;
        Guid? id = editor.FileId;
        SubmissionPacketFileRole role = editor.SelectedRole.Role;
        string label = (editor.Label ?? string.Empty).Trim();
        string notes = (editor.Notes ?? string.Empty).Trim();
        bool done = _frame.Copy.Edit(working =>
        {
            if (Find(working, editor.PacketId) is not { } packet)
            {
                return;
            }

            if (id is not Guid existing)
            {
                try
                {
                    id = SubmissionPacketService.AddFile(packet, role, label, notes, editor.LocalFile, editor.SelectedStorage.Mode).Id;
                }
                catch (Exception refused) when (IsFileRefusal(refused))
                {
                    refusal = PacketTexts.Refusal(refused);
                }

                return;
            }

            if (FilesOf(packet).FirstOrDefault(item => item.Id == existing) is { } file)
            {
                file.Role = role;
                file.Label = label.Length == 0 ? SubmissionPacketService.FriendlyRoleName(role) : label;
                file.Notes = notes;
                if (file.StorageMode == SubmissionPacketFileStorageMode.ManagedCopy && string.IsNullOrWhiteSpace(file.LocalFilePath))
                {
                    // An older library's record of a copy with no file: the
                    // mark goes, as a backup refuses one (issue 582).
                    file.StorageMode = SubmissionPacketFileStorageMode.MetadataOnly;
                }

                packet.LastModifiedAtUtc = CoreClock.UtcNow;
            }
        });
        if (!done)
        {
            return;
        }

        if (refusal.Length > 0)
        {
            editor.ShowFileProblem(refusal);
            return;
        }

        FileEditor = null;
        SelectFile(editor.PacketId, id);
        RequestFocus(PacketsFocus.Files);
    }

    // The file editor's Cancel: nothing is kept; the keyboard goes back.
    internal void CancelFile(PacketFileEditor editor)
    {
        if (!ReferenceEquals(editor, FileEditor))
        {
            return;
        }

        bool edited = editor.IsEdit;
        FileEditor = null;
        RequestFocus(edited ? PacketsFocus.Files : PacketsFocus.AddFile);
    }

    private static IEnumerable<SubmissionPacketFile> FilesOf(SubmissionPacket packet) => (packet.Files ?? []).Where(file => file is not null);

    // What the core throws for a file it cannot take: no path, none there,
    // or one the system does not let it look at.
    private static bool IsFileRefusal(Exception refused) => refused is ArgumentException or IOException or UnauthorizedAccessException or NotSupportedException;

    private SubmissionPacketFile? SelectedFileRecord() =>
        _fileId is Guid id && Selected() is { } packet ? FilesOf(packet).FirstOrDefault(file => file.Id == id) : null;

    // What a check saw of the file, while it is still that file; else what
    // was seen of it when the list was last refreshed.
    private PacketFileIntegrityResult StateOf(Guid packetId, SubmissionPacketFile file)
    {
        if (_seen.TryGetValue((packetId, file.Id), out Seen? seen) && seen.IsOf(file))
        {
            return seen.Result;
        }

        if (!_states.TryGetValue(file.Id, out PacketFileIntegrityResult? state))
        {
            state = SubmissionPacketIntegrityService.Inspect(file);
            _states[file.Id] = state;
        }

        return state;
    }

    private bool CanUseFile() => CanUsePacket() && SelectedFileRecord() is not null;

    // Opening writes nothing: on for a library that cannot be saved. As in
    // 1.0.x, only for a file that was there.
    private bool CanOpenFile() =>
        IsShown && _frame.IsLoaded && !IsEditing && SelectedFileRecord() is { } file && !string.IsNullOrWhiteSpace(file.LocalFilePath) && File.Exists(file.LocalFilePath);

    // The rows by id, the selection kept, else the first. While another
    // section is shown nothing is looked at: the rows are made when this one is.
    private void RefreshFiles()
    {
        Manuscript working = _frame.Copy.Working;
        SubmissionPacket? packet = Selected();
        List<SubmissionPacketFile> files = packet is null || !IsShown
            ? []
            : [.. FilesOf(packet).OrderBy(file => (int)file.Role).ThenBy(file => file.Label, StringComparer.CurrentCultureIgnoreCase)];
        _states.Clear();
        var wanted = new List<PacketRow>(files.Count);
        var kept = new HashSet<Guid>();
        foreach (SubmissionPacketFile file in files)
        {
            if (!kept.Add(file.Id))
            {
                continue;
            }

            if (!_fileRows.TryGetValue(file.Id, out PacketRow? row))
            {
                row = new PacketRow(file.Id);
                _fileRows[file.Id] = row;
            }

            row.Show(PacketTexts.FileRow(working, packet!, file, StateOf(packet!.Id, file).Status));
            wanted.Add(row);
        }

        foreach (Guid gone in _fileRows.Keys.Where(id => !kept.Contains(id)).ToList())
        {
            _fileRows.Remove(gone);
        }

        _refreshing = true;
        try
        {
            Files.SyncInto(wanted, int.MaxValue);
        }
        finally
        {
            _refreshing = false;
        }

        if (IsShown)
        {
            _fileId = _fileId is Guid id && _fileRows.ContainsKey(id) ? id : wanted.Count > 0 ? wanted[0].Id : null;
        }

        _selectedFile = _fileId is Guid shown && _fileRows.TryGetValue(shown, out PacketRow? same) ? same : null;
        OnPropertyChanged(nameof(SelectedFile));
        OnPropertyChanged(nameof(HasFiles));
        RaiseFile();
    }

    private void SelectFile(Guid packetId, Guid? fileId)
    {
        _packetId = packetId;
        _fileId = fileId ?? _fileId;
        Refresh();
    }

    private void RaiseFile()
    {
        OnPropertyChanged(nameof(FileDetailsText));
        OnPropertyChanged(nameof(SummaryText));
        NotifyFileCommands();
    }

    private void NotifyFileCommands()
    {
        OnPropertyChanged(nameof(CanDrop));
        AddFileCommand.NotifyCanExecuteChanged();
        EditFileCommand.NotifyCanExecuteChanged();
        RemoveFileCommand.NotifyCanExecuteChanged();
        OpenFileCommand.NotifyCanExecuteChanged();
        OnPropertyChanged(nameof(RecordText));
        OnPropertyChanged(nameof(WhyNoRead));
        OnPropertyChanged(nameof(WhyReadWaits));
        CheckFilesCommand.NotifyCanExecuteChanged();
        RecordFingerprintCommand.NotifyCanExecuteChanged();
        StopCheckingCommand.NotifyCanExecuteChanged();
        ExportPacketCommand.NotifyCanExecuteChanged();
    }
}
