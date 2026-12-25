using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;

namespace PaperRoute.ViewModels.Stage.Adapters;

// The input part of Look Up Facts for a journal without an ISSN (#431, build
// 16, JOURNALFACTS; JournalFactsForm.vb:106-159, 271-316): the name to search
// OpenAlex for, Find, and the journals found, of which the person picks one.
// It holds what is shown and chosen; the search itself is the adapter's, as
// a side run of the machine.
public sealed partial class LookUpFactsSearch : ObservableObject
{
    // Today's words (:118, :131, :143-149) and the longest name (:124).
    public const string NameLabel = "Journal name";
    public const string FindText = "Find";
    public const string ListName = "Journals found in OpenAlex";
    public const int LongestName = 200;

    private readonly Func<Task> _find;

    // The name as typed; only this is sent by Find.
    [ObservableProperty]
    private string _name;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasMatches))]
    private IReadOnlyList<LookUpFactsMatch> _matches = [];

    // The journal picked from the list; none until the person picks.
    [ObservableProperty]
    private LookUpFactsMatch? _picked;

    // A search runs. Find stays on, so that it keeps the keyboard, and
    // pressed again it does nothing until the search has ended.
    [ObservableProperty]
    private bool _isSearching;

    public LookUpFactsSearch(string name, Func<Task> find)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(find);
        _name = name.Length > LongestName ? name[..LongestName] : name;
        _find = find;
    }

    // The pick changed, so the machine reads the input again.
    public event EventHandler? Changed;

    public bool HasMatches => Matches.Count > 0;

    // Allowed while it runs, or the button would go off under the keyboard; the
    // adapter lets a second press do nothing.
    [RelayCommand(AllowConcurrentExecutions = true)]
    private Task FindAsync() => _find();

    partial void OnPickedChanged(LookUpFactsMatch? value) => Changed?.Invoke(this, EventArgs.Empty);

    partial void OnMatchesChanged(IReadOnlyList<LookUpFactsMatch> value) => Changed?.Invoke(this, EventArgs.Empty);
}

// One journal a search by name found, as its row shows it (:299-304): its
// name, publisher, ISSN (the linking ISSN, else its first) and its count of
// works; and what a lookup of it sends, its ISSNs or its OpenAlex id.
public sealed class LookUpFactsMatch
{
    public LookUpFactsMatch(OpenAlexSourceMatch match)
    {
        ArgumentNullException.ThrowIfNull(match);
        Id = match.Id ?? string.Empty;
        Name = match.DisplayName ?? string.Empty;
        Publisher = match.Publisher ?? string.Empty;
        Issns = [.. (match.Issns ?? []).Where(issn => !string.IsNullOrWhiteSpace(issn))];
        Issn = !string.IsNullOrEmpty(match.IssnL) ? match.IssnL : Issns.FirstOrDefault() ?? string.Empty;
        Works = match.WorksCount is long count ? count.ToString("N0", CultureInfo.CurrentCulture) : string.Empty;
    }

    public string Id { get; }

    public string Name { get; }

    public string Publisher { get; }

    public string Issn { get; }

    public IReadOnlyList<string> Issns { get; }

    public string Works { get; }

    // The row under its name: what tells journals of one name apart.
    public string Details => string.Join("  ·  ", new[]
    {
        Publisher,
        Issn.Length > 0 ? "ISSN " + Issn : string.Empty,
        Works.Length > 0 ? Works + " works" : string.Empty,
    }.Where(part => part.Length > 0));

    public bool HasDetails => Details.Length > 0;

    public string AutomationName => HasDetails ? Name + ", " + Details.Replace("  ·  ", ", ", StringComparison.Ordinal) : Name;
}
