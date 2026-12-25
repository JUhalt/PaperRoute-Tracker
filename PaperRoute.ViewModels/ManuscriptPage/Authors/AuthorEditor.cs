using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Authors;

// A person in the picker: today's combo box item, the person's
// AuthorRecord.ToString ("<name>  •  Me" for the person who is me).
public sealed record PersonChoice(Guid Id, string Text)
{
    public override string ToString() => Text;
}

// An affiliation in the editor's checklist, by its display name.
public sealed partial class AffiliationChoice : ObservableObject
{
    private readonly AuthorEditor _editor;

    [ObservableProperty]
    private bool _isChecked;

    internal AffiliationChoice(AuthorEditor editor, Guid id, string text, bool isChecked)
    {
        _editor = editor;
        Id = id;
        Text = text;
        _isChecked = isChecked;
    }

    public Guid Id { get; }

    public string Text { get; }

    partial void OnIsCheckedChanged(bool value) => _editor.AffiliationTicked();
}

// The expanded editor under an author row (A1a, A1b; D11), in place of
// today's Add / Edit Author window (ManuscriptAuthorForm.vb): the person,
// the affiliations for this manuscript, and Corresponding author. On a row
// of the working copy each change is written at once through the edit door;
// on the pending row they wait until a person is chosen, when the row joins.
// Done (and Enter) closes it, writing the affiliations as the list holds
// them, so one no longer in the library is dropped as today's Save drops it
// (ManuscriptAuthorForm.vb:458-475); Cancel (and Esc) puts back the row and
// every row's Corresponding flag as they were when it opened, and takes out
// a row added in this edit. New person... and New affiliation... make a
// library record in place (A1b), held in the working copy's delta until
// Save.
public sealed partial class AuthorEditor : ObservableObject
{
    // Today's texts (ManuscriptAuthorForm.vb:186-188, 3229; AddStructuredAuthor).
    public const string AffiliationsHint = "Affiliations are manuscript-specific assignments.";

    public const string EveryoneAssigned = "Every author in the reusable library is already assigned to this manuscript.";

    // Today Add Author opens Manage Library on an empty library
    // (EditManuscriptForm.vb:3194-3205); here the editor says so and offers
    // New person..., which it opens.
    public const string EmptyLibrary = "The reusable author library has no people yet. New person... adds someone to it.";

    public const string NoAffiliations = "The reusable library has no affiliations yet.";

    private readonly AuthorsSection _section;

    // Every row's Corresponding flag, in order, and the row itself, as they
    // were when the editor opened: what Cancel puts back.
    private readonly IReadOnlyList<bool> _flagsAtOpen;
    private readonly ManuscriptAuthor? _rowAtOpen;
    private readonly AuthorKey? _keyAtOpen;

    private PersonChoice? _selectedPerson;
    private bool _isCorresponding;
    private bool _loading;
    private bool _doneWithoutPerson;
    private bool _doneWithForm;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAddingPerson))]
    private NewPersonForm? _newPerson;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsAddingAffiliation))]
    private NewAffiliationForm? _newAffiliation;

    internal AuthorEditor(AuthorsSection section, AuthorRow row, IReadOnlyList<bool> flagsAtOpen, ManuscriptAuthor? rowAtOpen)
    {
        _section = section;
        Row = row;
        _flagsAtOpen = flagsAtOpen;
        _rowAtOpen = rowAtOpen;
        _keyAtOpen = row.Key;
        _loading = true;
        try
        {
            Refresh();
            if (rowAtOpen is not null)
            {
                _selectedPerson = People.FirstOrDefault(choice => choice.Id == rowAtOpen.AuthorId);
                _isCorresponding = rowAtOpen.IsCorrespondingAuthor;
                foreach (AffiliationChoice choice in Affiliations)
                {
                    choice.IsChecked = (rowAtOpen.AffiliationIds ?? []).Contains(choice.Id);
                }
            }
        }
        finally
        {
            _loading = false;
        }
    }

    public AuthorRow Row { get; }

    // The row was added with Add Author in this edit: Cancel takes it out.
    public bool IsAdded => _rowAtOpen is null;

    // The people the picker offers: the library's, by name, without those
    // already on the manuscript but this row's own (ManuscriptAuthorForm.vb:299-333).
    public ObservableCollection<PersonChoice> People { get; } = [];

    // The library's affiliations, by name (ManuscriptAuthorForm.vb:335-349).
    public ObservableCollection<AffiliationChoice> Affiliations { get; } = [];

    public bool HasPeople => People.Count > 0;

    public bool HasAffiliations => Affiliations.Count > 0;

    // The library has no one in it, or everyone in it is on the manuscript.
    public string PeopleMessage =>
        HasPeople ? string.Empty
        : (_section.Library.Authors ?? []).Any(item => item is not null) ? EveryoneAssigned
        : EmptyLibrary;

    public bool HasPeopleMessage => PeopleMessage.Length > 0;

    public bool IsAddingPerson => NewPerson is not null;

    public bool IsAddingAffiliation => NewAffiliation is not null;

    // The person chosen. Choosing one writes the row (a pending row joins
    // the working copy); a choice the working copy refuses is put back.
    public PersonChoice? SelectedPerson
    {
        get => _selectedPerson;
        set
        {
            if (value is null || value == _selectedPerson || _loading)
            {
                if (_loading)
                {
                    _selectedPerson = value;
                }

                return;
            }

            PersonChoice? before = _selectedPerson;
            _selectedPerson = value;
            if (_section.ChoosePerson(this, value.Id))
            {
                _doneWithoutPerson = false;
                RaiseProblem();
            }
            else
            {
                _selectedPerson = before;
            }

            OnPropertyChanged();
        }
    }

    // Corresponding author: ticking it clears every other row's flag at once
    // (EditManuscriptForm.vb:3332-3355; D: at most one).
    public bool IsCorresponding
    {
        get => _isCorresponding;
        set
        {
            if (value == _isCorresponding)
            {
                return;
            }

            bool before = _isCorresponding;
            _isCorresponding = value;
            if (!_loading && !_section.WriteCorresponding(this))
            {
                _isCorresponding = before;
            }

            OnPropertyChanged();
        }
    }

    // Why the row cannot close: no person was chosen (Done, or Save's step 5).
    public string PersonProblem =>
        Row.IsPending && (_doneWithoutPerson || _section.SaveStoppedOnPerson) ? AuthorsSection.PersonRequired : string.Empty;

    public bool HasPersonProblem => PersonProblem.Length > 0;

    // The checked affiliations, in the list's order, as today's checked
    // items are (ManuscriptAuthorForm.vb:458-475).
    internal List<Guid> CheckedIds() => [.. Affiliations.Where(choice => choice.IsChecked).Select(choice => choice.Id)];

    // Anything chosen on a pending row: a blank one is dropped at Save.
    internal bool HasContent => IsCorresponding || Affiliations.Any(choice => choice.IsChecked);

    // Something typed in New person or New affiliation and not added yet.
    internal bool HasFormInput => NewPerson?.HasInput == true || NewAffiliation?.HasInput == true;

    // What Save says beside the form that holds typed text.
    internal string FormUnfinished => NewPerson?.HasInput == true ? NewPersonForm.Unfinished : NewAffiliationForm.Unfinished;

    // Save, or Done, stopped on the form's typed text.
    internal bool SaveStoppedOnForm => _doneWithForm || _section.SaveStoppedOnForm;

    // Why New person... and New affiliation... are off: the other form holds
    // typed text, which opening this one would drop.
    public string NewPersonHint => NewAffiliation?.HasInput == true ? NewAffiliationForm.Unfinished : string.Empty;

    public string NewAffiliationHint => NewPerson?.HasInput == true ? NewPersonForm.Unfinished : string.Empty;

    internal IReadOnlyList<bool> FlagsAtOpen => _flagsAtOpen;

    internal ManuscriptAuthor? RowAtOpen => _rowAtOpen;

    internal AuthorKey? KeyAtOpen => _keyAtOpen;

    // The people and affiliations as the library and the working copy now
    // hold them; what is chosen and ticked stays.
    internal void Refresh()
    {
        AuthorLibraryData library = _section.Library;
        HashSet<Guid> taken = _section.PeopleOnTheManuscriptBut(Row);
        List<PersonChoice> people = [.. (library.Authors ?? [])
            .OfType<AuthorRecord>()
            .Where(person => !taken.Contains(person.Id))
            .OrderBy(person => person.DisplayName, StringComparer.CurrentCultureIgnoreCase)
            .Select(person => new PersonChoice(person.Id, person.ToString()))];
        SyncInto(People, people, (a, b) => a == b);

        List<AffiliationRecord> affiliations = [.. (library.Affiliations ?? [])
            .OfType<AffiliationRecord>()
            .OrderBy(item => item.DisplayName, StringComparer.CurrentCultureIgnoreCase)];
        Dictionary<Guid, AffiliationChoice> held = Affiliations.ToDictionary(choice => choice.Id);
        List<AffiliationChoice> wanted = [.. affiliations.Select(item =>
            held.TryGetValue(item.Id, out AffiliationChoice? kept) && kept.Text == item.DisplayName ? kept : new AffiliationChoice(this, item.Id, item.DisplayName, kept?.IsChecked == true))];
        SyncInto(Affiliations, wanted, ReferenceEquals);

        if (_selectedPerson is not null)
        {
            _selectedPerson = People.FirstOrDefault(choice => choice.Id == _selectedPerson.Id) ?? _selectedPerson;
        }

        OnPropertyChanged(nameof(HasPeople));
        OnPropertyChanged(nameof(HasAffiliations));
        OnPropertyChanged(nameof(PeopleMessage));
        OnPropertyChanged(nameof(HasPeopleMessage));
        OnPropertyChanged(nameof(SelectedPerson));
    }

    internal void RaiseProblem()
    {
        OnPropertyChanged(nameof(PersonProblem));
        OnPropertyChanged(nameof(HasPersonProblem));
        NewPerson?.RaiseProblem();
        NewAffiliation?.RaiseProblem();
    }

    // A form's typing began or emptied: the section's pending input follows.
    internal void FormInputChanged()
    {
        _section.NotePendingInput();
        OnPropertyChanged(nameof(NewPersonHint));
        OnPropertyChanged(nameof(NewAffiliationHint));
        StartNewPersonCommand.NotifyCanExecuteChanged();
        StartNewAffiliationCommand.NotifyCanExecuteChanged();
    }

    partial void OnNewPersonChanged(NewPersonForm? value) => FormChanged();

    partial void OnNewAffiliationChanged(NewAffiliationForm? value) => FormChanged();

    private void FormChanged()
    {
        _doneWithForm = false;
        FormInputChanged();
    }

    internal void NotifyCommands()
    {
        DoneCommand.NotifyCanExecuteChanged();
        CancelCommand.NotifyCanExecuteChanged();
        StartNewPersonCommand.NotifyCanExecuteChanged();
        StartNewAffiliationCommand.NotifyCanExecuteChanged();
        NewPerson?.AddCommand.NotifyCanExecuteChanged();
        NewAffiliation?.AddCommand.NotifyCanExecuteChanged();
    }

    internal void AffiliationTicked()
    {
        if (!_loading)
        {
            _section.WriteAffiliations(this);
        }
    }

    // A person made in place (A1b) is chosen for the row.
    internal bool AddPerson(AuthorRecord person)
    {
        if (!_section.AddPerson(person))
        {
            return false;
        }

        NewPerson = null;
        SelectedPerson = People.FirstOrDefault(choice => choice.Id == person.Id);
        _section.RequestFocus(Row, AuthorFocus.Person);
        return true;
    }

    // An affiliation made in place is ticked for the row.
    internal bool AddAffiliation(AffiliationRecord affiliation)
    {
        if (!_section.AddAffiliation(affiliation))
        {
            return false;
        }

        NewAffiliation = null;
        AffiliationChoice? added = Affiliations.FirstOrDefault(choice => choice.Id == affiliation.Id);
        if (added is not null)
        {
            added.IsChecked = true;
        }

        _section.RequestFocus(Row, AuthorFocus.Affiliations);
        return true;
    }

    // A form's Cancel (and Esc in it): the form closes, and the keyboard goes
    // back to the button that opened it.
    internal void CloseForm(AuthorFocus focus)
    {
        NewPerson = null;
        NewAffiliation = null;
        _section.RequestFocus(Row, focus);
    }

    internal void FocusForm(AuthorFocus focus) => _section.RequestFocus(Row, focus);

    internal bool CanAct() => _section.CanChange;

    private bool CanStartNewPerson() => CanAct() && NewPersonHint.Length == 0;

    private bool CanStartNewAffiliation() => CanAct() && NewAffiliationHint.Length == 0;

    // Done, and Enter in the editor: the row closes. A pending row with no
    // person says why it cannot, and so does a form with typed text, which
    // closing would drop, as Save stops on it.
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Done()
    {
        if (HasFormInput)
        {
            _doneWithForm = true;
            RaiseProblem();
            _section.RequestFocus(Row, NewPerson?.HasInput == true ? AuthorFocus.NewPerson : AuthorFocus.NewAffiliation);
            return;
        }

        if (Row.IsPending)
        {
            _doneWithoutPerson = true;
            RaiseProblem();
            _section.RequestFocus(Row, AuthorFocus.Person);
            return;
        }

        _section.Finish(this);
    }

    // Cancel, and Esc in the editor: today's dialog Cancel.
    [RelayCommand(CanExecute = nameof(CanAct))]
    private void Cancel() => _section.CancelEditor(this);

    [RelayCommand(CanExecute = nameof(CanStartNewPerson))]
    private void StartNewPerson()
    {
        if (!CanStartNewPerson())
        {
            return;
        }

        NewAffiliation = null;
        NewPerson ??= new NewPersonForm(this);
        _section.RequestFocus(Row, AuthorFocus.NewPerson);
    }

    [RelayCommand(CanExecute = nameof(CanStartNewAffiliation))]
    private void StartNewAffiliation()
    {
        if (!CanStartNewAffiliation())
        {
            return;
        }

        NewPerson = null;
        NewAffiliation ??= new NewAffiliationForm(this);
        _section.RequestFocus(Row, AuthorFocus.NewAffiliation);
    }

    // Brings a list to the wanted items with the fewest changes, so a combo
    // box keeps its selection and a check box its focus.
    private static void SyncInto<T>(ObservableCollection<T> list, List<T> wanted, Func<T, T, bool> same)
    {
        for (int index = list.Count - 1; index >= 0; index--)
        {
            if (!wanted.Any(item => same(item, list[index])))
            {
                list.RemoveAt(index);
            }
        }

        for (int index = 0; index < wanted.Count; index++)
        {
            int at = -1;
            for (int look = index; look < list.Count; look++)
            {
                if (same(list[look], wanted[index]))
                {
                    at = look;
                    break;
                }
            }

            if (at < 0)
            {
                list.Insert(index, wanted[index]);
            }
            else if (at != index)
            {
                list.Move(at, index);
            }
        }
    }
}
