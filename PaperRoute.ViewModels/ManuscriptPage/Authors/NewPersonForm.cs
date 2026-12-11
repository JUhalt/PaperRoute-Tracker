using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Authors;

// New person..., inside the author editor (A1b; D8): today's Add Author
// window of the reusable library (AuthorEditForm.vb), its fields in today's
// order and its two checks, each now a message beside its box (D4). Add
// Person puts the person into the working copy's delta, which joins the
// library the page shows; Save writes it to the author file first, and
// Discard drops it (the maintainer's answer to question 1).
public sealed partial class NewPersonForm : ObservableObject
{
    // AuthorEditForm.vb:263-299.
    public const string NameRequired = "Enter a name or a display-name override.";

    public const string OrcidInvalid = "Enter a valid ORCID iD, including its checksum. Example: 0000-0002-1825-0097.";

    private readonly AuthorEditor _editor;

    [ObservableProperty]
    private string _givenName = string.Empty;

    [ObservableProperty]
    private string _middleName = string.Empty;

    [ObservableProperty]
    private string _familyName = string.Empty;

    [ObservableProperty]
    private string _suffix = string.Empty;

    [ObservableProperty]
    private string _displayOverride = string.Empty;

    [ObservableProperty]
    private string _orcid = string.Empty;

    [ObservableProperty]
    private bool _isMe;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasNameProblem))]
    private string _nameProblem = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasOrcidProblem))]
    private string _orcidProblem = string.Empty;

    // Save stopped while the form held typed text (AuthorsSection.FormField).
    public const string Unfinished = "Choose Add Person to keep this person, or Cancel.";

    internal NewPersonForm(AuthorEditor editor) => _editor = editor;

    public bool HasNameProblem => NameProblem.Length > 0;

    public bool HasOrcidProblem => OrcidProblem.Length > 0;

    // Something is typed or ticked: the page holds it as pending input, so
    // leaving asks the save question and Save stops on it.
    public bool HasInput =>
        IsMe || new[] { GivenName, MiddleName, FamilyName, Suffix, DisplayOverride, Orcid, Notes }.Any(text => !string.IsNullOrWhiteSpace(text));

    public string UnfinishedProblem => HasInput && _editor.SaveStoppedOnForm ? Unfinished : string.Empty;

    public bool HasUnfinishedProblem => UnfinishedProblem.Length > 0;

    internal void RaiseProblem()
    {
        OnPropertyChanged(nameof(UnfinishedProblem));
        OnPropertyChanged(nameof(HasUnfinishedProblem));
    }

    protected override void OnPropertyChanged(PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        switch (e.PropertyName)
        {
            case nameof(GivenName):
            case nameof(MiddleName):
            case nameof(FamilyName):
            case nameof(Suffix):
            case nameof(DisplayOverride):
            case nameof(Orcid):
            case nameof(Notes):
            case nameof(IsMe):
                _editor.FormInputChanged();
                break;
        }
    }

    // Today's checks, then the record as today's Save builds it, trimmed,
    // with the ORCID iD normalised (AuthorEditForm.vb:248-323). A new
    // record's id comes from its own default (CoreIds.NewId).
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        NameProblem = string.Empty;
        OrcidProblem = string.Empty;
        if (string.IsNullOrWhiteSpace(DisplayOverride) && string.IsNullOrWhiteSpace(GivenName) && string.IsNullOrWhiteSpace(FamilyName))
        {
            NameProblem = NameRequired;
            _editor.FocusForm(AuthorFocus.NewPerson);
            return;
        }

        string orcid = OrcidIdentifierService.Normalize(Orcid);
        if (!string.IsNullOrWhiteSpace(orcid) && !OrcidIdentifierService.IsValid(orcid))
        {
            OrcidProblem = OrcidInvalid;
            _editor.FocusForm(AuthorFocus.NewPersonOrcid);
            return;
        }

        _editor.AddPerson(new AuthorRecord
        {
            GivenName = GivenName.Trim(),
            MiddleName = MiddleName.Trim(),
            FamilyName = FamilyName.Trim(),
            Suffix = Suffix.Trim(),
            DisplayNameOverride = DisplayOverride.Trim(),
            Orcid = orcid,
            Notes = Notes.Trim(),
            IsMe = IsMe,
        });
    }

    [RelayCommand]
    private void Cancel() => _editor.CloseForm(AuthorFocus.NewPersonButton);

    private bool CanAdd() => _editor.CanAct();
}
