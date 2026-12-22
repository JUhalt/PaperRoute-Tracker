using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Library;

// The Affiliations tab's panel: today's Add / Edit Affiliation window
// (AffiliationEditForm.vb:130-146), its fields in today's order and words, in
// place beside the list. It holds what is typed until Save writes it or
// Cancel drops it, as the Authors tab's panel does (ReusableAuthorEditor).
public sealed partial class ReusableAffiliationEditor : ObservableObject
{
    // Today's labels (:130-145).
    public const string InstitutionLabel = "Institution";
    public const string DepartmentLabel = "Department";
    public const string CityLabel = "City";
    public const string RegionLabel = "State / region";
    public const string CountryLabel = "Country";
    public const string NotesLabel = "Notes";

    private AffiliationFields _given = new();
    private bool _loading;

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
    private bool _isEdited;

    [ObservableProperty]
    private bool _isReadOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(InstitutionProblem), nameof(HasInstitutionProblem))]
    private (string Field, string Message)? _problem;

    public string InstitutionProblem => Problem is { } problem && problem.Field == AuthorsRules.InstitutionField ? problem.Message : string.Empty;

    public bool HasInstitutionProblem => InstitutionProblem.Length > 0;

    // The fields as typed now; a box emptied to no text at all is the empty
    // text (ReusableAuthorEditor.Fields).
    public AffiliationFields Fields => new()
    {
        Institution = Institution ?? string.Empty,
        Department = Department ?? string.Empty,
        City = City ?? string.Empty,
        Region = Region ?? string.Empty,
        Country = Country ?? string.Empty,
        Notes = Notes ?? string.Empty,
    };

    public void Load(AffiliationFields fields)
    {
        ArgumentNullException.ThrowIfNull(fields);
        _loading = true;
        try
        {
            _given = fields;
            Institution = fields.Institution;
            Department = fields.Department;
            City = fields.City;
            Region = fields.Region;
            Country = fields.Country;
            Notes = fields.Notes;
            Problem = null;
            IsEdited = false;
        }
        finally
        {
            _loading = false;
        }
    }

    public void Show((string Field, string Message)? problem) => Problem = problem;

    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading || e.PropertyName is nameof(IsEdited) or nameof(IsReadOnly) or nameof(Problem)
            || e.PropertyName?.EndsWith("Problem", StringComparison.Ordinal) == true)
        {
            return;
        }

        IsEdited = Fields != _given;
    }
}
