using System.ComponentModel;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.ManuscriptPage.Authors;

// New affiliation..., inside the author editor (A1b; D8): today's Add
// Affiliation window (AffiliationEditForm.vb), its fields in today's order
// and its one check, now a message beside the box (D4). Add Affiliation puts
// it into the working copy's delta and ticks it for the row; Save writes it
// to the author file first, and Discard drops it.
public sealed partial class NewAffiliationForm : ObservableObject
{
    // AffiliationEditForm.vb:224-239.
    public const string InstitutionRequired = "Please enter the institution or organization.";

    private readonly AuthorEditor _editor;

    [ObservableProperty]
    private string _institution = string.Empty;

    [ObservableProperty]
    private string _department = string.Empty;

    [ObservableProperty]
    private string _city = string.Empty;

    [ObservableProperty]
    private string _region = string.Empty;

    [ObservableProperty]
    private string _country = string.Empty;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasInstitutionProblem))]
    private string _institutionProblem = string.Empty;

    // Save stopped while the form held typed text (AuthorsSection.FormField).
    public const string Unfinished = "Choose Add Affiliation to keep this affiliation, or Cancel.";

    internal NewAffiliationForm(AuthorEditor editor) => _editor = editor;

    public bool HasInstitutionProblem => InstitutionProblem.Length > 0;

    // Something is typed: the page holds it as pending input, so leaving
    // asks the save question and Save stops on it.
    public bool HasInput =>
        new[] { Institution, Department, City, Region, Country, Notes }.Any(text => !string.IsNullOrWhiteSpace(text));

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
            case nameof(Institution):
            case nameof(Department):
            case nameof(City):
            case nameof(Region):
            case nameof(Country):
            case nameof(Notes):
                _editor.FormInputChanged();
                break;
        }
    }

    // Today's check, then the record as today's Save builds it, trimmed
    // (AffiliationEditForm.vb:219-255). Its id comes from its own default.
    [RelayCommand(CanExecute = nameof(CanAdd))]
    private void Add()
    {
        InstitutionProblem = string.Empty;
        if (string.IsNullOrWhiteSpace(Institution))
        {
            InstitutionProblem = InstitutionRequired;
            _editor.FocusForm(AuthorFocus.NewAffiliation);
            return;
        }

        _editor.AddAffiliation(new AffiliationRecord
        {
            Institution = Institution.Trim(),
            Department = Department.Trim(),
            City = City.Trim(),
            Region = Region.Trim(),
            Country = Country.Trim(),
            Notes = Notes.Trim(),
        });
    }

    [RelayCommand]
    private void Cancel() => _editor.CloseForm(AuthorFocus.NewAffiliationButton);

    private bool CanAdd() => _editor.CanAct();
}
