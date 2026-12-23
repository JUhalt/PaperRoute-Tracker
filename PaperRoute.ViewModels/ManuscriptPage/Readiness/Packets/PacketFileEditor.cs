using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Readiness.Packets;

// Where the file editor's view puts the keyboard when the editor asks.
public enum PacketFileEditorFocus
{
    Role,
    File,
    Save,
}

// 1.0.x's Add and Edit Packet File window (SubmissionPacketFileEditForm.vb)
// in place of the selected packet's files (target map row 83): the same
// fields in the same order (File role, Storage, Label, Local file with
// Browse..., Notes) and the same defaults (Other, Metadata only). Browse...
// is on only for a file that is linked or copied; Metadata only lets go of
// the file chosen. The file chosen names an empty label. An edit keeps the
// storage and the file it was added with. A file marked for the PaperRoute
// Library is copied by the page's Save alone, inside the core's save; here
// it stays the path chosen. Nothing reaches the working copy until Add File
// or Save Changes; Cancel drops what was typed. Typed values that differ
// from what it opened with are the section's pending input.
public sealed partial class PacketFileEditor : ObservableObject
{
    private readonly PacketsList _host;
    private readonly Opened _opened;
    private PacketFileEditorFocus? _focusWanted;
    private PacketRoleChoice _selectedRole;
    private PacketStorageChoice _selectedStorage;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _label;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _localFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _notes;

    // Why Add File kept nothing: the core's refusal, under the file.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFileProblem))]
    private string _fileProblem = string.Empty;

    // Save stopped on this editor's typed values.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    private PacketFileEditor(PacketsList host, Guid packetId, Guid? fileId, Opened opened)
    {
        _host = host;
        PacketId = packetId;
        FileId = fileId;
        _opened = opened;
        _selectedRole = opened.Role;
        _selectedStorage = opened.Storage;
        _label = opened.Label;
        _localFile = opened.File;
        _notes = opened.Notes;
    }

    // Asked by the editor for the keyboard; the view takes it once shown.
    public event EventHandler? FocusRequested;

    // The packet the file belongs to.
    public Guid PacketId { get; }

    // The file an edit changes; null for a new one.
    public Guid? FileId { get; }

    public bool IsEdit => FileId is not null;

    public bool IsNew => FileId is null;

    public string Heading => IsEdit ? PacketTexts.EditFileHeading : PacketTexts.AddFileHeading;

    public string Intro => IsEdit ? PacketTexts.EditFileIntro : PacketTexts.AddFileIntro;

    // The button that keeps it: Add File, or Save Changes.
    public string SaveText => IsEdit ? PacketTexts.SaveChanges : PacketTexts.AddFileText;

    public string Unfinished => IsEdit ? PacketTexts.EditUnfinished : PacketTexts.AddFileUnfinished;

    public IReadOnlyList<PacketRoleChoice> Roles => PacketTexts.Roles;

    public IReadOnlyList<PacketStorageChoice> Storages => PacketTexts.Storages;

    // A list that lets go of its choice keeps the last one.
    public PacketRoleChoice SelectedRole
    {
        get => _selectedRole;
        set
        {
            if (value is not null && !ReferenceEquals(_selectedRole, value))
            {
                _selectedRole = value;
                OnPropertyChanged(nameof(HasInput));
            }

            OnPropertyChanged();
        }
    }

    // How the file is kept; metadata only lets go of the file (StorageSelectionChanged).
    public PacketStorageChoice SelectedStorage
    {
        get => _selectedStorage;
        set
        {
            if (value is not null && IsNew && !ReferenceEquals(_selectedStorage, value))
            {
                _selectedStorage = value;
                FileProblem = string.Empty;
                if (_selectedStorage.Mode == SubmissionPacketFileStorageMode.MetadataOnly)
                {
                    LocalFile = string.Empty;
                }

                OnPropertyChanged(nameof(HasInput));
                BrowseCommand.NotifyCanExecuteChanged();
            }

            OnPropertyChanged();
        }
    }

    public bool HasFileProblem => FileProblem.Length > 0;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Why Browse... and the button that keeps the file are off now.
    public string WhyNoWrite => _host.WhyNoWrite;

    // Typed values that differ from what the editor opened with.
    public bool HasInput =>
        !ReferenceEquals(_selectedRole, _opened.Role) ||
        !ReferenceEquals(_selectedStorage, _opened.Storage) ||
        !string.Equals(Label ?? string.Empty, _opened.Label, StringComparison.Ordinal) ||
        !string.Equals(LocalFile ?? string.Empty, _opened.File, StringComparison.Ordinal) ||
        !string.Equals(Notes ?? string.Empty, _opened.Notes, StringComparison.Ordinal);

    // Add File...: Other, Metadata only.
    internal static PacketFileEditor ForNew(PacketsList host, Guid packetId) =>
        new(host, packetId, null, new Opened(PacketTexts.Roles[0], PacketTexts.Storages[0], string.Empty, string.Empty, string.Empty));

    // Edit: the file as it stands (LoadExistingFile).
    internal static PacketFileEditor ForEdit(PacketsList host, Guid packetId, SubmissionPacketFile file)
    {
        ArgumentNullException.ThrowIfNull(file);
        var opened = new Opened(
            PacketTexts.Roles.FirstOrDefault(choice => choice.Role == file.Role) ?? PacketTexts.Roles[0],
            PacketTexts.Storages.FirstOrDefault(choice => choice.Mode == file.StorageMode) ?? PacketTexts.Storages[0],
            file.Label ?? string.Empty,
            file.LocalFilePath ?? string.Empty,
            file.Notes ?? string.Empty);
        return new PacketFileEditor(host, packetId, file.Id, opened);
    }

    // The keyboard asked for, if the view has not taken it yet.
    public PacketFileEditorFocus? TakeFocusWanted()
    {
        PacketFileEditorFocus? wanted = _focusWanted;
        _focusWanted = null;
        return wanted;
    }

    internal void RequestFocus(PacketFileEditorFocus part)
    {
        _focusWanted = part;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    internal void ShowFileProblem(string words)
    {
        FileProblem = words;
        RequestFocus(PacketFileEditorFocus.File);
    }

    // Save stopped on this editor: its line, under its button.
    internal void ShowUnfinished() => UnfinishedProblem = HasInput ? Unfinished : string.Empty;

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        SaveCommand.NotifyCanExecuteChanged();
        BrowseCommand.NotifyCanExecuteChanged();
    }

    // Browse... (BrowseForFile): the system's open picker; the file chosen,
    // and its name as the label when none is typed yet.
    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task Browse()
    {
        if (!CanBrowse() || await _host.ChooseFileAsync() is not { Length: > 0 } path || !ReferenceEquals(_host.FileEditor, this) || !CanBrowse())
        {
            return;
        }

        LocalFile = path;
        if (string.IsNullOrWhiteSpace(Label))
        {
            Label = Path.GetFileName(path);
        }
    }

    // Add File, or Save Changes.
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private void Save() => _host.CommitFile(this);

    // Cancel: nothing is kept.
    [RelayCommand]
    private void Cancel() => _host.CancelFile(this);

    private bool CanWrite() => _host.CanChange;

    private bool CanBrowse() => CanWrite() && IsNew && _selectedStorage.Mode != SubmissionPacketFileStorageMode.MetadataOnly;

    partial void OnLocalFileChanged(string value) => FileProblem = string.Empty;

    // What the editor opened with.
    private sealed record Opened(PacketRoleChoice Role, PacketStorageChoice Storage, string Label, string File, string Notes);
}
