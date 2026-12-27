using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.ViewModels.ManuscriptPage.Submissions.Correspondence;

// Where the editor's view puts the keyboard when the editor asks.
public enum CorrespondenceEditorFocus
{
    Type,
    Title,
    File,
    Source,
    Save,
}

// Today's Add / Edit Correspondence or File window (AddCorrespondenceForm.vb)
// in place of the Correspondence & Files list (target map row 88): the same
// fields in the same order (Type, Date, Title, Local file with Browse... and
// Clear, Source URL, Notes), the same defaults (Decision Letter, today) and
// the same checks in the same order, each under the field it is about: a
// chosen file that is not there, a source that is not an http or https
// address, and a title, which takes the file's name when it is left empty.
// A new item's file is linked where it is; an edit keeps how the item's file
// is kept (IsManagedCopy), so a Library item given another file is copied
// again when the page is saved, as today; one whose file is cleared has none
// to keep, and is no Library item. Nothing reaches the working copy
// until Add Item or Save Changes, as today's OK; Cancel drops what was typed.
// Typed values that differ from what it opened with are the section's
// pending input. Nothing here is the assistant's (#422).
public sealed partial class CorrespondenceEditor : ObservableObject
{
    private readonly CorrespondenceList _host;
    private readonly Opened _opened;
    private readonly DateTime? _recordedAtUtc;
    private readonly DateTime? _lastModifiedAtUtc;
    private readonly bool _isManagedCopy;
    private CorrespondenceEditorFocus? _focusWanted;
    private CorrespondenceTypeChoice _selectedType;
    private DateTime _itemDate;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _title;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _localFile;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _sourceUrl;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInput))]
    private string _notes;

    // Today's checks, under their fields.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasTitleProblem))]
    private string _titleProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFileProblem))]
    private string _fileProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSourceProblem))]
    private string _sourceProblem = string.Empty;

    // Save stopped on this editor's typed values.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasUnfinishedProblem))]
    private string _unfinishedProblem = string.Empty;

    private CorrespondenceEditor(CorrespondenceList host, Guid submissionId, CorrespondenceItem? existing, Opened opened)
    {
        _host = host;
        SubmissionId = submissionId;
        ItemId = existing?.Id;
        _recordedAtUtc = existing?.RecordedAtUtc;
        _lastModifiedAtUtc = existing?.LastModifiedAtUtc;
        _isManagedCopy = existing?.IsManagedCopy ?? false;
        _opened = opened;
        _selectedType = opened.Type;
        _itemDate = opened.Date;
        _title = opened.Title;
        _localFile = opened.File;
        _sourceUrl = opened.Source;
        _notes = opened.Notes;
        DateTyped = new TypedDate(() => ItemDate, date => ItemDate = date, () => OnPropertyChanged(nameof(HasInput)));
    }

    // Asked by the editor for the keyboard; the view takes it once shown.
    public event EventHandler? FocusRequested;

    // The submission the item belongs to.
    public Guid SubmissionId { get; }

    // The item an edit changes; null for a new one.
    public Guid? ItemId { get; }

    public bool IsEdit => ItemId is not null;

    public string Heading => IsEdit ? CorrespondenceTexts.EditHeading : CorrespondenceTexts.AddHeading;

    // The button that keeps it: Add Item, or Save Changes.
    public string SaveText => IsEdit ? CorrespondenceTexts.SaveChangesText : CorrespondenceTexts.AddItemText;

    public string Unfinished => IsEdit ? CorrespondenceTexts.EditUnfinished : CorrespondenceTexts.NewUnfinished;

    public IReadOnlyList<CorrespondenceTypeChoice> Types => CorrespondenceTexts.Types;

    // The type chosen; a list that lets go of its choice keeps the last one.
    public CorrespondenceTypeChoice SelectedType
    {
        get => _selectedType;
        set
        {
            if (value is null || ReferenceEquals(_selectedType, value))
            {
                OnPropertyChanged();
                return;
            }

            _selectedType = value;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
        }
    }

    // The item's date, without a time of day; an emptied picker keeps it.
    public DateTime? ItemDate
    {
        get => _itemDate;
        set
        {
            if (value is not DateTime date || _itemDate == date.Date)
            {
                OnPropertyChanged();
                return;
            }

            _itemDate = date.Date;
            OnPropertyChanged();
            OnPropertyChanged(nameof(HasInput));
        }
    }

    // What is typed in the date box and not taken yet.
    public TypedDate DateTyped { get; }

    public bool HasTitleProblem => TitleProblem.Length > 0;

    public bool HasFileProblem => FileProblem.Length > 0;

    public bool HasSourceProblem => SourceProblem.Length > 0;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    // Why Browse... and the button that keeps the item are off now.
    public string WhyNoWrite => _host.WhyNoWrite;

    // Typed values that differ from what the editor opened with.
    public bool HasInput =>
        !ReferenceEquals(SelectedType, _opened.Type) ||
        DateTyped.DiffersFrom(_opened.Date) ||
        !Same(Title, _opened.Title) ||
        !Same(LocalFile, _opened.File) ||
        !Same(SourceUrl, _opened.Source) ||
        !Same(Notes, _opened.Notes);

    // + Add Item (AddCorrespondenceForm.New): Decision Letter, today.
    internal static CorrespondenceEditor ForNew(CorrespondenceList host, Guid submissionId, DateTime today) =>
        new(host, submissionId, null, new Opened(CorrespondenceTexts.Types[0], today.Date, string.Empty, string.Empty, string.Empty, string.Empty));

    // Edit: the item as it stands (LoadExistingItem, :287-306).
    internal static CorrespondenceEditor ForEdit(CorrespondenceList host, Guid submissionId, CorrespondenceItem item)
    {
        ArgumentNullException.ThrowIfNull(item);
        var opened = new Opened(
            CorrespondenceTexts.Types.FirstOrDefault(choice => choice.Type == item.Type) ?? CorrespondenceTexts.Types[0],
            item.ItemDate.Date,
            item.Title ?? string.Empty,
            item.LocalFilePath ?? string.Empty,
            item.SourceUrl ?? string.Empty,
            item.Notes ?? string.Empty);
        return new CorrespondenceEditor(host, submissionId, item, opened);
    }

    // The keyboard asked for, if the view has not taken it yet.
    public CorrespondenceEditorFocus? TakeFocusWanted()
    {
        CorrespondenceEditorFocus? wanted = _focusWanted;
        _focusWanted = null;
        return wanted;
    }

    internal void RequestFocus(CorrespondenceEditorFocus part)
    {
        _focusWanted = part;
        FocusRequested?.Invoke(this, EventArgs.Empty);
    }

    // Save stopped on this editor: the date box says what it needs, else the
    // line under the button.
    internal void ShowUnfinished()
    {
        if (DateTyped.IsRefused)
        {
            DateTyped.ShowProblem();
        }

        UnfinishedProblem = HasInput && !DateTyped.IsRefused ? Unfinished : string.Empty;
    }

    // Where Save stopped: the date box whose text is no date, else the button.
    internal void FocusWhereItStopped()
    {
        if (DateTyped.IsRefused)
        {
            DateTyped.RequestFocus();
        }
        else
        {
            RequestFocus(CorrespondenceEditorFocus.Save);
        }
    }

    // The item as typed (SaveItem, :340-468), after today's checks in today's
    // order; null, with the check under its field and the keyboard there,
    // when one fails. An edit keeps the item's id, its recorded times and
    // how its file is kept; a new item's file is linked. An item with no file
    // is never marked as a Library copy, which today's window left on it after
    // Clear: a restore refuses a library that names a copy with no path
    // (PortableRestoreService.ValidateManagedFiles), so its backups would be
    // of no use. The Versions section keeps the same rule.
    internal CorrespondenceItem? Build()
    {
        ClearChecks();
        if (!DateTyped.TakeOrAsk())
        {
            return null;
        }

        string localPath = (LocalFile ?? string.Empty).Trim();
        if (localPath.Length > 0 && !File.Exists(localPath))
        {
            FileProblem = CorrespondenceTexts.ChosenFileNotFound;
            RequestFocus(CorrespondenceEditorFocus.File);
            return null;
        }

        string source = (SourceUrl ?? string.Empty).Trim();
        if (source.Length > 0 && !UrlSafetyService.IsSafeHttpUrl(source))
        {
            SourceProblem = CorrespondenceTexts.InvalidSource;
            RequestFocus(CorrespondenceEditorFocus.Source);
            return null;
        }

        string title = (Title ?? string.Empty).Trim();
        if (title.Length == 0 && localPath.Length > 0)
        {
            title = Path.GetFileName(localPath);
        }

        if (string.IsNullOrWhiteSpace(title))
        {
            TitleProblem = CorrespondenceTexts.TitleRequired;
            RequestFocus(CorrespondenceEditorFocus.Title);
            return null;
        }

        var item = new CorrespondenceItem
        {
            RecordedAtUtc = _recordedAtUtc,
            LastModifiedAtUtc = _lastModifiedAtUtc,
            ItemDate = _itemDate.Date,
            Type = SelectedType.Type,
            Title = title,
            Notes = (Notes ?? string.Empty).Trim(),
            LocalFilePath = localPath,
            SourceUrl = source,
            IsManagedCopy = _isManagedCopy && localPath.Length > 0,
        };
        if (ItemId is Guid id)
        {
            item.Id = id;
            ChronologyProvenanceService.StampModified(item);
        }
        else
        {
            ChronologyProvenanceService.StampCreated(item);
        }

        return item;
    }

    internal void ClearChecks()
    {
        TitleProblem = string.Empty;
        FileProblem = string.Empty;
        SourceProblem = string.Empty;
        UnfinishedProblem = string.Empty;
    }

    // Browse... (BrowseForFile, :309-330): the system's open picker; the
    // file chosen, and its name as the title when none is typed yet.
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private async Task Browse()
    {
        if (await _host.ChooseFileAsync() is not { Length: > 0 } path || !ReferenceEquals(_host.Editor, this))
        {
            return;
        }

        LocalFile = path;
        if (string.IsNullOrWhiteSpace(Title))
        {
            Title = Path.GetFileName(path);
        }
    }

    // Clear (ClearFile, :333-337): no file.
    [RelayCommand]
    private void ClearFile() => LocalFile = string.Empty;

    // Add Item, or Save Changes.
    [RelayCommand(CanExecute = nameof(CanWrite))]
    private void Save() => _host.Commit(this);

    // Cancel: nothing is kept.
    [RelayCommand]
    private void Cancel() => _host.Cancel(this);

    private bool CanWrite() => _host.CanChange;

    internal void NotifyCommands()
    {
        OnPropertyChanged(nameof(WhyNoWrite));
        SaveCommand.NotifyCanExecuteChanged();
        BrowseCommand.NotifyCanExecuteChanged();
    }

    // A field changed clears its own check.
    partial void OnTitleChanged(string value) => TitleProblem = string.Empty;

    partial void OnLocalFileChanged(string value) => FileProblem = string.Empty;

    partial void OnSourceUrlChanged(string value) => SourceProblem = string.Empty;

    private static bool Same(string? typed, string opened) => string.Equals(typed ?? string.Empty, opened, StringComparison.Ordinal);

    // What the editor opened with.
    private sealed record Opened(CorrespondenceTypeChoice Type, DateTime Date, string Title, string File, string Source, string Notes);
}
