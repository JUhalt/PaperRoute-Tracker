using CommunityToolkit.Mvvm.ComponentModel;

namespace PaperRoute.ViewModels.Journals;

// The detail panel's fields: today's Edit journal window, its Journal tab
// (JournalEditForm.vb:187-343), in today's order and words. It holds what is
// typed until the page's Save writes it or Cancel drops it; IsEdited is true
// once anything differs from what it was given. A problem Save found shows
// under its field until the next Save, Cancel or load.
public sealed partial class JournalEditor : ObservableObject
{
    // Today's labels (:308-336) and placeholders (:265-268).
    public const string NameLabel = "Journal name";
    public const string PublisherLabel = "Publisher";
    public const string IssnsLabel = "ISSNs";
    public const string HomepageLabel = "Homepage URL";
    public const string AimsScopeLabel = "Aims and scope";
    public const string InstructionsLabel = "Author instructions";
    public const string BoardLabel = "Editorial board";
    public const string PortalLabel = "Submission portal";
    public const string ListStatusLabel = "List status";
    public const string FavoriteText = "Favorite";
    public const string WatchListText = "Watch list";
    public const string NotesLabel = "Notes";
    public const string IssnsPlaceholder = "e.g. 1932-6203; separate several with commas";
    public const string LinkPlaceholder = "https://";

    private JournalFields _given = new();
    private bool _loading;

    public JournalEditor()
    {
        Requirements.PropertyChanged += OnPartChanged;
        Metrics.PropertyChanged += OnPartChanged;
    }

    // The journal's checklist template and its facts, as rows.
    public RequirementsEditor Requirements { get; } = new();

    public MetricsEditor Metrics { get; } = new();

    [ObservableProperty]
    private string _name = string.Empty;

    [ObservableProperty]
    private string _publisher = string.Empty;

    [ObservableProperty]
    private string _issns = string.Empty;

    [ObservableProperty]
    private string _homepageUrl = string.Empty;

    [ObservableProperty]
    private string _aimsScopeUrl = string.Empty;

    [ObservableProperty]
    private string _authorInstructionsUrl = string.Empty;

    [ObservableProperty]
    private string _editorialBoardUrl = string.Empty;

    [ObservableProperty]
    private string _submissionPortalUrl = string.Empty;

    [ObservableProperty]
    private bool _isFavorite;

    [ObservableProperty]
    private bool _isWatchList;

    [ObservableProperty]
    private string _notes = string.Empty;

    [ObservableProperty]
    private bool _isEdited;

    // The fields cannot be typed in: a library that cannot be saved, or a
    // save of the page running.
    [ObservableProperty]
    private bool _isReadOnly;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(NameProblem), nameof(HasNameProblem), nameof(IssnsProblem), nameof(HasIssnsProblem))]
    [NotifyPropertyChangedFor(nameof(HomepageProblem), nameof(HasHomepageProblem), nameof(AimsScopeProblem), nameof(HasAimsScopeProblem))]
    [NotifyPropertyChangedFor(nameof(InstructionsProblem), nameof(HasInstructionsProblem), nameof(BoardProblem), nameof(HasBoardProblem))]
    [NotifyPropertyChangedFor(nameof(PortalProblem), nameof(HasPortalProblem))]
    private (string Field, string Message)? _problem;

    public string NameProblem => ProblemOf(JournalRules.NameField);

    public bool HasNameProblem => NameProblem.Length > 0;

    public string IssnsProblem => ProblemOf(JournalRules.IssnsField);

    public bool HasIssnsProblem => IssnsProblem.Length > 0;

    public string HomepageProblem => ProblemOf(JournalRules.HomepageField);

    public bool HasHomepageProblem => HomepageProblem.Length > 0;

    public string AimsScopeProblem => ProblemOf(JournalRules.AimsScopeField);

    public bool HasAimsScopeProblem => AimsScopeProblem.Length > 0;

    public string InstructionsProblem => ProblemOf(JournalRules.InstructionsField);

    public bool HasInstructionsProblem => InstructionsProblem.Length > 0;

    public string BoardProblem => ProblemOf(JournalRules.BoardField);

    public bool HasBoardProblem => BoardProblem.Length > 0;

    public string PortalProblem => ProblemOf(JournalRules.PortalField);

    public bool HasPortalProblem => PortalProblem.Length > 0;

    // The fields as typed now.
    public JournalFields Fields => new()
    {
        Name = Name,
        Publisher = Publisher,
        Issns = Issns,
        HomepageUrl = HomepageUrl,
        AimsScopeUrl = AimsScopeUrl,
        AuthorInstructionsUrl = AuthorInstructionsUrl,
        EditorialBoardUrl = EditorialBoardUrl,
        SubmissionPortalUrl = SubmissionPortalUrl,
        IsFavorite = IsFavorite,
        IsWatchList = IsWatchList,
        Notes = Notes,
    };

    // Shows the fields given, unedited, with no problem, and the record's
    // checklist and facts (none for a new journal).
    public void Load(JournalFields fields, JournalRecord? record = null)
    {
        ArgumentNullException.ThrowIfNull(fields);
        _loading = true;
        try
        {
            _given = fields;
            Name = fields.Name;
            Publisher = fields.Publisher;
            Issns = fields.Issns;
            HomepageUrl = fields.HomepageUrl;
            AimsScopeUrl = fields.AimsScopeUrl;
            AuthorInstructionsUrl = fields.AuthorInstructionsUrl;
            EditorialBoardUrl = fields.EditorialBoardUrl;
            SubmissionPortalUrl = fields.SubmissionPortalUrl;
            IsFavorite = fields.IsFavorite;
            IsWatchList = fields.IsWatchList;
            Notes = fields.Notes;
            Requirements.Load(record?.ReadinessChecklistTemplate);
            Metrics.Load(record?.Facts);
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
        if (_loading || e.PropertyName is nameof(IsEdited) or nameof(IsReadOnly) or nameof(Problem) || e.PropertyName?.EndsWith("Problem", StringComparison.Ordinal) == true)
        {
            return;
        }

        IsEdited = Fields != _given || Requirements.IsEdited || Metrics.IsEdited;
    }

    private void OnPartChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (!_loading && e.PropertyName is nameof(RequirementsEditor.IsEdited) or nameof(MetricsEditor.IsEdited))
        {
            IsEdited = Fields != _given || Requirements.IsEdited || Metrics.IsEdited;
        }
    }

    private string ProblemOf(string field) => Problem is { } problem && problem.Field == field ? problem.Message : string.Empty;
}
