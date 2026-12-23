using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Shared;

namespace PaperRoute.ViewModels.ManuscriptPage.Versions;

// The edit mode of the Versions section's details pane (target map row 61),
// in place of today's Add / Edit Manuscript Version window
// (ManuscriptVersionEditForm.vb), with every field it had, in its order:
// Label, Version date, Version file (Browse..., Clear), Storage, Submission,
// Decision, Revision round, Current version, Version Notes, and the
// provenance line; then Add Version or Save Changes, and Cancel.
//
// Nothing here touches the working copy: the values wait in the editor until
// Add Version or Save Changes, which the section applies through the frame's
// edit door, or until the page's Save, which applies a complete editor as
// pending input (VersionsSection.ApplyPending). It holds the version's id,
// never the version.
public sealed partial class VersionEditor : ObservableObject
{
    // The picker's earliest date today (DateTimePicker.MinimumDateTime): an
    // older date opens as today (SafePickerDate).
    private static readonly DateTime EarliestDate = new(1753, 1, 1);

    private readonly VersionsSection _section;
    private readonly string _existingPath;
    private readonly DateTime? _existingDate;
    private readonly Values _atOpen;
    private bool _linking;

    internal VersionEditor(VersionsSection section, Manuscript working, ManuscriptVersion? existing, bool isCurrent, bool isLibrarySnapshot, DateTime today)
    {
        _section = section;
        VersionId = existing?.Id;
        _existingPath = (existing?.LocalFilePath ?? string.Empty).Trim();
        _existingDate = existing?.CreatedDate;
        IsCurrentAlready = existing is not null && isCurrent;
        IsFileLocked = existing is not null && isLibrarySnapshot;
        DateTyped = new TypedDate(() => VersionDate, date => VersionDate = date, () => OnPropertyChanged(nameof(HasChanges)), mayBeEmpty: true);

        (Submissions, Decisions) = Links(working, existing);
        _selectedSubmission = Submissions[0];
        _selectedDecision = Decisions[0];

        if (existing is null)
        {
            _versionDate = today.Date;
            _storage = VersionStorage.MetadataOnly;
            _makeCurrent = true;
            Provenance = VersionTexts.NewProvenance;
        }
        else
        {
            _label = existing.Label ?? string.Empty;
            _versionDate = existing.CreatedDate < EarliestDate ? today.Date : existing.CreatedDate.Date;
            _filePath = existing.LocalFilePath ?? string.Empty;
            _notes = existing.Notes ?? string.Empty;
            _storage = string.IsNullOrWhiteSpace(existing.LocalFilePath) ? VersionStorage.MetadataOnly
                : existing.IsManagedCopy ? VersionStorage.ManagedCopy
                : VersionStorage.LinkedFile;
            _selectedSubmission = Submissions.FirstOrDefault(link => link.Id == existing.SubmissionId) ?? Submissions[0];
            _selectedDecision = Decisions.FirstOrDefault(link => link.Id == existing.DecisionId) ?? Decisions[0];
            if (existing.RevisionRoundNumber is int round)
            {
                _tracksRevisionRound = true;
                _revisionRound = Math.Max(1, round);
            }

            _makeCurrent = isCurrent;
            Provenance = "Recorded in PaperRoute: " + VersionTexts.AuditTime(existing.RecordedAtUtc, VersionTexts.NoRecordedTime) +
                "   •   Last edited: " + VersionTexts.AuditTime(existing.LastModifiedAtUtc, VersionTexts.NoLaterEdit);
        }

        _atOpen = Now();
        PropertyChanged += OnChanged;
    }

    // The version edited; null while adding one.
    public Guid? VersionId { get; }

    public bool IsNew => VersionId is null;

    public string Heading => IsNew ? VersionTexts.AddHeading : VersionTexts.EditHeading;

    // Add Version or Save Changes.
    public string DoneText => IsNew ? VersionTexts.AddVersion : VersionTexts.SaveChanges;

    [ObservableProperty]
    private string _label = string.Empty;

    [ObservableProperty]
    private DateTime? _versionDate;

    // What is typed in the date box and not taken yet; the box may be empty.
    public TypedDate DateTyped { get; }

    // The chosen file, shown read-only: Browse... and Clear change it.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanClear))]
    [NotifyCanExecuteChangedFor(nameof(ClearCommand))]
    private string _filePath = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsManagedCopyChosen), nameof(IsLinkedFileChosen), nameof(IsMetadataOnlyChosen), nameof(FileHelp))]
    private VersionStorage _storage;

    [ObservableProperty]
    private VersionLink _selectedSubmission;

    [ObservableProperty]
    private VersionLink _selectedDecision;

    [ObservableProperty]
    private bool _tracksRevisionRound;

    // 1 and up, as today's number box (1 to Int32.MaxValue).
    [ObservableProperty]
    private decimal? _revisionRound = 1;

    [ObservableProperty]
    private bool _makeCurrent;

    [ObservableProperty]
    private string _notes = string.Empty;

    // The three storage choices, for the view's radio buttons.
    public bool IsManagedCopyChosen
    {
        get => Storage == VersionStorage.ManagedCopy;
        set => Choose(value, VersionStorage.ManagedCopy);
    }

    public bool IsLinkedFileChosen
    {
        get => Storage == VersionStorage.LinkedFile;
        set => Choose(value, VersionStorage.LinkedFile);
    }

    public bool IsMetadataOnlyChosen
    {
        get => Storage == VersionStorage.MetadataOnly;
        set => Choose(value, VersionStorage.MetadataOnly);
    }

    public IReadOnlyList<VersionLink> Submissions { get; }

    public IReadOnlyList<VersionLink> Decisions { get; }

    // A Library snapshot already saved: its file, storage and Browse and
    // Clear are fixed (_fileIdentityLocked).
    public bool IsFileLocked { get; }

    public bool CanChooseStorage => !IsFileLocked;

    public bool CanClear => !IsFileLocked && !string.IsNullOrWhiteSpace(FilePath);

    public string FileHelp =>
        IsFileLocked ? VersionTexts.LockedHelp
        : Storage switch
        {
            VersionStorage.ManagedCopy => VersionTexts.ManagedHelp,
            VersionStorage.LinkedFile => VersionTexts.LinkedHelp,
            _ => VersionTexts.MetadataHelp,
        };

    // The current version's box is ticked and fixed, in its own words.
    public bool IsCurrentAlready { get; }

    public bool CanChooseMakeCurrent => !IsCurrentAlready;

    public string MakeCurrentText => IsCurrentAlready ? VersionTexts.IsCurrentAlready : IsNew ? VersionTexts.MakeCurrentOnAdd : VersionTexts.MakeCurrentOnEdit;

    public string Provenance { get; }

    // The check that stopped Add Version, Save Changes or the page's Save,
    // beside its field; one at a time, as today's message boxes.
    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasLabelProblem))]
    private string _labelProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFileProblem))]
    private string _fileProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasStorageProblem))]
    private string _storageProblem = string.Empty;

    public bool HasLabelProblem => LabelProblem.Length > 0;

    public bool HasFileProblem => FileProblem.Length > 0;

    public bool HasStorageProblem => StorageProblem.Length > 0;

    // Something differs from what the editor opened with: the section's
    // pending input.
    public bool HasChanges => DateTyped.IsRefused || Now() != _atOpen;

    // Save would stop at it (Check): no label, a date that is none, or a file
    // with no storage chosen. The disk is not read at every key: a file that
    // is not there counts from the Save that found it so until another is
    // chosen.
    internal bool StopsSave => HasChanges
        && (string.IsNullOrWhiteSpace(Label) || DateTyped.IsRefused || (FilePathValue.Length > 0 && Storage == VersionStorage.MetadataOnly) || HasFileProblem);

    // The values Add Version and Save Changes give the core, as today's
    // window gave them (VersionLabel, VersionNotes, VersionFilePath,
    // IsManagedCopy, SubmissionId, DecisionId, RevisionRoundNumber,
    // MakeCurrentRequested, VersionDate).
    internal string LabelValue => Label.Trim();

    internal string NotesValue => Notes.Trim();

    internal string FilePathValue => FilePath.Trim();

    internal bool IsManagedCopyValue => Storage == VersionStorage.ManagedCopy && FilePathValue.Length > 0;

    internal Guid? SubmissionIdValue => SelectedSubmission.Id;

    internal Guid? DecisionIdValue => SelectedDecision.Id;

    internal int? RevisionRoundValue => TracksRevisionRound ? (int)Math.Clamp(RevisionRound ?? 1, 1, int.MaxValue) : null;

    internal bool MakeCurrentValue => MakeCurrent;

    // The date part chosen; a version's own time is kept while its day is
    // unchanged. A cleared box keeps the day the editor opened with.
    internal DateTime VersionDateValue
    {
        get
        {
            DateTime chosen = (DateTyped.Value ?? _atOpen.Date).Date;
            return _existingDate is DateTime existing && existing.Date == chosen ? existing : chosen;
        }
    }

    // Browse...: the system's picker, through the page (never a window
    // here); a file chosen is used as today's UseChosenFile uses it.
    [RelayCommand(CanExecute = nameof(CanBrowse))]
    private async Task BrowseAsync()
    {
        if (!CanBrowse())
        {
            return;
        }

        string? chosen = await _section.ChooseFileAsync();
        if (!string.IsNullOrWhiteSpace(chosen) && CanBrowse())
        {
            UseChosenFile(chosen);
        }
    }

    // What a chosen file does: the path, a blank label takes the file's name
    // without its extension, and metadata only becomes a Library copy.
    public void UseChosenFile(string path)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        if (IsFileLocked)
        {
            return;
        }

        FilePath = path;
        if (string.IsNullOrWhiteSpace(Label))
        {
            Label = Path.GetFileNameWithoutExtension(path);
        }

        if (Storage == VersionStorage.MetadataOnly)
        {
            Storage = VersionStorage.ManagedCopy;
        }
    }

    [RelayCommand(CanExecute = nameof(CanClear))]
    private void Clear()
    {
        if (!CanClear)
        {
            return;
        }

        FilePath = string.Empty;
        Storage = VersionStorage.MetadataOnly;
    }

    // Add Version or Save Changes.
    [RelayCommand(CanExecute = nameof(CanFinish))]
    private void Finish() => _section.Finish(this);

    [RelayCommand]
    private void Cancel() => _section.CancelEditor(this);

    // Today's checks, in their order (SaveVersion): a label; a date, where
    // text that is none was typed (a draft takes the date before it, so that
    // a half-typed one keeps nothing else out of the draft); a file chosen
    // that is not there (a path the version already had may be missing); a
    // storage for a file. An empty path becomes metadata only, as today, when
    // the check may change the editor (fix false for a draft).
    internal FieldProblem? Check(bool fix, bool forDraft = false)
    {
        if (string.IsNullOrWhiteSpace(Label))
        {
            return new FieldProblem(VersionsSection.LabelField, VersionTexts.LabelRequired);
        }

        if (!forDraft && DateTyped.IsRefused)
        {
            return new FieldProblem(VersionsSection.DateField, DateTyped.Message);
        }

        string path = FilePathValue;
        bool changed = IsNew || !string.Equals(_existingPath, path, StringComparison.OrdinalIgnoreCase);
        if (path.Length > 0 && changed && !File.Exists(path))
        {
            return new FieldProblem(VersionsSection.FileField, VersionTexts.ChosenFileNotFound + Environment.NewLine + Environment.NewLine + path);
        }

        if (path.Length == 0)
        {
            if (fix)
            {
                Storage = VersionStorage.MetadataOnly;
            }
        }
        else if (Storage == VersionStorage.MetadataOnly)
        {
            return new FieldProblem(VersionsSection.StorageField, VersionTexts.ChooseStorage);
        }

        return null;
    }

    // Shows a check's words beside its field, and only there.
    internal void ShowProblem(FieldProblem? problem)
    {
        LabelProblem = problem?.Field == VersionsSection.LabelField ? problem.Message : string.Empty;
        if (problem?.Field == VersionsSection.DateField)
        {
            DateTyped.ShowProblem();
        }
        else
        {
            DateTyped.HideProblem();
        }

        FileProblem = problem?.Field == VersionsSection.FileField ? problem.Message : string.Empty;
        StorageProblem = problem?.Field == VersionsSection.StorageField ? problem.Message : string.Empty;
    }

    internal void NotifyCommands()
    {
        BrowseCommand.NotifyCanExecuteChanged();
        ClearCommand.NotifyCanExecuteChanged();
        FinishCommand.NotifyCanExecuteChanged();
    }

    private bool CanBrowse() => !IsFileLocked && _section.CanChange;

    private bool CanFinish() => _section.CanChange;

    private void Choose(bool chosen, VersionStorage storage)
    {
        if (chosen && !IsFileLocked)
        {
            Storage = storage;
        }
    }

    // Choosing a submission clears a decision of another submission; choosing
    // a decision chooses its submission (SubmissionChanged, DecisionChanged).
    partial void OnSelectedSubmissionChanged(VersionLink value)
    {
        if (_linking || SelectedDecision.Id is null || SelectedDecision.SubmissionId == value.Id)
        {
            return;
        }

        _linking = true;
        SelectedDecision = Decisions[0];
        _linking = false;
    }

    partial void OnSelectedDecisionChanged(VersionLink value)
    {
        if (_linking || value.Id is null || value.SubmissionId is null)
        {
            return;
        }

        _linking = true;
        SelectedSubmission = Submissions.FirstOrDefault(link => link.Id == value.SubmissionId) ?? Submissions[0];
        _linking = false;
    }

    partial void OnLabelChanged(string value) => LabelProblem = string.Empty;

    partial void OnFilePathChanged(string value) => FileProblem = string.Empty;

    partial void OnStorageChanged(VersionStorage value) => StorageProblem = string.Empty;

    private void OnChanged(object? sender, PropertyChangedEventArgs e) => _section.NoteEditorChanged();

    private Values Now() => new(
        Label, DateTyped.Value ?? DateTime.MinValue, FilePath, Storage, SelectedSubmission.Id, SelectedDecision.Id,
        TracksRevisionRound, TracksRevisionRound ? RevisionRound : null, MakeCurrent, Notes);

    // The Submission and Decision lists (PopulateAssociations,
    // EnsureHistoricalAssociationOptions): None, the submissions by date then
    // journal, each one's decisions, and a link the version names that the
    // record no longer has.
    private static (IReadOnlyList<VersionLink> Submissions, IReadOnlyList<VersionLink> Decisions) Links(Manuscript working, ManuscriptVersion? existing)
    {
        List<VersionLink> submissions = [new VersionLink(null, null, VersionTexts.None)];
        List<VersionLink> decisions = [new VersionLink(null, null, VersionTexts.None)];
        IEnumerable<JournalSubmission> sorted = (working.Submissions ?? [])
            .Where(submission => submission is not null)
            .OrderBy(submission => submission.SubmittedDate.Date)
            .ThenBy(submission => submission.JournalName, StringComparer.CurrentCultureIgnoreCase);
        foreach (JournalSubmission submission in sorted)
        {
            string journal = VersionTexts.JournalOf(submission);
            submissions.Add(new VersionLink(submission.Id, submission.Id, VersionTexts.ShortDate(submission.SubmittedDate) + " — " + journal));
            foreach (EditorialDecisionEvent decision in (submission.Decisions ?? []).Where(decision => decision is not null))
            {
                decisions.Add(new VersionLink(decision.Id, submission.Id, VersionTexts.ShortDate(decision.DecisionDate) + " — " + VersionTexts.Decision(decision.Decision) + " — " + journal));
            }
        }

        if (existing?.SubmissionId is Guid lostSubmission && !submissions.Any(link => link.Id == lostSubmission))
        {
            submissions.Add(new VersionLink(lostSubmission, lostSubmission, VersionTexts.UnresolvedSubmission));
        }

        if (existing?.DecisionId is Guid lostDecision && !decisions.Any(link => link.Id == lostDecision))
        {
            decisions.Add(new VersionLink(lostDecision, existing.SubmissionId, VersionTexts.UnresolvedDecision));
        }

        return (submissions, decisions);
    }

    private sealed record Values(
        string Label, DateTime Date, string FilePath, VersionStorage Storage, Guid? Submission, Guid? Decision,
        bool TracksRound, decimal? Round, bool MakeCurrent, string Notes);
}
