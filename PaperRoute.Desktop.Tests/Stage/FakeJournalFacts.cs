using System.Collections.Concurrent;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Tests.Stage;

// Where Look Up Facts asks, answered by the test: no network. Each lookup's
// ISSNs and OpenAlex id, and each name searched for, is kept as it was asked,
// in order, with the thread it was asked on. Without an answer of its own a
// lookup finds the journal in both indexes, and a search finds two journals.
internal sealed class FakeJournalFacts : IJournalFactsSource
{
    public const string Issn = "1932-6203";
    public const string OtherIssn = "2050-084X";
    public const string OpenAlexId = "S123456789";

    public static readonly DateTime CheckedAt = new(2026, 10, 16, 12, 0, 0, DateTimeKind.Utc);
    public static readonly DateTime Reviewed = new(2026, 5, 1, 0, 0, 0, DateTimeKind.Utc);

    public ConcurrentQueue<(string Issns, string OpenAlexId)> Lookups { get; } = new();

    public ConcurrentQueue<string> Searches { get; } = new();

    public ConcurrentQueue<(int Thread, SynchronizationContext? Context)> Threads { get; } = new();

    public Func<CancellationToken, Task<JournalFactsLookup>> Lookup { get; set; } = _ => Task.FromResult(Both());

    public Func<CancellationToken, Task<List<OpenAlexSourceMatch>>> Search { get; set; } = _ => Task.FromResult(Matches());

    // Both indexes know the journal: DOAJ gives its publisher, homepage, fee
    // and licence, OpenAlex its open-access status and three metrics.
    public static JournalFactsLookup Both(DateTime? checkedAt = null) => new()
    {
        CheckedUtc = checkedAt ?? CheckedAt,
        Issns = [Issn],
        Doaj = Doaj(),
        DoajChecked = true,
        OpenAlex = OpenAlex(),
        OpenAlexChecked = true,
    };

    public static DoajJournal Doaj() => new()
    {
        Id = new string('a', 32),
        Title = "Open Letters",
        Publisher = "Open Press",
        Eissn = Issn,
        HomepageUrl = "https://journal.example.org/",
        HasApc = false,
        Licenses = ["CC BY"],
        LastFullReview = Reviewed,
    };

    public static OpenAlexSource OpenAlex() => new()
    {
        Id = OpenAlexId,
        DisplayName = "Open Letters",
        IssnL = Issn,
        Issns = [Issn],
        Publisher = "Open Press Group",
        IsOa = true,
        TwoYearMeanCitedness = 2.456,
        HIndex = 40,
        I10Index = 300,
    };

    // Neither index has the journal.
    public static JournalFactsLookup NoMatch() => new() { CheckedUtc = CheckedAt, Issns = [Issn], DoajChecked = true, OpenAlexChecked = true };

    public static List<OpenAlexSourceMatch> Matches() =>
    [
        new() { Id = OpenAlexId, DisplayName = "Open Letters", IssnL = Issn, Issns = [Issn, OtherIssn], Publisher = "Open Press", WorksCount = 12345 },
        new() { Id = "S987", DisplayName = "Open Letters", Publisher = "Another House" },
    ];

    public FakeJournalFacts LookupGives(JournalFactsLookup lookup)
    {
        Lookup = _ => Task.FromResult(lookup);
        return this;
    }

    public FakeJournalFacts LookupFails(Exception error)
    {
        Lookup = _ => Task.FromException<JournalFactsLookup>(error);
        return this;
    }

    // Answers only once it is cancelled, as a slow request does.
    public FakeJournalFacts LookupWaits()
    {
        Lookup = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            return Both();
        };
        return this;
    }

    public FakeJournalFacts SearchGives(List<OpenAlexSourceMatch> matches)
    {
        Search = _ => Task.FromResult(matches);
        return this;
    }

    public FakeJournalFacts SearchFails(Exception error)
    {
        Search = _ => Task.FromException<List<OpenAlexSourceMatch>>(error);
        return this;
    }

    public FakeJournalFacts SearchWaits()
    {
        Search = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            return Matches();
        };
        return this;
    }

    public Task<JournalFactsLookup> LookupAsync(IEnumerable<string> issns, string openAlexId, CancellationToken cancellationToken)
    {
        Lookups.Enqueue((string.Join(",", issns), openAlexId));
        Threads.Enqueue((Environment.CurrentManagedThreadId, SynchronizationContext.Current));
        return Lookup(cancellationToken);
    }

    public Task<List<OpenAlexSourceMatch>> SearchAsync(string name, CancellationToken cancellationToken)
    {
        Searches.Enqueue(name);
        Threads.Enqueue((Environment.CurrentManagedThreadId, SynchronizationContext.Current));
        return Search(cancellationToken);
    }
}
