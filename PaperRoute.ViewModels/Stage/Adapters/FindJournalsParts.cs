using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Stage.Adapters;

// Find Journals' input part (JournalSuggestionsForm.vb:205-300, 345-399): the
// keywords to check, one more to add, every or any keyword, the years, and
// the exact web address of the search, shown when asked for.
public sealed partial class FindJournalsInput : ObservableObject
{
    // The list, the box under it and the two choices (:212-262).
    public const string KeywordsName = "Keywords to search for";
    public const string AddName = "Add a keyword";
    public const string AddText = "Add";
    public const string MatchName = "Articles must match";
    public const string MatchAllText = "every keyword";
    public const string MatchAnyText = "any keyword";
    public const string YearsName = "Published in the last";

    // The web address (:270-286).
    public const string ShowAddress = "Show the exact web address";
    public const string HideAddress = "Hide the web address";
    public const string AddressName = "The exact web address PaperRoute will send";

    // What the window said as it opened (:358-361).
    public const string NoKeywordsHint = "Add a keyword or two that describe the work, such as a method or topic.";
    public const string KeywordsHint = "Check the keywords that describe the work. Phrases from the title start unchecked.";

    private static readonly int[] s_years = [3, 5, 10];

    private readonly DateTime _today;

    [ObservableProperty]
    private string _newKeyword = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MatchAny))]
    private bool _matchAll = true;

    // "5 years", as the window opens (:261).
    [ObservableProperty]
    private int _selectedYears = 1;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AddressToggleText))]
    private bool _showsAddress;

    // ProposeKeywords: the manuscript's keywords checked, phrases of the
    // title unchecked; never the abstract, notes or files.
    public FindJournalsInput(string title, IEnumerable<string> keywords, DateTime today)
    {
        ArgumentNullException.ThrowIfNull(title);
        ArgumentNullException.ThrowIfNull(keywords);
        _today = today;
        foreach (KeywordProposal proposal in JournalSuggestionService.ProposeKeywords(title, keywords))
        {
            Add(proposal.Text, proposal.Checked);
        }

        Hint = Keywords.Count == 0 ? NoKeywordsHint : KeywordsHint;
    }

    // The keywords changed, or a choice did: the request is read again.
    public event EventHandler? Changed;

    public ObservableCollection<UseRow> Keywords { get; } = [];

    public bool HasKeywords => Keywords.Count > 0;

    public string Hint { get; }

    public static int MostLetters => JournalSuggestionService.MaximumKeywordLength;

    public bool MatchAny
    {
        get => !MatchAll;
        set => MatchAll = !value;
    }

    public IReadOnlyList<string> YearChoices { get; } = [.. s_years.Select(years => years.ToString(CultureInfo.CurrentCulture) + " years")];

    // "OpenAlex will receive: ..." and, past six keywords, that only the
    // first six are searched (RefreshRequest, :394-397).
    public string RequestLine
    {
        get
        {
            JournalSuggestionRequest request = Request();
            return JournalSuggestionService.RequestLine(request)
                + (request.Keywords.Count > JournalSuggestionService.MaximumKeywords
                    ? Environment.NewLine + "Only the first " + JournalSuggestionService.MaximumKeywords.ToString(CultureInfo.CurrentCulture) + " keywords are searched."
                    : string.Empty);
        }
    }

    // The address the search asks first; empty with no keyword checked.
    public string Address
    {
        get
        {
            JournalSuggestionRequest request = Request();
            return JournalSuggestionService.CleanKeywords(request).Count == 0 ? string.Empty : JournalSuggestionService.JournalsUrl(request);
        }
    }

    public string AddressToggleText => ShowsAddress ? HideAddress : ShowAddress;

    // CurrentRequest (:379-386): a new request each time, for the run's own.
    public JournalSuggestionRequest Request() => new()
    {
        Keywords = [.. Keywords.Where(row => row.IsChecked).Select(row => row.Text)],
        MatchAll = MatchAll,
        SinceDate = JournalSuggestionService.SinceDate(_today, s_years[Math.Clamp(SelectedYears, 0, s_years.Length - 1)]),
    };

    // AddKeyword (:368-377): the keyword as OpenAlex reads it; one the list
    // holds is checked again; the box is cleared.
    [RelayCommand]
    private void AddKeyword()
    {
        string keyword = JournalSuggestionService.Sanitize(NewKeyword);
        if (keyword.Length == 0)
        {
            return;
        }

        if (Keywords.FirstOrDefault(row => string.Equals(row.Text, keyword, StringComparison.OrdinalIgnoreCase)) is { } held)
        {
            held.IsChecked = true;
        }
        else
        {
            Add(keyword, isChecked: true);
            OnPropertyChanged(nameof(HasKeywords));
        }

        NewKeyword = string.Empty;
        RaiseChanged();
    }

    [RelayCommand]
    private void ToggleAddress() => ShowsAddress = !ShowsAddress;

    partial void OnMatchAllChanged(bool value) => RaiseChanged();

    partial void OnSelectedYearsChanged(int value) => RaiseChanged();

    private void Add(string keyword, bool isChecked)
    {
        var row = new UseRow(keyword, keyword, startsChecked: isChecked);
        row.PropertyChanged += OnKeywordChanged;
        Keywords.Add(row);
    }

    private void OnKeywordChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == nameof(UseRow.IsChecked))
        {
            RaiseChanged();
        }
    }

    private void RaiseChanged()
    {
        OnPropertyChanged(nameof(RequestLine));
        OnPropertyChanged(nameof(Address));
        Changed?.Invoke(this, EventArgs.Empty);
    }
}

// The review's extra part: what OpenAlex could not give with the search
// (JournalSuggestionsForm.vb:515-520), one note on each line.
public sealed record FindJournalsNotes(string Text);

// The part of a journal's row under the list: up to three recent matching
// articles, each a link to its DOI where it has a safe one
// (ShowExampleLinks, JournalSuggestionsForm.vb:657-699).
public sealed partial class JournalExamples : ObservableObject
{
    private readonly Func<Uri, Task<bool>> _open;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMessage))]
    private string _message = string.Empty;

    [ObservableProperty]
    private IReadOnlyList<ExampleLink> _links = [];

    public JournalExamples(string journal, Func<Uri, Task<bool>> open)
    {
        ArgumentNullException.ThrowIfNull(journal);
        ArgumentNullException.ThrowIfNull(open);
        _open = open;
        Heading = "Recent matching articles in " + journal;
    }

    public string Heading { get; }

    public bool HasMessage => Message.Length > 0;

    // "Loading recent matching articles...", or why there are none.
    internal void Say(string message)
    {
        Links = [];
        Message = message;
    }

    internal void Show(IEnumerable<EvidenceExample> examples)
    {
        Links = [.. (examples ?? []).Where(example => example is not null).Select(example => new ExampleLink(example, _open))];
        Message = Links.Count == 0 ? FindJournalsStage.NoExamples : string.Empty;
    }
}

// One example article: "Title (2024)", opened at https://doi.org/<its DOI>
// when that is a safe web address; plain text otherwise.
public sealed partial class ExampleLink
{
    private readonly Func<Uri, Task<bool>> _open;

    internal ExampleLink(EvidenceExample example, Func<Uri, Task<bool>> open)
    {
        _open = open;
        Text = (example.Title ?? string.Empty) + (example.Year is int year ? " (" + year.ToString(CultureInfo.InvariantCulture) + ")" : string.Empty);
        string address = string.IsNullOrEmpty(example.Doi) ? string.Empty : "https://doi.org/" + example.Doi;
        Address = address.Length > 0 && UrlSafetyService.IsSafeHttpUrl(address) && Uri.TryCreate(address, UriKind.Absolute, out Uri? link) ? link : null;
    }

    public string Text { get; }

    public Uri? Address { get; }

    public bool CanOpen => Address is not null;

    public bool IsPlain => Address is null;

    public string Tip => Address?.AbsoluteUri ?? string.Empty;

    [RelayCommand(CanExecute = nameof(CanOpen))]
    private Task Open() => Address is { } address ? _open(address) : Task.CompletedTask;
}
