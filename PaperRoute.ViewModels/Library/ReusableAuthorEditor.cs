using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Library;

// The Authors tab's panel: today's Add / Edit Author window of the reusable
// library (AuthorEditForm.vb:148-170), its fields in today's order and words,
// in place beside the list. It holds what is typed until Save writes it or
// Cancel drops it; IsEdited is true once anything differs from what it was
// given. A problem Save found shows under its field until the next Save,
// Cancel or load. Under the fields, the person's affiliations as the
// manuscripts assign them, which the panel shows and does not change.
public sealed partial class ReusableAuthorEditor : ObservableObject
{
    // Today's labels (:148-170).
    public const string GivenLabel = "Given name";
    public const string MiddleLabel = "Middle name";
    public const string FamilyLabel = "Family name";
    public const string SuffixLabel = "Suffix";
    public const string DisplayLabel = "Display override";
    public const string OrcidLabel = "ORCID iD";
    public const string IdentityLabel = "Identity";
    public const string IsMeText = "This is me";
    public const string NotesLabel = "Notes";

    // The person's affiliations, which each manuscript chooses.
    public const string AffiliationsLabel = "Affiliations";
    public const string AffiliationsHelp = "Each manuscript chooses this person's affiliations in its Authors section.";
    public const string NoAffiliations = "No manuscript gives this person an affiliation yet.";

    private AuthorFields _given = new();
    private bool _loading;

    [ObservableProperty]
    private string _givenName = string.Empty;

    [ObservableProperty]
    private string _middleName = string.Empty;

    [ObservableProperty]
    private string _familyName = string.Empty;

    [ObservableProperty]
    private string _suffix = string.Empty;

    [ObservableProperty]
    private string _displayNameOverride = string.Empty;

    [ObservableProperty]
    private string _orcid = string.Empty;

    [ObservableProperty]
    private bool _isMe;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private bool _isEdited;

    // The fields cannot be typed in: a library that cannot be saved.
    [ObservableProperty]
    private bool _isReadOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AffiliationsText))]
    private IReadOnlyList<string> _affiliations = [];

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameProblem), nameof(HasNameProblem), nameof(OrcidProblem), nameof(HasOrcidProblem))]
    private (string Field, string Message)? _problem;

    public string NameProblem => ProblemOf(AuthorsRules.NameField);

    public bool HasNameProblem => NameProblem.Length > 0;

    public string OrcidProblem => ProblemOf(AuthorsRules.OrcidField);

    public bool HasOrcidProblem => OrcidProblem.Length > 0;

    // The affiliations, one to a line, or the line saying there are none.
    public string AffiliationsText => Affiliations.Count == 0 ? NoAffiliations : string.Join(Environment.NewLine, Affiliations);

    // The fields as typed now. A box emptied to no text at all (a text box
    // may give null for it) is the empty text, so it is no edit of an empty
    // field and Save's checks and trims read a text.
    public AuthorFields Fields => new()
    {
        GivenName = GivenName ?? string.Empty,
        MiddleName = MiddleName ?? string.Empty,
        FamilyName = FamilyName ?? string.Empty,
        Suffix = Suffix ?? string.Empty,
        DisplayNameOverride = DisplayNameOverride ?? string.Empty,
        Orcid = Orcid ?? string.Empty,
        IsMe = IsMe,
        Notes = Notes ?? string.Empty,
    };

    // Shows the fields given, unedited, with no problem, and the person's
    // affiliations.
    public void Load(AuthorFields fields, IReadOnlyList<string> affiliations)
    {
        ArgumentNullException.ThrowIfNull(fields);
        ArgumentNullException.ThrowIfNull(affiliations);
        _loading = true;
        try
        {
            _given = fields;
            GivenName = fields.GivenName;
            MiddleName = fields.MiddleName;
            FamilyName = fields.FamilyName;
            Suffix = fields.Suffix;
            DisplayNameOverride = fields.DisplayNameOverride;
            Orcid = fields.Orcid;
            IsMe = fields.IsMe;
            Notes = fields.Notes;
            Affiliations = affiliations;
            Problem = null;
            IsEdited = false;
        }
        finally
        {
            _loading = false;
        }
    }

    // Shows a problem of Save under its field.
    public void Show((string Field, string Message)? problem) => Problem = problem;

    // Any change of a field: edited when the fields differ from those given
    // (typing a field back as it was is no edit).
    protected override void OnPropertyChanged(System.ComponentModel.PropertyChangedEventArgs e)
    {
        base.OnPropertyChanged(e);
        if (_loading || e.PropertyName is nameof(IsEdited) or nameof(IsReadOnly) or nameof(Problem) or nameof(Affiliations) or nameof(AffiliationsText)
            || e.PropertyName?.EndsWith("Problem", StringComparison.Ordinal) == true)
        {
            return;
        }

        IsEdited = Fields != _given;
    }

    private string ProblemOf(string field) => Problem is { } problem && problem.Field == field ? problem.Message : string.Empty;
}
