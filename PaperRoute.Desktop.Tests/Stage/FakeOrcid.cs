using System.Collections.Concurrent;
using ManuscriptPipeline.Models;

namespace PaperRoute.Desktop.Tests.Stage;

// Where the ORCID import looks a record up, answered by the test: no
// network. Each iD asked for is kept, in order, with the thread and context
// it was asked on. Without an answer of its own an iD is Record(iD).
internal sealed class FakeOrcid
{
    public const string Id = "0000-0002-1825-0097";

    public ConcurrentQueue<string> Asked { get; } = new();

    public ConcurrentQueue<(int Thread, SynchronizationContext? Context)> Threads { get; } = new();

    public Func<string, CancellationToken, Task<OrcidProfileSuggestion>>? Answer { get; set; }

    // A public record with a name, a credit name, two employments and three
    // works: two dated (one with a DOI) and one without a date.
    public static OrcidProfileSuggestion Record(string orcid = Id) => new()
    {
        Orcid = orcid,
        GivenName = "Avery",
        FamilyName = "Example",
        CreditName = "A. Q. Example",
        Keywords = ["memory", "learning"],
        ResearcherUrls = ["https://example.org/avery"],
        Affiliations =
        [
            new OrcidAffiliationSuggestion { Institution = "Westbrook Institute", Department = "Psychology", RoleTitle = "Professor", City = "Westbrook", Country = "US" },
            new OrcidAffiliationSuggestion { Institution = "Northfield College", RoleTitle = "Lecturer", StartDate = new DateTime(2015, 9, 1), EndDate = new DateTime(2019, 6, 30) },
        ],
        Works =
        [
            new OrcidWorkSuggestion { PutCode = 11, Title = "An Older Article", WorkType = "JOURNAL_ARTICLE", JournalTitle = "Journal of Examples", PublishedDate = new DateTime(2019, 4, 1) },
            new OrcidWorkSuggestion { PutCode = 12, Title = "A Working Paper", WorkType = "WORKING_PAPER" },
            new OrcidWorkSuggestion { PutCode = 13, Title = "A Newer Article", WorkType = "JOURNAL_ARTICLE", Doi = "10.1234/newer", JournalTitle = "Annals of Samples", PublishedDate = new DateTime(2024, 8, 1) },
        ],
    };

    public FakeOrcid Gives(OrcidProfileSuggestion record)
    {
        Answer = (_, _) => Task.FromResult(record);
        return this;
    }

    public FakeOrcid Fails(Exception error)
    {
        Answer = (_, _) => Task.FromException<OrcidProfileSuggestion>(error);
        return this;
    }

    // Answers only once it is cancelled, as a slow request does.
    public FakeOrcid Waits()
    {
        Answer = async (_, cancel) =>
        {
            await Task.Delay(Timeout.Infinite, cancel).ConfigureAwait(false);
            throw new AssertFailedException("A lookup that waits answered.");
        };
        return this;
    }

    public Task<OrcidProfileSuggestion> LookupAsync(string orcid, CancellationToken cancel)
    {
        Asked.Enqueue(orcid);
        Threads.Enqueue((Environment.CurrentManagedThreadId, SynchronizationContext.Current));
        return Answer is { } answer ? answer(orcid, cancel) : Task.FromResult(Record(orcid));
    }
}
