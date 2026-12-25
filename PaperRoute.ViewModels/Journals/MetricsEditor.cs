using System.Collections.ObjectModel;
using System.Globalization;
using System.Text.Json;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Journals;

// The journal's Facts and Metrics (#431, JOURNALROWS; target map rows 33 and
// 76): today's Edit journal window's facts tab (JournalEditForm.vb:1191-
// 1358) and its Add / Edit Metric window (JournalMetricForm.vb), as rows of
// the journal panel. The saved facts read as today's tab lists them, in two
// groups, with their source and their year or the date they were checked,
// each fact's definition as its tooltip and its screen-reader description
// (#431's item 62); the card's lines say where they came from and mark facts
// checked over a year ago (JournalFactsCard.vb:209-214). Metrics the person
// enters are rows edited in place: Add Metric opens a new row, Edit opens
// one, Enter (or Keep) keeps it and Esc (or Cancel) drops what was typed;
// Remove takes any fact off, as today. Like the checklist, the facts are a
// working copy until the journal's Save writes them.
//
// Look Up Facts... and Refresh Facts... (DOAJ and OpenAlex, today's card and
// JournalFactsForm) are the online look-up of #422 (Stage/LookUpFacts), which
// puts what it found into this journal; until that build they are not shown.
public sealed partial class MetricsEditor : ObservableObject
{
    // Today's words: the tab (:1196), its intro (:1209), the list's name and
    // groups (:1218, 1233-1234), the buttons (:1239-1245), the DORA link
    // (:1253-1260), and the card's lines (JournalFactsCard.vb:213).
    public const string Heading = "Facts and Metrics";
    // The intro's first sentence, "Facts from DOAJ and OpenAlex come from
    // Look Up Facts... on the Journals page.", comes back in front of this
    // one with the button it names (#422, Stage/LookUpFacts).
    public const string Intro = "Add metrics such as the Journal Impact Factor or CiteScore here, exactly as their publishers report them, with the year.";
    public const string ListName = "Facts and metrics";
    public const string OpenGroup = "From open indexes";
    public const string YoursGroup = "Entered by you";

    // The list's columns (:1229-1232).
    public const string FactColumn = "Fact";
    public const string ValueColumn = "Value";
    public const string SourceColumn = "Source";
    public const string YearColumn = "Year or checked";
    public const string AddText = "Add Metric";
    public const string EditText = "Edit";
    public const string RemoveText = "Remove";
    public const string DoraLinkText = "About journal metrics (DORA)";

    // Today's card ends this line "Refresh Facts... checks again."; that
    // sentence sends a person to a button the page does not have yet, and
    // comes back with the button in #422's look-up.
    public const string StaleLine = "Checked over a year ago; it may be out of date.";

    // The metric's fields (JournalMetricForm.vb:84-150): its intro, labels
    // and placeholders.
    public const string FormIntro = "Enter a metric exactly as its publisher reports it, with its year. PaperRoute doesn't look these up.";
    public const string MetricLabel = "Metric";
    public const string NameLabel = "Name";
    public const string ValueLabel = "Value";
    public const string YearLabel = "Year";
    public const string SourceLabel = "Source";
    public const string UrlLabel = "Where you found it";
    public const string ValuePlaceholder = "e.g. 3.2, or 18%";
    public const string UrlPlaceholder = "Optional: the page where you found it";
    public const string WhereText = "Where it's published";
    public const string OpenText = "Open";
    public const int TextLimit = 120;
    public const int FirstYear = 1900;

    // A journal's Save with an open metric that cannot be kept: today's
    // window kept Save off until these were typed, so it had no words.
    public const string MetricIncomplete = "Enter the metric's value and its source, or cancel it.";
    public const string OtherIncomplete = "Enter the metric's name, value and source, or cancel it.";

    // The field a journal's Save names when an open row stopped it.
    public const string ProblemField = "Metric";

    private readonly List<JournalFact> _facts = [];
    private string _given = string.Empty;
    private MetricRow? _open;
    private bool _canChange;

    [ObservableProperty]
    private bool _isEdited;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = string.Empty;

    // The metrics the person enters (EnteredMetrics), in the catalog's order.
    public static IReadOnlyList<MetricChoice> Choices { get; } =
        [.. JournalFactCatalog.EnteredMetrics.Select(definition => new MetricChoice(definition.Key, definition.Label, definition.Definition, definition.WhereUrl, definition.DefaultSource))];

    public static string DoraNote => JournalFactCatalog.DoraNote;

    // Opens a link through the window's launcher: true when it opened.
    public Func<string, Task<bool>>? Open { get; set; }

    // Raised for the view to move the keyboard: to the row given (its first
    // box when it is open, else its Edit or Remove), or to Add Metric.
    public event EventHandler<MetricRow?>? FocusRequested;

    public ObservableCollection<MetricRow> OpenRows { get; } = [];

    public ObservableCollection<MetricRow> YourRows { get; } = [];

    public MetricRow? OpenRow => _open;

    public bool HasOpenRows => OpenRows.Count > 0;

    public bool HasYourRows => YourRows.Count > 0;

    // The journal holds a fact: the columns' names show over the rows.
    public bool HasFacts => _facts.Count > 0;

    public bool HasMessage => Message.Length > 0;

    // Where the facts came from and when (JournalFactsService.SourcesLine),
    // and the mark of facts checked over a year ago, by the core's clock.
    public string SourcesLine => JournalFactsService.SourcesLine(AsRecord());

    public bool HasSourcesLine => SourcesLine.Length > 0;

    public bool IsStale => JournalFactsService.IsStale(JournalFactsService.OldestShownCheck(AsRecord()), ManuscriptPipeline.CoreClock.UtcNow);

    public bool CanChange
    {
        get => _canChange;
        set
        {
            if (SetProperty(ref _canChange, value))
            {
                Commands();
            }
        }
    }

    // Shows the facts given, unedited; each row holds its own copy.
    public void Load(IEnumerable<JournalFact>? facts)
    {
        _open = null;
        _facts.Clear();
        _facts.AddRange((facts ?? []).Where(fact => fact is not null).Select(Copy));
        _given = KeyOf(_facts);
        Message = string.Empty;
        Fill();
    }

    // The facts the journal's Save writes, each a copy.
    public List<JournalFact> Result() => [.. _facts.Select(Copy)];

    // Before the journal's Save: an open row is kept as Enter keeps it;
    // false when it could not be, with the reason on the row.
    public bool KeepOpen()
    {
        if (_open is not { } row)
        {
            return true;
        }

        if (!row.CanKeep)
        {
            row.ProblemIn = row.IsOther && row.Name.Trim().Length == 0 ? NameLabel
                : row.Value.Trim().Length == 0 ? ValueLabel
                : SourceLabel;
            row.Problem = row.IsOther ? OtherIncomplete : MetricIncomplete;
            FocusRequested?.Invoke(this, row);
            return false;
        }

        return Keep(row);
    }

    // Add Metric: a new row under Entered by you, open on the first metric.
    [RelayCommand(CanExecute = nameof(CanOpen))]
    private void Add()
    {
        if (!CanOpen())
        {
            return;
        }

        var row = new MetricRow(this, null);
        YourRows.Add(row);
        Begin(row);
    }

    internal bool CanOpen() => CanChange && _open is null;

    // Edit: only a metric the person entered (RefreshFactButtons, :1318-1322).
    internal void Edit(MetricRow row)
    {
        if (CanOpen() && row.Fact is { EnteredByYou: true })
        {
            Begin(row);
        }
    }

    // Keep (Enter): today's Save of the metric window (SaveClicked, :267-294):
    // the link checked with today's words, the metric as entered, stamped now.
    internal bool Keep(MetricRow row)
    {
        if (!ReferenceEquals(row, _open) || !row.CanKeep || row.Choice is not { } choice)
        {
            return false;
        }

        string url;
        try
        {
            url = UrlSafetyService.NormalizeOptionalHttpUrl(row.Url, UrlLabel);
        }
        catch (ArgumentException ex)
        {
            row.ProblemIn = UrlLabel;
            row.Problem = ex.Message;
            FocusRequested?.Invoke(this, row);
            return false;
        }

        var kept = new JournalFact
        {
            Key = choice.Key,
            Label = choice.Key == JournalFactCatalog.Other ? row.Name.Trim() : string.Empty,
            Value = row.Value.Trim(),
            Year = (int)(row.Year ?? row.YearDefault),
            Source = row.Source.Trim(),
            Url = url,
            CheckedUtc = ManuscriptPipeline.CoreClock.UtcNow,
            EnteredByYou = true,
        };
        int index = row.Fact is null ? -1 : _facts.IndexOf(row.Fact);
        if (index >= 0)
        {
            _facts[index] = kept;
        }
        else
        {
            _facts.Add(kept);
        }

        _open = null;
        Fill();
        FocusRequested?.Invoke(this, Find(kept));
        return true;
    }

    // Cancel (Esc): a new row goes; an edited one shows what it held.
    internal void Cancel(MetricRow row)
    {
        if (!ReferenceEquals(row, _open))
        {
            return;
        }

        _open = null;
        JournalFact? fact = row.Fact;
        Fill();
        FocusRequested?.Invoke(this, fact is null ? null : Find(fact));
    }

    // Remove: any fact, with no question, as today (RemoveFact, :1351-1358);
    // a looked-up fact comes back with the next look-up.
    internal void Remove(MetricRow row)
    {
        if (!CanOpen() || row.Fact is not { } fact)
        {
            return;
        }

        ObservableCollection<MetricRow> rows = fact.EnteredByYou ? YourRows : OpenRows;
        int index = rows.IndexOf(row);
        _facts.Remove(fact);
        Fill();
        MetricRow? next = rows.Count == 0 ? null : rows[Math.Clamp(index, 0, rows.Count - 1)];
        FocusRequested?.Invoke(this, next);
    }

    internal void Edited() => Changed();

    // A link of the section (Where it's published, DORA) through the
    // window's launcher; the page's words when it did not open.
    internal async Task OpenLinkAsync(string address)
    {
        Message = string.Empty;
        if (!UrlSafetyService.IsSafeHttpUrl(address))
        {
            Message = JournalsViewModel.UnsafeLink;
            return;
        }

        if (Open is null || !await Open(address))
        {
            Message = JournalsViewModel.CouldNotOpenLink;
        }
    }

    [RelayCommand]
    private Task OpenDoraAsync() => OpenLinkAsync(JournalFactCatalog.DoraUrl);

    private static JournalFact Copy(JournalFact fact) =>
        JsonSerializer.Deserialize<JournalFact>(JsonSerializer.Serialize(fact)) ?? new JournalFact();

    private static string KeyOf(IEnumerable<JournalFact> facts) => JsonSerializer.Serialize(facts);

    // The rows again, in today's order (RefreshFacts, :1281-1308): looked
    // up first, then the person's; by the catalog's order, then the latest
    // year first.
    private void Fill()
    {
        OpenRows.Clear();
        YourRows.Clear();
        List<string> order = [.. JournalFactCatalog.Definitions.Select(definition => definition.Key)];
        foreach (JournalFact fact in _facts
            .OrderBy(item => item.EnteredByYou ? 1 : 0)
            .ThenBy(item => order.IndexOf(item.Key))
            .ThenByDescending(item => item.Year))
        {
            (fact.EnteredByYou ? YourRows : OpenRows).Add(new MetricRow(this, fact));
        }

        Changed();
    }

    private void Begin(MetricRow row)
    {
        _open = row;
        Message = string.Empty;
        row.Begin();
        Changed();
        FocusRequested?.Invoke(this, row);
    }

    private MetricRow? Find(JournalFact fact) =>
        YourRows.Concat(OpenRows).FirstOrDefault(row => ReferenceEquals(row.Fact, fact));

    private JournalRecord AsRecord() => new() { Facts = _facts };

    private void Changed()
    {
        IsEdited = _open is not null || KeyOf(_facts) != _given;
        foreach (string name in (string[])[nameof(OpenRow), nameof(HasOpenRows), nameof(HasYourRows), nameof(HasFacts), nameof(SourcesLine), nameof(HasSourcesLine), nameof(IsStale)])
        {
            OnPropertyChanged(name);
        }

        Commands();
    }

    private void Commands()
    {
        AddCommand.NotifyCanExecuteChanged();
        foreach (MetricRow row in OpenRows.Concat(YourRows))
        {
            row.Commands();
        }
    }
}

// A metric the person can choose: a JournalFactCatalog entered metric.
public sealed record MetricChoice(string Key, string Label, string Definition, string WhereUrl, string DefaultSource)
{
    public override string ToString() => Label;
}

// One fact or metric: today's list row (Fact, Value, Source, Year or
// checked; the definition as its tooltip), with Edit for a metric the person
// entered and Remove; or, while open, the metric window's fields in their
// order (JournalMetricForm.vb:144-153).
public sealed partial class MetricRow : ObservableObject
{
    private readonly MetricsEditor _editor;
    private string _lastDefaultSource = string.Empty;
    private bool _loading;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsShown))]
    private bool _isEditing;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsOther), nameof(ChoiceDefinition), nameof(HasWhere), nameof(CanKeep))]
    private MetricChoice? _choice;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanKeep))]
    private string _name = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanKeep))]
    private string _value = string.Empty;

    [ObservableProperty]
    private decimal? _year;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(CanKeep))]
    private string _source = string.Empty;

    [ObservableProperty]
    private string _url = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasProblem))]
    private string _problem = string.Empty;

    internal MetricRow(MetricsEditor editor, JournalFact? fact)
    {
        _editor = editor;
        Fact = fact;
        if (fact is not null)
        {
            Label = JournalFactCatalog.LabelOf(fact);
            ShownValue = JournalFactsService.DisplayValue(fact);
            ShownSource = fact.Source ?? string.Empty;
            YearOrChecked = fact.Year is int year ? year.ToString(CultureInfo.CurrentCulture)
                : fact.CheckedUtc is DateTime checkedUtc ? checkedUtc.ToLocalTime().ToString("MMM d, yyyy", CultureInfo.CurrentCulture)
                : string.Empty;
            Definition = JournalFactCatalog.Find(fact.Key)?.Definition ?? string.Empty;
            string address = fact.Url?.Trim() ?? string.Empty;
            LinkAddress = UrlSafetyService.IsSafeHttpUrl(address) ? address : string.Empty;
        }
    }

    // The fact as saved; null for a new row not kept yet.
    public JournalFact? Fact { get; }

    public string Label { get; } = string.Empty;

    public string ShownValue { get; } = string.Empty;

    public string ShownSource { get; } = string.Empty;

    public string YearOrChecked { get; } = string.Empty;

    // Today's tooltip, the catalog's definition, also the screen reader's
    // description of the row.
    public string Definition { get; } = string.Empty;

    public bool HasDefinition => Definition.Length > 0;

    // The page the fact or the metric is from, when it has one: its value
    // opens it, as the facts card's did (JournalFactsCard.vb:151, 197).
    public string LinkAddress { get; } = string.Empty;

    public bool HasLink => LinkAddress.Length > 0;

    public string LinkName => MetricsEditor.OpenText + " " + AutomationName;

    public bool IsEnteredByYou => Fact?.EnteredByYou == true;

    public bool IsShown => !IsEditing;

    public string AutomationName => string.Join(", ", new[] { Label, ShownValue, ShownSource, YearOrChecked }.Where(part => part.Length > 0));

    public string EditName => MetricsEditor.EditText + " " + Label;

    public string RemoveName => MetricsEditor.RemoveText + " " + Label;

    public static IReadOnlyList<MetricChoice> Choices => MetricsEditor.Choices;

    public bool IsOther => Choice?.Key == JournalFactCatalog.Other;

    public string ChoiceDefinition => Choice?.Definition ?? string.Empty;

    public bool HasWhere => (Choice?.WhereUrl.Length ?? 0) > 0;

    public bool HasProblem => Problem.Length > 0;

    // The field the problem is in, by its label: the view gives that box the
    // keyboard, as today's Save puts it in the link it refused (:277).
    public string ProblemIn { get; internal set; } = string.Empty;

    // Today's year box: from 1900 to next year, last year at first.
    public decimal YearMinimum => MetricsEditor.FirstYear;

    public decimal YearMaximum => ManuscriptPipeline.CoreClock.Now.Year + 1;

    public decimal YearDefault => ManuscriptPipeline.CoreClock.Now.Year - 1;

    // Today's Save of the metric window is on (RefreshState, :249-255): a
    // metric, a value and a source, and a name for another metric.
    public bool CanKeep =>
        Choice is not null &&
        Value.Trim().Length > 0 &&
        Source.Trim().Length > 0 &&
        (!IsOther || Name.Trim().Length > 0);

    [RelayCommand(CanExecute = nameof(CanEdit))]
    private void Edit() => _editor.Edit(this);

    private bool CanEdit() => IsEnteredByYou && _editor.CanOpen();

    [RelayCommand(CanExecute = nameof(CanRemove))]
    private void Remove() => _editor.Remove(this);

    private bool CanRemove() => Fact is not null && _editor.CanOpen();

    [RelayCommand(CanExecute = nameof(CanKeep))]
    private void Keep() => _editor.Keep(this);

    [RelayCommand]
    private void Cancel() => _editor.Cancel(this);

    [RelayCommand]
    private Task OpenLinkAsync() => HasLink ? _editor.OpenLinkAsync(LinkAddress) : Task.CompletedTask;

    [RelayCommand]
    private Task OpenWhereAsync() => Choice is { WhereUrl.Length: > 0 } choice ? _editor.OpenLinkAsync(choice.WhereUrl) : Task.CompletedTask;

    // The fields as the metric holds them (LoadExisting, :198-215): an
    // unknown metric is Other, named as it shows; a new one is the first
    // metric, last year, its usual source.
    internal void Begin()
    {
        _loading = true;
        try
        {
            _lastDefaultSource = string.Empty;
            Name = string.Empty;
            Value = string.Empty;
            Source = string.Empty;
            Url = string.Empty;
            Year = YearDefault;
            Problem = string.Empty;
            if (Fact is not { } fact)
            {
                Choice = MetricsEditor.Choices[0];
            }
            else
            {
                int index = MetricsEditor.Choices.ToList().FindIndex(choice => choice.Key == fact.Key);
                Choice = index >= 0 ? MetricsEditor.Choices[index] : MetricsEditor.Choices[^1];
                Name = index >= 0 ? fact.Label ?? string.Empty : JournalFactCatalog.LabelOf(fact);
                Value = fact.Value ?? string.Empty;
                if (fact.Year is int year)
                {
                    Year = Math.Clamp(year, YearMinimum, YearMaximum);
                }

                Source = fact.Source ?? string.Empty;
                Url = fact.Url ?? string.Empty;
            }
        }
        finally
        {
            _loading = false;
        }

        IsEditing = true;
    }

    internal void Commands()
    {
        EditCommand.NotifyCanExecuteChanged();
        RemoveCommand.NotifyCanExecuteChanged();
        KeepCommand.NotifyCanExecuteChanged();
    }

    // The usual source, unless the person typed their own (MetricChanged,
    // :225-246).
    partial void OnChoiceChanged(MetricChoice? value)
    {
        if (value is not null)
        {
            if (Source.Length == 0 || Source == _lastDefaultSource)
            {
                Source = value.DefaultSource;
            }

            _lastDefaultSource = value.DefaultSource;
        }

        Edited();
    }

    partial void OnNameChanged(string value) => Edited();

    partial void OnValueChanged(string value) => Edited();

    partial void OnYearChanged(decimal? value) => Edited();

    partial void OnSourceChanged(string value) => Edited();

    partial void OnUrlChanged(string value) => Edited();

    private void Edited()
    {
        KeepCommand.NotifyCanExecuteChanged();
        if (!_loading && IsEditing)
        {
            _editor.Edited();
        }
    }
}
