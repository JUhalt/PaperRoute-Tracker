using System.Collections.Concurrent;
using System.Net;
using System.Text;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Tests.Stage;

// What a test's citation source was asked: the iD, the published
// manuscripts' DOIs and titles, the option, the works left out before, and
// the thread it was asked on.
internal sealed record CitationsAsked(
    string Orcid,
    IReadOnlyList<(string Doi, string Title)> Manuscripts,
    bool IncludeLinked,
    IReadOnlyList<string> Excluded,
    int Thread,
    SynchronizationContext? Context);

// ORCID and OpenAlex for the tests of Update from OpenAlex (#433, build 18,
// CITATIONS): answers from memory, keeps what it was asked and where, can
// wait until the test lets it go on, and can fail as the core's own source
// fails. No request is made.
internal sealed class FakeCitationSource : ICitationSource
{
    private TaskCompletionSource? _hold;

    public ConcurrentQueue<CitationsAsked> Asked { get; } = new();

    public Func<CitationsAsked, CitationLookup> Answer { get; set; } = asked => CitationAnswers.Usual(asked.Orcid, asked.IncludeLinked);

    public Exception? Failure { get; set; }

    // The core's own progress sentences for a lookup of two DOIs.
    public List<string> Says { get; } = ["Reading the works on your ORCID record...", "Looking up 2 DOIs in OpenAlex (1 of 1)..."];

    // The lookup waits, after it was asked, until Release or a stop.
    public FakeCitationSource Waits()
    {
        _hold = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        return this;
    }

    public void Release() => _hold?.TrySetResult();

    public async Task<CitationLookup> LookupAsync(
        string orcid,
        IEnumerable<(string Doi, string Title)> manuscriptDois,
        bool includeOpenAlexLinked,
        IEnumerable<string> excluded,
        IProgress<string> progress,
        CancellationToken cancellationToken)
    {
        var asked = new CitationsAsked(orcid, [.. manuscriptDois], includeOpenAlexLinked, [.. excluded], Environment.CurrentManagedThreadId, SynchronizationContext.Current);
        Asked.Enqueue(asked);
        foreach (string line in Says)
        {
            progress?.Report(line);
        }

        if (_hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        cancellationToken.ThrowIfCancellationRequested();
        if (Failure is { } failure)
        {
            throw failure;
        }

        return Answer(asked);
    }
}

// Made-up works and lookups. The iD is ORCID's own published example of a
// valid iD; every DOI has the 10.5555 prefix kept for examples.
internal static class CitationAnswers
{
    public const string Orcid = "0000-0002-1825-0097";
    public const string MineDoi = "10.5555/made-up.mine";
    public const string OtherDoi = "10.5555/made-up.other";
    public const string LinkedDoi = "10.5555/made-up.linked";

    public static readonly DateTime Retrieved = new(2026, 10, 16, 9, 30, 0, DateTimeKind.Utc);

    public static CitedWork Work(string doi, string title, int year, string journal, int citations, double? fwci = null, double? percentile = null, string id = "") =>
        new()
        {
            OpenAlexId = id.Length > 0 ? id : "W" + Math.Abs(StringComparer.Ordinal.GetHashCode(doi) % 1000000).ToString(System.Globalization.CultureInfo.InvariantCulture),
            Doi = doi,
            Title = title,
            Year = year,
            Journal = journal,
            CitedByCount = citations,
            CountsByYear = [new YearCount { Year = 2026, Count = citations / 2 }, new YearCount { Year = 2025, Count = citations - (citations / 2) }],
            Fwci = fwci,
            Percentile = percentile,
            InTop10Percent = percentile >= 0.9,
        };

    public static CitationCandidate Candidate(CitedWork work, CitationSection section, bool selected = true, bool excludedBefore = false) =>
        new() { Work = work, Section = section, Selected = selected, ExcludedBefore = excludedBefore };

    public static CitedWork Mine => Work(MineDoi, "A Made-Up Study of Mine", 2024, "Journal of Made-Up Results", 12, 1.47, 0.89, "W101");

    public static CitedWork Other => Work(OtherDoi, "Somebody Else's Made-Up Study", 2021, "Made-Up Letters", 40, 2.5, 0.97, "W102");

    public static CitedWork Linked => Work(LinkedDoi, "A Made-Up Study OpenAlex Links", 2019, "Made-Up Quarterly", 3, id: "W103");

    public static CitationLookup Lookup(string orcid, bool includeLinked, params CitationCandidate[] candidates)
    {
        var lookup = new CitationLookup { Orcid = orcid, RetrievedUtc = Retrieved, IncludeOpenAlexLinked = includeLinked };
        lookup.Candidates.AddRange(candidates);
        return lookup;
    }

    // One work on the ORCID record, one published manuscript of the library,
    // and, when asked for, one work only OpenAlex links to the iD.
    public static CitationLookup Usual(string orcid, bool includeLinked)
    {
        CitationLookup lookup = Lookup(
            orcid,
            includeLinked,
            Candidate(Other, CitationSection.OrcidRecord),
            Candidate(Mine, CitationSection.PaperRouteManuscripts));
        if (includeLinked)
        {
            lookup.Candidates.Add(Candidate(Linked, CitationSection.OpenAlexOnly, selected: false));
            lookup.OpenAlexLinkedTotal = 1;
            lookup.OpenAlexLinkedRead = 1;
        }

        return lookup;
    }
}

// ORCID and OpenAlex under the core's own gate and client (OnlineAccess.
// InnerHandlerFactory): answers for pub.orcid.org and api.openalex.org from
// memory, keeps every request as it would have left, and fails the test's
// run on any other address. No request leaves the process.
internal sealed class CitationsHandler : HttpMessageHandler
{
    public const string OrcidWorks = """
        {"group":[{"external-ids":{"external-id":[{"external-id-type":"doi","external-id-value":"10.5555/made-up.other","external-id-relationship":"self"}]},
        "work-summary":[{"display-index":"1","type":"journal-article","title":{"title":{"value":"Somebody Else's Made-Up Study"}},"publication-date":{"year":{"value":"2021"}}}]}]}
        """;

    public ConcurrentQueue<(string Address, string Method, string Headers)> Requests { get; } = new();

    // What ORCID and OpenAlex answer; a test changes one to fail.
    public Func<HttpRequestMessage, HttpResponseMessage> Orcid { get; set; } = _ => Json(OrcidWorks);

    public Func<HttpRequestMessage, HttpResponseMessage> OpenAlex { get; set; } = request => Json(Works(request));

    // Held after the request was kept, until Release or the run's stop.
    public TaskCompletionSource? Hold { get; set; }

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    // The works OpenAlex has for the DOIs asked for: every made-up one named
    // in the address; for the works linked to an iD, the linked one.
    public static string Works(HttpRequestMessage request)
    {
        string address = Uri.UnescapeDataString(request.RequestUri!.AbsoluteUri);
        var works = new List<string>();
        if (address.Contains("authorships.author.orcid", StringComparison.Ordinal))
        {
            works.Add(Work("W103", CitationAnswers.LinkedDoi, "A Made-Up Study OpenAlex Links", 2019, "Made-Up Quarterly", 3));
        }
        else
        {
            if (address.Contains(CitationAnswers.OtherDoi, StringComparison.Ordinal))
            {
                works.Add(Work("W102", CitationAnswers.OtherDoi, "Somebody Else's Made-Up Study", 2021, "Made-Up Letters", 40));
            }

            if (address.Contains("10.5555/example.anchoring", StringComparison.Ordinal))
            {
                works.Add(Work("W101", "10.5555/example.anchoring", "Example: anchoring effects in clinical risk estimates, a preregistered replication", 2026, "Fictional Open Psychology", 12));
            }
        }

        return "{\"meta\":{\"count\":" + works.Count.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"next_cursor\":null},\"results\":[" + string.Join(",", works) + "]}";
    }

    private static string Work(string id, string doi, string title, int year, string journal, int citations) =>
        "{\"id\":\"https://openalex.org/" + id + "\",\"doi\":\"https://doi.org/" + doi + "\",\"title\":\"" + title + "\",\"publication_year\":"
        + year.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"primary_location\":{\"source\":{\"display_name\":\"" + journal + "\"}},\"cited_by_count\":"
        + citations.ToString(System.Globalization.CultureInfo.InvariantCulture) + ",\"counts_by_year\":[{\"year\":2026,\"cited_by_count\":" + citations.ToString(System.Globalization.CultureInfo.InvariantCulture)
        + "}],\"fwci\":1.47,\"citation_normalized_percentile\":{\"value\":0.89,\"is_in_top_1_percent\":false,\"is_in_top_10_percent\":false}}";

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string headers = string.Join("|", request.Headers.Select(header => header.Key + ": " + string.Join(" ", header.Value)));
        Requests.Enqueue((request.RequestUri!.AbsoluteUri, request.Method.Method, headers));
        if (request.Content is not null || request.Method != HttpMethod.Get || request.RequestUri.Scheme != Uri.UriSchemeHttps)
        {
            throw new InvalidOperationException("A request this test does not answer: " + request.Method.Method + " " + request.RequestUri);
        }

        if (Hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return request.RequestUri.Host switch
        {
            "pub.orcid.org" => Orcid(request),
            "api.openalex.org" => OpenAlex(request),
            _ => throw new InvalidOperationException("A request this test does not answer: " + request.RequestUri),
        };
    }
}
