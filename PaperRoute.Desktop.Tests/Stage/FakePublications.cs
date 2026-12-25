using System.Collections.Concurrent;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Tests.Stage;

// Where Check for Publications asks, answered by the test: no network. Each
// question is kept as it was asked, in order: "doi " and the DOI, "title "
// and the title, "orcid " and the iD. Without an answer of its own a DOI is
// unknown, a title finds nothing and an ORCID record lists nothing.
internal sealed class FakePublications : IPublicationSource
{
    public ConcurrentQueue<string> Asked { get; } = new();

    // The thread and context of each question.
    public ConcurrentQueue<(int Thread, SynchronizationContext? Context)> Threads { get; } = new();

    public Dictionary<string, Func<CancellationToken, Task<CrossrefMetadataSuggestion?>>> Dois { get; } = new(StringComparer.OrdinalIgnoreCase);

    public Dictionary<string, Func<CancellationToken, Task<List<CrossrefMetadataSuggestion>>>> Titles { get; } = new(StringComparer.Ordinal);

    public Func<CancellationToken, Task<List<OrcidWorkSuggestion>>> Orcid { get; set; } = _ => Task.FromResult(new List<OrcidWorkSuggestion>());

    // An article as Crossref lists one.
    public static CrossrefMetadataSuggestion Article(string title, string doi, DateTime published) => new()
    {
        Doi = doi,
        Title = title,
        Journal = "Journal of Examples",
        Publisher = "Example Press",
        PublishedDate = published,
        Volume = "12",
        Issue = "3",
        Pages = "101-119",
        Url = "https://doi.org/" + doi,
        WorkType = "journal-article",
    };

    public FakePublications Gives(string doi, CrossrefMetadataSuggestion? work)
    {
        Dois[doi] = _ => Task.FromResult(work);
        return this;
    }

    public FakePublications Finds(string title, params CrossrefMetadataSuggestion[] works)
    {
        Titles[title] = _ => Task.FromResult(works.ToList());
        return this;
    }

    public FakePublications Lists(params OrcidWorkSuggestion[] works)
    {
        Orcid = _ => Task.FromResult(works.ToList());
        return this;
    }

    public FakePublications TitleFails(string title, Exception error)
    {
        Titles[title] = _ => Task.FromException<List<CrossrefMetadataSuggestion>>(error);
        return this;
    }

    // Answers only once it is cancelled, as a slow request does.
    public FakePublications TitleWaits(string title)
    {
        Titles[title] = async cancel =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            return [];
        };
        return this;
    }

    public Task<CrossrefMetadataSuggestion> LookupDoiAsync(string doi, CancellationToken cancellationToken)
    {
        Keep("doi " + doi);
        return Dois.TryGetValue(doi, out Func<CancellationToken, Task<CrossrefMetadataSuggestion?>>? answer)
            ? answer(cancellationToken)!
            : Task.FromResult<CrossrefMetadataSuggestion>(null!);
    }

    public Task<List<CrossrefMetadataSuggestion>> SearchTitleAsync(string title, CancellationToken cancellationToken)
    {
        Keep("title " + title);
        return Titles.TryGetValue(title, out Func<CancellationToken, Task<List<CrossrefMetadataSuggestion>>>? answer)
            ? answer(cancellationToken)
            : Task.FromResult(new List<CrossrefMetadataSuggestion>());
    }

    public Task<List<OrcidWorkSuggestion>> OrcidWorksAsync(string orcid, CancellationToken cancellationToken)
    {
        Keep("orcid " + orcid);
        return Orcid(cancellationToken);
    }

    private void Keep(string question)
    {
        Asked.Enqueue(question);
        Threads.Enqueue((Environment.CurrentManagedThreadId, SynchronizationContext.Current));
    }
}
