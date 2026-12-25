using System.Collections.ObjectModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using PaperRoute.ViewModels.ManuscriptPage;

namespace PaperRoute.ViewModels.Shared;

// One journal of the chooser's list: the Journal Library record's id, its
// name as today's list writes it (JournalRecord.DisplayName: "★ " for a
// favourite, "[Watch list] " for the watch list) and its publisher. A row
// holds the id, never the record, because the working copy's library is a
// new object graph after a load, a discard and a save.
public sealed record JournalChoice(Guid Id, string Name, string Publisher)
{
    public bool HasPublisher => Publisher.Length > 0;

    // What a screen reader reads for the row: the name, then the publisher.
    public string AccessibleName => HasPublisher ? Name + ", " + Publisher : Name;

    public override string ToString() => AccessibleName;
}

// The Journal Library chooser (build 9's design, J1; target map row 72, 5b):
// today's Choose Journal window (JournalPickerForm.vb) as a panel under the
// journal field itself, with today's Manage Journals reduced to an inline
// "Add a journal" form (map row 73, 5e). Favourites come first, then the
// watch list, then the rest by name; the search finds a journal by its name,
// its publisher (today's two) or an ISSN. A journal added here joins the
// working copy's delta (WorkingCopy.EditLibrary), so it waits for the page's
// Save and Discard drops it (the design's question 1, answer (a)); it is then
// chosen at once. An empty Journal Library shows the form at once, where
// today's window opened Manage Journals first (ManuscriptLinksForm.vb:628-633).
//
// The one entry point is Over(copy, whyOff, choose, waits): the working copy
// whose library it lists and adds to, the line that says why writing is off
// now (empty when it may write), what choosing a journal writes, and why the
// closed chooser waits (an editor of its page is open). The target
// journal row passes WorkingCopy.ChooseTargetJournal; the submission editor
// and the readiness checklist pass their own. Its view is
// Desktop/Shared/JournalChooserView, shown under the field while IsOpen.
//
// Everything that writes is off, never hidden, while whyOff gives a line:
// Open, Choose and Add check it when asked and again when they run. The
// chooser closes itself when the working copy is loaded, discarded or saved
// (its Token changes), as every editor of the page does.
public sealed partial class JournalChooserViewModel : ObservableObject
{
    // The field's button (build 9's design 6).
    public const string OpenText = "Choose from the Journal Library";

    // Today's window's names (JournalPickerForm.vb:46-160).
    public const string SearchName = "Search journals";

    public const string SearchPlaceholder = "Search journals...";

    public const string ListName = "Journals";

    public const string ChooseText = "Choose";

    public const string CancelText = "Cancel";

    // Today's notice for Choose with no journal selected (:277), here the
    // off Choose button's reason.
    public const string SelectFirst = "Select a journal first.";

    // The empty states (map row 72, E: today's list is blank).
    public const string EmptyLibraryLine = "The Journal Library has no journals yet. Add one below.";

    public const string NoMatchLine = "No journals match the search.";

    // The inline form (map row 73): today's Edit journal labels
    // (JournalEditForm.vb:308-330) for the three fields it keeps.
    public const string AddText = "Add a journal";

    public const string NameLabel = "Journal name";

    public const string IssnsLabel = "ISSNs";

    public const string PortalLabel = "Submission portal";

    public const string AddButtonText = "Add";

    // Today's checks of a new journal (JournalEditForm.vb:1073-1144), in
    // today's order and words, each shown under its field.
    public const string NameRequired = "Enter a journal name.";

    public const string PortalInvalid = "Submission portal must be a valid http:// or https:// address.";

    // The fields of the form, as FieldProblem names them.
    public const string NameField = "JournalName";

    public const string IssnsField = "JournalIssns";

    public const string PortalField = "JournalPortal";

    private readonly WorkingCopy _copy;
    private readonly Func<string> _whyOff;
    private readonly Func<JournalRecord, bool> _choose;
    private readonly Func<string>? _waits;

    // The working copy's Token when the chooser opened.
    private int _token;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChooseHint))]
    [NotifyPropertyChangedFor(nameof(HasFormInput))]
    [NotifyPropertyChangedFor(nameof(OpenHint))]
    [NotifyCanExecuteChangedFor(nameof(OpenCommand))]
    [NotifyCanExecuteChangedFor(nameof(ChooseCommand))]
    private bool _isOpen;

    [ObservableProperty]
    private string _searchText = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ChooseHint))]
    [NotifyCanExecuteChangedFor(nameof(ChooseCommand))]
    private JournalChoice? _selectedMatch;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFormInput))]
    private bool _isAdding;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFormInput))]
    private string _newName = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFormInput))]
    private string _newIssns = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasFormInput))]
    private string _newPortal = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameProblem))]
    [NotifyPropertyChangedFor(nameof(HasNameProblem))]
    [NotifyPropertyChangedFor(nameof(IssnsProblem))]
    [NotifyPropertyChangedFor(nameof(HasIssnsProblem))]
    [NotifyPropertyChangedFor(nameof(PortalProblem))]
    [NotifyPropertyChangedFor(nameof(HasPortalProblem))]
    private FieldProblem? _addProblem;

    private JournalChooserViewModel(WorkingCopy copy, Func<string> whyOff, Func<JournalRecord, bool> choose, Func<string>? waits)
    {
        _copy = copy;
        _whyOff = whyOff;
        _choose = choose;
        _waits = waits;
        _token = copy.Token;
        copy.Changed += OnCopyChanged;
    }

    // The chooser closed: after a choice, an add, Cancel or Esc. The view
    // gives the keyboard back to the field's button.
    public event EventHandler? Closed;

    // Add stopped on a problem: the view focuses its field.
    public event EventHandler<FieldProblem>? ProblemFocusRequested;

    // The list, in today's order, filtered by the search.
    public ObservableCollection<JournalChoice> Matches { get; } = [];

    // Under the list: the empty library's line or the no-match line.
    public string ListLine =>
        !LibraryJournals().Any() ? EmptyLibraryLine
        : Matches.Count == 0 ? NoMatchLine
        : string.Empty;

    public bool HasListLine => ListLine.Length > 0;

    // The Journal Library holds no journal: the form shows at once, under
    // EmptyLibraryLine.
    public bool IsLibraryEmpty => !LibraryJournals().Any();

    // Why writing is off now: the host's line, empty when it may write.
    public string WhyOff => _whyOff() ?? string.Empty;

    public bool MayWrite => WhyOff.Length == 0;

    // Why the field's button is off: the host's line, or, while the chooser
    // is closed, the editor of the page that is finished first.
    public string OpenHint => !MayWrite ? WhyOff : IsOpen ? string.Empty : _waits?.Invoke() ?? string.Empty;

    private bool CanOpen => OpenHint.Length == 0;

    // The off Choose button's reason, or none.
    public string ChooseHint => !MayWrite ? WhyOff : SelectedMatch is null ? SelectFirst : string.Empty;

    public string NameProblem => ProblemOf(NameField);

    public bool HasNameProblem => NameProblem.Length > 0;

    public string IssnsProblem => ProblemOf(IssnsField);

    public bool HasIssnsProblem => IssnsProblem.Length > 0;

    public string PortalProblem => ProblemOf(PortalField);

    public bool HasPortalProblem => PortalProblem.Length > 0;

    // The open "Add a journal" form holds typed text not added yet: today's
    // Edit journal window was modal, so it was finished or cancelled before
    // anything else on the page could be reached. The host counts it as
    // pending input.
    public bool HasFormInput =>
        IsOpen && IsAdding && new[] { NewName, NewIssns, NewPortal }.Any(text => !string.IsNullOrWhiteSpace(text));

    // The chooser over a working copy: its library is listed, a journal
    // added joins its delta, and choose writes the journal chosen. whyOff
    // says why writing is off now, empty when it may write; waits says why
    // the chooser does not open now, empty when it may.
    public static JournalChooserViewModel Over(WorkingCopy copy, Func<string> whyOff, Func<JournalRecord, bool> choose, Func<string>? waits = null)
    {
        ArgumentNullException.ThrowIfNull(copy);
        ArgumentNullException.ThrowIfNull(whyOff);
        ArgumentNullException.ThrowIfNull(choose);
        return new JournalChooserViewModel(copy, whyOff, choose, waits);
    }

    // The host's Save stopped on the form's typed text: the line goes under
    // the name, and the keyboard there when it is the first problem.
    public void ShowUnfinished(string message, bool focus)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        if (!HasFormInput)
        {
            return;
        }

        var problem = new FieldProblem(NameField, message);
        AddProblem = problem;
        if (focus)
        {
            ProblemFocusRequested?.Invoke(this, problem);
        }
    }

    // The host's state changed (read-only, a save, library work): the
    // commands and the reasons are read again.
    public void Refresh()
    {
        OnPropertyChanged(nameof(WhyOff));
        OnPropertyChanged(nameof(MayWrite));
        OnPropertyChanged(nameof(ChooseHint));
        OnPropertyChanged(nameof(OpenHint));
        OpenCommand.NotifyCanExecuteChanged();
        ChooseCommand.NotifyCanExecuteChanged();
        StartAddingCommand.NotifyCanExecuteChanged();
        AddCommand.NotifyCanExecuteChanged();
    }

    // The field's button: the chooser opens with an empty search, the whole
    // list, and nothing selected; over an empty library, at its form. Pressed
    // again while the form holds typed text, it gives the keyboard back there.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Open()
    {
        if (!CanOpen)
        {
            return;
        }

        if (HasFormInput)
        {
            ProblemFocusRequested?.Invoke(this, new FieldProblem(NameField, NameProblem));
            return;
        }

        _token = _copy.Token;
        SearchText = string.Empty;
        Filter();
        SelectedMatch = null;
        ClearForm();
        IsAdding = !LibraryJournals().Any();
        IsOpen = true;
    }

    // Cancel and Esc: the chooser closes, its form emptied, and nothing is
    // written.
    [RelayCommand]
    private void Close()
    {
        if (!IsOpen)
        {
            return;
        }

        Shut();
        Closed?.Invoke(this, EventArgs.Empty);
    }

    // Choose, Enter and a double-click on the list: the journal selected is
    // written as the host says, and the chooser closes.
    [RelayCommand(CanExecute = nameof(CanChoose))]
    private void Choose()
    {
        if (!CanChoose() || SelectedMatch is not { } match)
        {
            return;
        }

        if (LibraryJournals().FirstOrDefault(journal => journal.Id == match.Id) is not { } journal)
        {
            Filter();
            return;
        }

        if (_choose(journal))
        {
            Close();
        }
    }

    private bool CanChoose() => IsOpen && MayWrite && SelectedMatch is not null;

    // "Add a journal": the form, its name taken from the search typed.
    [RelayCommand(CanExecute = nameof(MayWrite))]
    private void StartAdding()
    {
        if (!MayWrite)
        {
            return;
        }

        ClearForm();
        NewName = SearchText.Trim();
        IsAdding = true;
    }

    // The form's Cancel: back to the list, or, over an empty library, the
    // chooser closes.
    [RelayCommand]
    private void CancelAdding()
    {
        ClearForm();
        if (!LibraryJournals().Any())
        {
            Close();
            return;
        }

        IsAdding = false;
    }

    // The form's Add: today's checks of a new journal, the first problem
    // shown under its field; then the journal joins the delta and is chosen.
    [RelayCommand(CanExecute = nameof(MayWrite))]
    private void Add()
    {
        if (!MayWrite || !IsAdding)
        {
            return;
        }

        if (Check() is { } problem)
        {
            AddProblem = problem;
            ProblemFocusRequested?.Invoke(this, problem);
            return;
        }

        AddProblem = null;
        var journal = new JournalRecord
        {
            Name = NewName.Trim(),
            Issns = IssnService.ParseList(NewIssns).Valid,
            SubmissionPortalUrl = NewPortal.Trim(),
        };
        if (!_copy.EditLibrary(delta => delta.Journals.Add(journal)))
        {
            return;
        }

        _choose(journal);
        Close();
    }

    // The first of today's checks that fails, or null.
    private FieldProblem? Check()
    {
        if (string.IsNullOrWhiteSpace(NewName))
        {
            return new FieldProblem(NameField, NameRequired);
        }

        (List<string> valid, List<string> invalid) = IssnService.ParseList(NewIssns);
        if (invalid.Count > 0)
        {
            return new FieldProblem(IssnsField, "\"" + invalid[0] + "\" isn't a valid ISSN. An ISSN has eight characters, such as 1932-6203, and the last one can be X.");
        }

        if (valid.Count > IssnService.MaximumPerJournal)
        {
            return new FieldProblem(IssnsField, "A journal can have at most " + IssnService.MaximumPerJournal.ToString(CultureInfo.CurrentCulture) + " ISSNs.");
        }

        return !string.IsNullOrWhiteSpace(NewPortal) && !UrlSafetyService.IsSafeHttpUrl(NewPortal)
            ? new FieldProblem(PortalField, PortalInvalid)
            : null;
    }

    partial void OnSearchTextChanged(string value) => Filter();

    // The list as today's RefreshList builds it (JournalPickerForm.vb:194-260):
    // the search on name or publisher, and an ISSN; favourites first, then
    // the watch list, then by name. The selection stays on its journal while
    // it is still listed.
    private void Filter()
    {
        string search = SearchText.Trim();
        JournalChoice[] found =
        [
            .. LibraryJournals()
                .Where(journal => search.Length == 0 || Finds(journal, search))
                .OrderByDescending(journal => journal.IsFavorite)
                .ThenByDescending(journal => journal.IsShortlisted)
                .ThenBy(journal => journal.Name ?? string.Empty, StringComparer.CurrentCultureIgnoreCase)
                .Select(journal => new JournalChoice(journal.Id, journal.DisplayName, (journal.Publisher ?? string.Empty).Trim())),
        ];
        Guid? selected = SelectedMatch?.Id;
        Matches.Clear();
        foreach (JournalChoice choice in found)
        {
            Matches.Add(choice);
        }

        SelectedMatch = Matches.FirstOrDefault(choice => choice.Id == selected);
        OnPropertyChanged(nameof(ListLine));
        OnPropertyChanged(nameof(HasListLine));
        OnPropertyChanged(nameof(IsLibraryEmpty));
    }

    private static bool Finds(JournalRecord journal, string search) =>
        (journal.Name ?? string.Empty).Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
        (journal.Publisher ?? string.Empty).Contains(search, StringComparison.CurrentCultureIgnoreCase) ||
        (journal.Issns ?? []).Any(issn => issn is not null && issn.Contains(search, StringComparison.OrdinalIgnoreCase));

    private IEnumerable<JournalRecord> LibraryJournals() => (_copy.Library.Journals ?? []).OfType<JournalRecord>();

    private string ProblemOf(string field) => AddProblem is { } problem && problem.Field == field ? problem.Message : string.Empty;

    private void ClearForm()
    {
        NewName = string.Empty;
        NewIssns = string.Empty;
        NewPortal = string.Empty;
        AddProblem = null;
    }

    private void Shut()
    {
        IsOpen = false;
        IsAdding = false;
        ClearForm();
    }

    // A load, a discard or a save closes the chooser; any change reads the
    // list again (a journal added, a library read afresh) and the reasons.
    private void OnCopyChanged(object? sender, EventArgs e)
    {
        if (_token != _copy.Token)
        {
            _token = _copy.Token;
            if (IsOpen)
            {
                Shut();
            }
        }

        Filter();
        Refresh();
    }
}
