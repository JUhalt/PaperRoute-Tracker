using System.Collections.ObjectModel;
using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Library;

// The Library page's Authors & Affiliations view (#430; target map rows 5,
// 13, 66 and 67): today's AuthorLibraryForm as the Library shows it
// (Form1.Shell.vb:1544, 1625-1639), with its Authors and Affiliations tabs,
// and today's Add / Edit Author (AuthorEditForm.vb) and Add / Edit
// Affiliation (AffiliationEditForm.vb) windows as a panel beside each list
// instead of a dialog over it.
//
// What it keeps: the words, each list's order, the fields in their order,
// Save's checks in their order and words (AuthorsRules), the record Save
// writes, "This is me" taken from every other person when one is saved with
// it, Delete's in-use rules and words and its Yes/No question (default No),
// and each change written as it is made, as today's SaveLibrary wrote the
// library after each Add, Edit and Delete (AuthorLibraryForm.vb:1248-1271).
// The record just added or edited stays selected (RefreshLists, :402-516).
//
// What changes: the panel opens in place with Add Author or Add Affiliation,
// Edit or a double-click; while it holds unsaved edits the list, the other
// tab, the Library's views and Delete are off, as today's modal window held
// the form, and leaving the page offers Save or Discard. A save that did not
// go through takes its change back from the library, as the session's
// contract asks (ILibrarySession.SaveAuthorLibraryAsync), and keeps the
// panel's edits so Save can be chosen again; the line says why. The in-use
// notices and the save's lines are lines in the window, not boxes (the
// target map's section 6, rows 64, 66 and 68). The rows also show each
// person's ORCID iD, affiliations and manuscripts, and each affiliation's
// manuscript authors. Each showing of the view begins as today's new window
// did: the Authors tab, nothing selected, no panel open.
//
// ORCID... (the public-profile import, LIBORCID) is this class's other part
// (AuthorsAffiliationsViewModel.Orcid.cs): a Stage panel in the Authors
// panel's place, opened by its button beside Edit.
public sealed partial class AuthorsAffiliationsViewModel : ObservableObject
{
    // Today's intro (AuthorLibraryForm.vb:149-158).
    public const string Intro = "Create reusable people and affiliations here. Manuscripts reference these records without changing the original legacy co-author text. ORCID can optionally read public profile metadata after you select an author.";

    // The tabs (:224, 319) and the lists' names (:251-253, 346-348).
    public const string AuthorsTabName = "Authors";
    public const string AffiliationsTabName = "Affiliations";
    public const string AuthorsListName = "Authors";
    public const string AffiliationsListName = "Affiliations";

    // Today's empty hints (:64-65).
    public const string AuthorsEmpty = "No reusable authors yet. Add Author creates a person you can add to any manuscript; ORCID... can then read their public profile.";
    public const string AffiliationsEmpty = "No affiliations yet. Add Affiliation records an institution once, for every author who shares it.";

    // The buttons (:266-288, 361-377).
    public const string AddAuthorText = "Add Author";
    public const string AddAffiliationText = "Add Affiliation";
    public const string EditText = "Edit";
    public const string DeleteText = "Delete";
    public const string SaveText = "Save";
    public const string CancelText = "Cancel";

    // The panels' headings: today's window titles (AuthorEditForm.vb:41-46,
    // AffiliationEditForm.vb:48-52).
    public const string AddAuthorHeading = "Add Author";
    public const string EditAuthorHeading = "Edit Author";
    public const string AddAffiliationHeading = "Add Affiliation";
    public const string EditAffiliationHeading = "Edit Affiliation";

    // A panel with nothing open says how to open it.
    public const string AuthorNothing = "Choose Add Author, or select an author and choose Edit.";
    public const string AffiliationNothing = "Choose Add Affiliation, or select an affiliation and choose Edit.";

    // Delete's question (:909-918, 1058-1067).
    public const string DeleteAuthorCaption = "Delete Author";
    public const string DeleteAffiliationCaption = "Delete Affiliation";
    public const string YesChoice = "_Yes";
    public const string NoChoice = "_No";

    // An author library the load could not read is never written over.
    public const string UnreadableLine = "PaperRoute could not read the author library, so authors and affiliations cannot be changed here.";

    // The notice a leave with unsaved changes shows, and its two buttons.
    public const string UnsavedNoticeKey = "Library.Authors.Unsaved";
    public const string UnsavedNotice = "Your changes in Authors & Affiliations are not saved. Save them, or discard them, before you leave the Library.";
    public const string DiscardText = "Discard";

    public const int AuthorsTab = 0;
    public const int AffiliationsTab = 1;

    private readonly ShellServices _services;

    private bool _listening;
    private bool _fillWhenFree;
    private bool _filling;
    private bool _unsavedShown;
    private bool _canSave;
    private Guid? _authorId;
    private Guid? _affiliationId;

    [ObservableProperty]
    private int _selectedTabIndex;

    [ObservableProperty]
    private ReusableAuthorRow? _selectedAuthor;

    [ObservableProperty]
    private ReusableAffiliationRow? _selectedAffiliation;

    // The Authors panel shows a person's fields; IsAddingAuthor: a new one's.
    [ObservableProperty]
    private bool _isAuthorOpen;

    [ObservableProperty]
    private bool _isAddingAuthor;

    [ObservableProperty]
    private bool _isAffiliationOpen;

    [ObservableProperty]
    private bool _isAddingAffiliation;

    // A save or a delete of this view's runs.
    [ObservableProperty]
    private bool _isSaving;

    // Fills so far; tests read it.
    [ObservableProperty]
    private int _fillCount;

    public AuthorsAffiliationsViewModel(ShellServices services)
    {
        ArgumentNullException.ThrowIfNull(services);
        _services = services;
        AuthorEditor.PropertyChanged += OnEditorChanged;
        AffiliationEditor.PropertyChanged += OnEditorChanged;
        SaveToolTip = "Save (" + services.ShortcutNames.Save + ")";
        CreateOrcid();
    }

    // Raised when Save stopped on a field (AuthorsRules' field names): the
    // view gives that box the keyboard, as today's Save focuses it.
    public event EventHandler<string>? ProblemShown;

    // Raised when a panel opened (AuthorsTab or AffiliationsTab): the view
    // puts the keyboard in its first box.
    public event EventHandler<int>? EditorOpened;

    // Raised when a panel closed after Save or Cancel: the view gives the
    // keyboard back to the list.
    public event EventHandler<int>? EditorClosed;

    public event EventHandler? CanSaveChanged;

    public ObservableCollection<ReusableAuthorRow> Authors { get; } = [];

    public ObservableCollection<ReusableAffiliationRow> Affiliations { get; } = [];

    public ReusableAuthorEditor AuthorEditor { get; } = new();

    public ReusableAffiliationEditor AffiliationEditor { get; } = new();

    public string SaveToolTip { get; }

    public bool IsReadable => _services.Session.AuthorLibrary is not null;

    // Why nothing can be changed now: an unreadable library, a library that
    // cannot be saved, or library work running.
    public string WhyNotLine => !IsReadable ? UnreadableLine : LibraryWrites.WhyNotNow(_services);

    public bool HasWhyNotLine => WhyNotLine.Length > 0;

    public bool MayChange => IsReadable && LibraryWrites.MayWriteNow(_services) && !IsSaving;

    // A panel holds edits not yet saved.
    public bool HoldsEdits => AuthorEditor.IsEdited || AffiliationEditor.IsEdited;

    // Each list takes input unless its panel holds edits or a save runs; each
    // tab may be chosen unless the other's panel holds edits.
    public bool IsAuthorListEnabled => !AuthorEditor.IsEdited && !IsSaving && !Stage.IsOpen;

    public bool IsAffiliationListEnabled => !AffiliationEditor.IsEdited && !IsSaving;

    public bool IsAuthorsTabEnabled => !AffiliationEditor.IsEdited && !IsSaving;

    public bool IsAffiliationsTabEnabled => !AuthorEditor.IsEdited && !IsSaving && !Stage.IsOpen;

    public string AuthorListLine => Authors.Count == 0 && IsReadable ? AuthorsEmpty : string.Empty;

    public bool HasAuthorListLine => AuthorListLine.Length > 0;

    public string AffiliationListLine => Affiliations.Count == 0 && IsReadable ? AffiliationsEmpty : string.Empty;

    public bool HasAffiliationListLine => AffiliationListLine.Length > 0;

    public string AuthorHeading => IsAddingAuthor ? AddAuthorHeading : EditAuthorHeading;

    public string AffiliationHeading => IsAddingAffiliation ? AddAffiliationHeading : EditAffiliationHeading;

    // Save may run on the tab shown: its panel is open, and the library may
    // be written now.
    public bool CanSave => _canSave;

    // Each showing of the view (LibraryViewModel): it listens to the library
    // while shown, and begins as today's new window did unless a panel still
    // holds edits the leave guard kept.
    public void Shown()
    {
        if (!_listening)
        {
            _services.Session.LibraryChanged += OnLibraryChanged;
            _services.Busy.PropertyChanged += OnBusyChanged;
            _services.Online.Changed += OnOnlineChanged;
            _listening = true;
        }

        if (!HoldsEdits && !Stage.IsOpen)
        {
            SelectedTabIndex = AuthorsTab;
            CloseAuthor();
            CloseAffiliation();
            _authorId = null;
            _affiliationId = null;
        }

        Stage.Shown();
        Fill();
    }

    public void Hidden()
    {
        _services.Session.LibraryChanged -= OnLibraryChanged;
        _services.Busy.PropertyChanged -= OnBusyChanged;
        _services.Online.Changed -= OnOnlineChanged;
        _listening = false;
        WithdrawUnsaved();
        Stage.Hidden();
    }

    // The leave guard: unsaved edits keep the page, and the notice offers
    // Save and Discard, as the Journals page does.
    public bool CanLeave()
    {
        if (!HoldsEdits)
        {
            return true;
        }

        _services.Interactions.Show(new StandingNotice(
            UnsavedNoticeKey,
            UnsavedNotice,
            NoticeKind.Warning,
            [new NoticeAction(SaveText, SaveCommand), new NoticeAction(DiscardText, DiscardCommand)]));
        _unsavedShown = true;
        return false;
    }

    // Save on the tab shown (Ctrl+S, and the leave notice's Save): the
    // panel that holds edits, else the open panel of the tab shown.
    [RelayCommand]
    private Task SaveAsync() =>
        AffiliationEditor.IsEdited || (!AuthorEditor.IsEdited && SelectedTabIndex == AffiliationsTab)
            ? SaveAffiliationAsync()
            : SaveAuthorAsync();

    // The leave notice's Discard: both panels close, their edits dropped.
    [RelayCommand]
    private void Discard()
    {
        CancelAuthor();
        CancelAffiliation();
    }

    // Add Author (AddAuthor, AuthorLibraryForm.vb:519-559): an empty panel.
    [RelayCommand(CanExecute = nameof(CanAddAuthor))]
    private void AddAuthor()
    {
        if (!CanAddAuthor())
        {
            return;
        }

        IsAddingAuthor = true;
        IsAuthorOpen = true;
        AuthorEditor.Load(new AuthorFields(), []);
        Refresh();
        EditorOpened?.Invoke(this, AuthorsTab);
    }

    private bool CanAddAuthor() => MayChange && IsAuthorListEnabled;

    // Edit, or a double-click on a row (EditSelectedAuthor, :562-621): the
    // panel shows the person selected; read only where nothing can be saved.
    [RelayCommand(CanExecute = nameof(CanEditAuthor))]
    private void EditAuthor()
    {
        if (!CanEditAuthor() || SelectedAuthorRecord() is not { } author)
        {
            return;
        }

        IsAddingAuthor = false;
        IsAuthorOpen = true;
        AuthorEditor.Load(AuthorsRules.FieldsOf(author), AffiliationsOf(author.Id));
        Refresh();
        EditorOpened?.Invoke(this, AuthorsTab);
    }

    private bool CanEditAuthor() => IsReadable && !_services.Busy.IsLibraryBusy && IsAuthorListEnabled && SelectedAuthor is not null;

    // Save (SaveAuthor, AuthorEditForm.vb:248-334, then AddAuthor or
    // EditSelectedAuthor): the first problem stops it under its field;
    // otherwise "This is me" is taken from everyone else when the person has
    // it, the record goes into the library and the library is saved, with
    // the save's line. A save that did not go through takes all of it back
    // and keeps the panel's edits.
    [RelayCommand(CanExecute = nameof(CanSaveAuthor))]
    private async Task SaveAuthorAsync()
    {
        if (!CanSaveAuthor() || _services.Session.AuthorLibrary is not { } library)
        {
            return;
        }

        AuthorFields fields = AuthorEditor.Fields;
        if (AuthorsRules.Check(fields) is { } problem)
        {
            AuthorEditor.Show(problem);
            ProblemShown?.Invoke(this, problem.Field);
            return;
        }

        AuthorEditor.Show(null);
        library.Authors ??= [];
        AuthorRecord? source = IsAddingAuthor ? null : SelectedAuthorRecord();
        if (!IsAddingAuthor && source is null)
        {
            return;
        }

        AuthorRecord written = AuthorsRules.Written(source, fields);
        List<AuthorRecord> wereMe = [.. library.Authors.Where(author => author is not null && author.IsMe)];
        if (written.IsMe)
        {
            foreach (AuthorRecord author in wereMe)
            {
                author.IsMe = false;
            }
        }

        int index = source is null ? -1 : library.Authors.FindIndex(author => author is not null && author.Id == source.Id);
        if (index >= 0)
        {
            library.Authors[index] = written;
        }
        else
        {
            library.Authors.Add(written);
        }

        bool saved = await SaveLibraryAsync(() =>
        {
            if (index >= 0)
            {
                library.Authors[index] = source!;
            }
            else
            {
                library.Authors.Remove(written);
            }

            foreach (AuthorRecord author in wereMe)
            {
                author.IsMe = true;
            }
        });
        if (saved)
        {
            _authorId = written.Id;
            CloseAuthor();
        }

        Fill();
        if (saved)
        {
            EditorClosed?.Invoke(this, AuthorsTab);
        }
    }

    private bool CanSaveAuthor() => MayChange && IsAuthorOpen;

    // Cancel, Esc and the leave notice's Discard: the panel closes and its
    // edits are dropped, as today's Cancel closed the window.
    [RelayCommand]
    private void CancelAuthor()
    {
        bool wasOpen = IsAuthorOpen;
        CloseAuthor();
        Refresh();
        if (wasOpen)
        {
            EditorClosed?.Invoke(this, AuthorsTab);
        }
    }

    // Delete (DeleteSelectedAuthor, :869-934): a person a manuscript names is
    // not deleted, and the line says so; else Yes deletes the person and
    // saves, No (the default) changes nothing.
    [RelayCommand(CanExecute = nameof(CanDeleteAuthor))]
    private async Task DeleteAuthorAsync()
    {
        if (!CanDeleteAuthor() || SelectedAuthorRecord() is not { } author || _services.Session.AuthorLibrary is not { } library)
        {
            return;
        }

        int usage = AuthorsRules.AuthorUsage(_services.Session.Manuscripts, author.Id);
        if (usage > 0)
        {
            _services.Interactions.Notice(AuthorsRules.AuthorInUse(author.DisplayName, usage));
            return;
        }

        int answer = await _services.Interactions.Dialogs.AskAsync(new WindowQuestion(DeleteAuthorCaption, AuthorsRules.DeleteAuthorQuestion(author.DisplayName), [YesChoice, NoChoice], 1, 1));
        if (answer != 0 || !CanDeleteAuthor() || !ReferenceEquals(_services.Session.AuthorLibrary, library))
        {
            return;
        }

        int index = library.Authors.IndexOf(author);
        if (index < 0)
        {
            return;
        }

        library.Authors.RemoveAt(index);
        if (await SaveLibraryAsync(() => library.Authors.Insert(index, author)))
        {
            _authorId = null;
            CloseAuthor();
        }

        Fill();
    }

    private bool CanDeleteAuthor() => MayChange && IsAuthorListEnabled && !IsAddingAuthor && SelectedAuthor is not null;

    // Add Affiliation (AddAffiliation, :937-965).
    [RelayCommand(CanExecute = nameof(CanAddAffiliation))]
    private void AddAffiliation()
    {
        if (!CanAddAffiliation())
        {
            return;
        }

        IsAddingAffiliation = true;
        IsAffiliationOpen = true;
        AffiliationEditor.Load(new AffiliationFields());
        Refresh();
        EditorOpened?.Invoke(this, AffiliationsTab);
    }

    private bool CanAddAffiliation() => MayChange && IsAffiliationListEnabled;

    // Edit, or a double-click (EditSelectedAffiliation, :968-1015).
    [RelayCommand(CanExecute = nameof(CanEditAffiliation))]
    private void EditAffiliation()
    {
        if (!CanEditAffiliation() || SelectedAffiliationRecord() is not { } affiliation)
        {
            return;
        }

        IsAddingAffiliation = false;
        IsAffiliationOpen = true;
        AffiliationEditor.Load(AuthorsRules.FieldsOf(affiliation));
        Refresh();
        EditorOpened?.Invoke(this, AffiliationsTab);
    }

    private bool CanEditAffiliation() => IsReadable && !_services.Busy.IsLibraryBusy && IsAffiliationListEnabled && SelectedAffiliation is not null;

    // Save (SaveAffiliation, AffiliationEditForm.vb:219-259, then
    // AddAffiliation or EditSelectedAffiliation).
    [RelayCommand(CanExecute = nameof(CanSaveAffiliation))]
    private async Task SaveAffiliationAsync()
    {
        if (!CanSaveAffiliation() || _services.Session.AuthorLibrary is not { } library)
        {
            return;
        }

        AffiliationFields fields = AffiliationEditor.Fields;
        if (AuthorsRules.Check(fields) is { } problem)
        {
            AffiliationEditor.Show(problem);
            ProblemShown?.Invoke(this, problem.Field);
            return;
        }

        AffiliationEditor.Show(null);
        library.Affiliations ??= [];
        AffiliationRecord? source = IsAddingAffiliation ? null : SelectedAffiliationRecord();
        if (!IsAddingAffiliation && source is null)
        {
            return;
        }

        AffiliationRecord written = AuthorsRules.Written(source, fields);
        int index = source is null ? -1 : library.Affiliations.FindIndex(affiliation => affiliation is not null && affiliation.Id == source.Id);
        if (index >= 0)
        {
            library.Affiliations[index] = written;
        }
        else
        {
            library.Affiliations.Add(written);
        }

        bool saved = await SaveLibraryAsync(() =>
        {
            if (index >= 0)
            {
                library.Affiliations[index] = source!;
            }
            else
            {
                library.Affiliations.Remove(written);
            }
        });
        if (saved)
        {
            _affiliationId = written.Id;
            CloseAffiliation();
        }

        Fill();
        if (saved)
        {
            EditorClosed?.Invoke(this, AffiliationsTab);
        }
    }

    private bool CanSaveAffiliation() => MayChange && IsAffiliationOpen;

    [RelayCommand]
    private void CancelAffiliation()
    {
        bool wasOpen = IsAffiliationOpen;
        CloseAffiliation();
        Refresh();
        if (wasOpen)
        {
            EditorClosed?.Invoke(this, AffiliationsTab);
        }
    }

    // Delete (DeleteSelectedAffiliation, :1018-1083): an affiliation a
    // manuscript author is assigned is not deleted, and the line says so.
    [RelayCommand(CanExecute = nameof(CanDeleteAffiliation))]
    private async Task DeleteAffiliationAsync()
    {
        if (!CanDeleteAffiliation() || SelectedAffiliationRecord() is not { } affiliation || _services.Session.AuthorLibrary is not { } library)
        {
            return;
        }

        int usage = AuthorsRules.AffiliationUsage(_services.Session.Manuscripts, affiliation.Id);
        if (usage > 0)
        {
            _services.Interactions.Notice(AuthorsRules.AffiliationInUse(affiliation.DisplayName, usage));
            return;
        }

        int answer = await _services.Interactions.Dialogs.AskAsync(new WindowQuestion(DeleteAffiliationCaption, AuthorsRules.DeleteAffiliationQuestion(affiliation.DisplayName), [YesChoice, NoChoice], 1, 1));
        if (answer != 0 || !CanDeleteAffiliation() || !ReferenceEquals(_services.Session.AuthorLibrary, library))
        {
            return;
        }

        int index = library.Affiliations.IndexOf(affiliation);
        if (index < 0)
        {
            return;
        }

        library.Affiliations.RemoveAt(index);
        if (await SaveLibraryAsync(() => library.Affiliations.Insert(index, affiliation)))
        {
            _affiliationId = null;
            CloseAffiliation();
        }

        Fill();
    }

    private bool CanDeleteAffiliation() => MayChange && IsAffiliationListEnabled && !IsAddingAffiliation && SelectedAffiliation is not null;

    // The library's save, with the save's line; the change taken back
    // unless it was saved.
    private async Task<bool> SaveLibraryAsync(Action undo)
    {
        IsSaving = true;
        Refresh();
        SaveOutcome outcome = SaveOutcome.Refused;
        try
        {
            outcome = await LibrarySaveReport.SaveAuthorLibraryAndReportAsync(_services.Session, _services.Interactions, CancellationToken.None);
        }
        finally
        {
            if (outcome.Kind != SaveOutcomeKind.Saved)
            {
                undo();
            }

            IsSaving = false;
        }

        return outcome.Kind == SaveOutcomeKind.Saved;
    }

    private void CloseAuthor()
    {
        IsAddingAuthor = false;
        IsAuthorOpen = false;
        AuthorEditor.Load(new AuthorFields(), []);
    }

    private void CloseAffiliation()
    {
        IsAddingAffiliation = false;
        IsAffiliationOpen = false;
        AffiliationEditor.Load(new AffiliationFields());
    }

    // Both lists read again from the session's author library and its
    // manuscripts, each selected record kept when it is still listed. While
    // library work runs nothing is read; the view fills once it ends.
    private void Fill()
    {
        if (_services.Busy.IsLibraryBusy || IsSaving)
        {
            _fillWhenFree = !IsSaving;
            Refresh();
            return;
        }

        _fillWhenFree = false;
        AuthorLibraryData? library = _services.Session.AuthorLibrary;
        IReadOnlyList<Manuscript> manuscripts = _services.Session.Manuscripts;
        List<AffiliationRecord> affiliations = [.. library?.Affiliations ?? []];
        _filling = true;
        try
        {
            Authors.Clear();
            foreach (AuthorRecord author in AuthorsRules.Ordered(library?.Authors ?? []))
            {
                Authors.Add(new ReusableAuthorRow(
                    author,
                    AuthorsRules.AffiliationsOf(manuscripts, affiliations, author.Id),
                    AuthorsRules.AuthorUsage(manuscripts, author.Id)));
            }

            Affiliations.Clear();
            foreach (AffiliationRecord affiliation in AuthorsRules.Ordered(affiliations))
            {
                Affiliations.Add(new ReusableAffiliationRow(affiliation, AuthorsRules.AffiliationUsage(manuscripts, affiliation.Id)));
            }

            SelectedAuthor = _authorId is Guid authorId ? Authors.FirstOrDefault(row => row.Id == authorId) : null;
            _authorId = SelectedAuthor?.Id ?? (AuthorEditor.IsEdited ? _authorId : null);
            SelectedAffiliation = _affiliationId is Guid affiliationId ? Affiliations.FirstOrDefault(row => row.Id == affiliationId) : null;
            _affiliationId = SelectedAffiliation?.Id ?? (AffiliationEditor.IsEdited ? _affiliationId : null);
        }
        finally
        {
            _filling = false;
        }

        FillCount++;
        Refresh();
    }

    // A row chosen in a list (a list takes no input while its panel holds
    // edits): an open panel that holds no edits closes, as Edit opens it
    // for the row chosen.
    partial void OnSelectedAuthorChanged(ReusableAuthorRow? value)
    {
        if (_filling)
        {
            return;
        }

        _authorId = value?.Id;
        if (IsAuthorOpen && !AuthorEditor.IsEdited)
        {
            CloseAuthor();
        }

        Refresh();
    }

    partial void OnSelectedAffiliationChanged(ReusableAffiliationRow? value)
    {
        if (_filling)
        {
            return;
        }

        _affiliationId = value?.Id;
        if (IsAffiliationOpen && !AffiliationEditor.IsEdited)
        {
            CloseAffiliation();
        }

        Refresh();
    }

    partial void OnSelectedTabIndexChanged(int value) => Refresh();

    private void OnEditorChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(ReusableAuthorEditor.IsEdited))
        {
            if (!HoldsEdits)
            {
                WithdrawUnsaved();
            }

            Refresh();
        }
    }

    private void OnLibraryChanged(object? sender, EventArgs e)
    {
        if (!IsSaving)
        {
            Fill();
        }
    }

    private void OnBusyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName != nameof(LibraryBusy.IsLibraryBusy))
        {
            return;
        }

        if (!_services.Busy.IsLibraryBusy && _fillWhenFree)
        {
            Fill();
        }
        else
        {
            Refresh();
        }
    }

    // Every state the view reads, and the commands' state, again.
    private void Refresh()
    {
        bool readOnly = !IsReadable || !LibraryWrites.MayWrite(_services.Session);
        AuthorEditor.IsReadOnly = readOnly;
        AffiliationEditor.IsReadOnly = readOnly;
        foreach (string name in (string[])[
            nameof(WhyNotLine), nameof(HasWhyNotLine), nameof(MayChange), nameof(IsReadable), nameof(HoldsEdits),
            nameof(IsAuthorListEnabled), nameof(IsAffiliationListEnabled), nameof(IsAuthorsTabEnabled), nameof(IsAffiliationsTabEnabled),
            nameof(AuthorListLine), nameof(HasAuthorListLine), nameof(AffiliationListLine), nameof(HasAffiliationListLine),
            nameof(AuthorHeading), nameof(AffiliationHeading)])
        {
            OnPropertyChanged(name);
        }

        AddAuthorCommand.NotifyCanExecuteChanged();
        EditAuthorCommand.NotifyCanExecuteChanged();
        SaveAuthorCommand.NotifyCanExecuteChanged();
        DeleteAuthorCommand.NotifyCanExecuteChanged();
        AddAffiliationCommand.NotifyCanExecuteChanged();
        EditAffiliationCommand.NotifyCanExecuteChanged();
        SaveAffiliationCommand.NotifyCanExecuteChanged();
        DeleteAffiliationCommand.NotifyCanExecuteChanged();
        RefreshOrcid();
        bool canSave = SelectedTabIndex == AffiliationsTab ? CanSaveAffiliation() : CanSaveAuthor();
        if (canSave != _canSave)
        {
            _canSave = canSave;
            OnPropertyChanged(nameof(CanSave));
            CanSaveChanged?.Invoke(this, EventArgs.Empty);
        }
    }

    private void WithdrawUnsaved()
    {
        if (_unsavedShown)
        {
            _unsavedShown = false;
            _services.Interactions.Withdraw(UnsavedNoticeKey);
        }
    }

    // The person and the affiliation selected, as the session's library
    // holds them now.
    private AuthorRecord? SelectedAuthorRecord() =>
        _authorId is Guid id ? (_services.Session.AuthorLibrary?.Authors ?? []).FirstOrDefault(author => author is not null && author.Id == id) : null;

    private AffiliationRecord? SelectedAffiliationRecord() =>
        _affiliationId is Guid id ? (_services.Session.AuthorLibrary?.Affiliations ?? []).FirstOrDefault(affiliation => affiliation is not null && affiliation.Id == id) : null;

    private IReadOnlyList<string> AffiliationsOf(Guid authorId) =>
        AuthorsRules.AffiliationsOf(_services.Session.Manuscripts, _services.Session.AuthorLibrary?.Affiliations ?? [], authorId);
}

// One row of the Authors list: the person as today's list shows them
// (AuthorRecord.ToString: the display name, and "  •  Me" for the person
// marked as me), and under it their ORCID iD, their affiliations and how
// many manuscripts name them.
public sealed record ReusableAuthorRow
{
    public ReusableAuthorRow(AuthorRecord author, IReadOnlyList<string> affiliations, int manuscripts)
    {
        ArgumentNullException.ThrowIfNull(author);
        ArgumentNullException.ThrowIfNull(affiliations);
        Id = author.Id;
        Text = author.ToString();
        Name = author.DisplayName;
        IsMe = author.IsMe;
        Orcid = author.Orcid ?? string.Empty;
        AffiliationsText = string.Join("; ", affiliations);
        Manuscripts = manuscripts;
        UsageText = AuthorsRules.ManuscriptsLine(manuscripts);
        Details = string.Join(" · ", new[] { Orcid.Length > 0 ? "ORCID iD " + Orcid : string.Empty, AffiliationsText, UsageText }.Where(part => part.Length > 0));
        AutomationName = Text + ", " + Details;
    }

    public Guid Id { get; }

    public string Text { get; }

    public string Name { get; }

    public bool IsMe { get; }

    public string Orcid { get; }

    public string AffiliationsText { get; }

    public int Manuscripts { get; }

    public string UsageText { get; }

    public string Details { get; }

    public string AutomationName { get; }
}

// One row of the Affiliations list: its display name as today's list shows
// it (department, institution, place), and how many manuscript authors are
// assigned it.
public sealed record ReusableAffiliationRow
{
    public ReusableAffiliationRow(AffiliationRecord affiliation, int manuscriptAuthors)
    {
        ArgumentNullException.ThrowIfNull(affiliation);
        Id = affiliation.Id;
        Text = affiliation.DisplayName;
        ManuscriptAuthors = manuscriptAuthors;
        Details = AuthorsRules.ManuscriptAuthorsLine(manuscriptAuthors);
        AutomationName = Text + ", " + Details;
    }

    public Guid Id { get; }

    public string Text { get; }

    public int ManuscriptAuthors { get; }

    public string Details { get; }

    public string AutomationName { get; }
}
