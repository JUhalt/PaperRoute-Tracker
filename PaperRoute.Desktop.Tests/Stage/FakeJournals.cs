using System.Collections.Concurrent;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Tests.Stage;

// OpenAlex as the tests of Find Journals (#422, build 7, FINDDOI) answer it:
// what was asked, on which thread, and the answer a test gave. No request
// leaves the test.
internal sealed class FakeJournals : IJournalSuggestionsSource
{
    // Each search as it was asked: the checked keywords, every or any, and since when.
    public ConcurrentQueue<JournalSuggestionRequest> Asked { get; } = new();

    // The journal of each examples request.
    public ConcurrentQueue<string> ExamplesAsked { get; } = new();

    public ConcurrentQueue<(int Thread, SynchronizationContext? Context)> Threads { get; } = new();

    // The next search's answer; with none set, the two journals of Found.
    public Func<JournalSuggestionRequest, CancellationToken, Task<JournalSuggestionsResult>>? Search { get; set; }

    // The examples of a journal, by its OpenAlex id; with none, one example.
    public Dictionary<string, Func<CancellationToken, Task<List<EvidenceExample>>>> Examples { get; } = new(StringComparer.Ordinal);

    public static JournalSuggestion Journal(string name, long matching, string id, bool withExamples = false, params string[] issns) => new()
    {
        OpenAlexId = id,
        Name = name,
        Publisher = "Example Press",
        Issns = [.. issns],
        IsOa = true,
        IsInDoaj = true,
        MatchingArticles = matching,
        AllArticles = 1000,
        Examples = withExamples ? [Example("A study of " + name, 2025, "10.1000/" + id.ToLowerInvariant())] : [],
        ExamplesLoaded = withExamples,
    };

    public static EvidenceExample Example(string title, int? year, string doi) => new() { Title = title, Year = year, Doi = doi };

    // Two journals: Memory Letters with its example read, Journal of Recall without.
    public static JournalSuggestionsResult Found(JournalSuggestionRequest request, params JournalSuggestion[] journals) => new()
    {
        Request = request,
        RetrievedUtc = new DateTime(2026, 12, 4, 9, 0, 0, DateTimeKind.Utc),
        Journals = journals.Length > 0 ? [.. journals] : [Journal("Journal of Recall", 12, "S2"), Journal("Memory Letters", 40, "S1", withExamples: true, "1234-5678")],
        TotalMatching = 52,
    };

    public FakeJournals Gives(Func<JournalSuggestionRequest, JournalSuggestionsResult> answer)
    {
        Search = (request, _) => Task.FromResult(answer(request));
        return this;
    }

    public FakeJournals Fails(Exception error)
    {
        Search = (_, _) => Task.FromException<JournalSuggestionsResult>(error);
        return this;
    }

    // Answers only once it is cancelled, as a slow request does.
    public FakeJournals Waits()
    {
        Search = async (request, cancel) =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            return Found(request);
        };
        return this;
    }

    public Task<JournalSuggestionsResult> SearchAsync(JournalSuggestionRequest request, CancellationToken cancellationToken)
    {
        Asked.Enqueue(request);
        Threads.Enqueue((Environment.CurrentManagedThreadId, SynchronizationContext.Current));
        return Search is null ? Task.FromResult(Found(request)) : Search(request, cancellationToken);
    }

    public Task<List<EvidenceExample>> ExamplesAsync(JournalSuggestionRequest request, string openAlexId, CancellationToken cancellationToken)
    {
        ExamplesAsked.Enqueue(openAlexId);
        Threads.Enqueue((Environment.CurrentManagedThreadId, SynchronizationContext.Current));
        return Examples.TryGetValue(openAlexId, out Func<CancellationToken, Task<List<EvidenceExample>>>? answer)
            ? answer(cancellationToken)
            : Task.FromResult(new List<EvidenceExample> { Example("An article in " + openAlexId, 2024, "10.1000/" + openAlexId.ToLowerInvariant()) });
    }
}
