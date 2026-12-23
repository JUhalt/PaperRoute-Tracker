using System.Collections.Concurrent;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Tests.Stage;

// Where Fill Blanks looks a DOI up, answered by the test: no network. Each
// DOI asked for is kept, in order. Without an answer of its own a DOI is a
// work with every field Crossref can give.
internal sealed class FakeCrossref : IPublicationSource
{
    public ConcurrentQueue<string> Asked { get; } = new();

    public Dictionary<string, Func<CancellationToken, Task<CrossrefMetadataSuggestion?>>> Answers { get; } = new(StringComparer.OrdinalIgnoreCase);

    // The thread and context of each lookup.
    public ConcurrentQueue<(int Thread, SynchronizationContext? Context)> Threads { get; } = new();

    public static CrossrefMetadataSuggestion Work(string doi) => new()
    {
        Doi = doi,
        Title = "The published work",
        Journal = "Journal of Examples",
        Publisher = "Example Press",
        PublishedDate = new DateTime(2025, 3, 1),
        Volume = "12",
        Issue = "3",
        Pages = "101-119",
        Url = "https://doi.org/" + doi,
        AbstractText = "What was asked, how, and what was found.",
        Keywords = ["memory", "learning"],
    };

    public FakeCrossref Fails(string doi, Exception error)
    {
        Answers[doi] = _ => Task.FromException<CrossrefMetadataSuggestion?>(error);
        return this;
    }

    public FakeCrossref Gives(string doi, CrossrefMetadataSuggestion? work)
    {
        Answers[doi] = _ => Task.FromResult(work);
        return this;
    }

    // Answers only once it is cancelled, as a slow request does.
    public FakeCrossref Waits(string doi)
    {
        Answers[doi] = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            return null;
        };
        return this;
    }

    public Task<CrossrefMetadataSuggestion> LookupDoiAsync(string doi, CancellationToken cancellationToken)
    {
        Asked.Enqueue(doi);
        Threads.Enqueue((Environment.CurrentManagedThreadId, SynchronizationContext.Current));
        return Answers.TryGetValue(doi, out Func<CancellationToken, Task<CrossrefMetadataSuggestion?>>? answer)
            ? answer(cancellationToken)!
            : Task.FromResult(Work(doi));
    }

    public Task<List<CrossrefMetadataSuggestion>> SearchTitleAsync(string title, CancellationToken cancellationToken) =>
        throw new AssertFailedException("Fill Blanks searched for a title.");

    public Task<List<OrcidWorkSuggestion>> OrcidWorksAsync(string orcid, CancellationToken cancellationToken) =>
        throw new AssertFailedException("Fill Blanks read an ORCID record.");
}
