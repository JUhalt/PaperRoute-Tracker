using System.Net;
using System.Text;
using System.Text.Json;
using ManuscriptPipeline.Services;

namespace PaperRoute.Desktop.Tests.Stage;

// An assistant that answers as a test says and keeps what it was asked
// (#422, build 7, ASSISTBASE). Nothing leaves the process.
internal sealed class FakeAssistant : IAssistantProvider
{
    private readonly List<AssistantRequest> _asked = [];

    public string ProviderName { get; set; } = "Claude";

    public string Model { get; set; } = "claude-opus-5-5";

    // The answer to the next request; a task a test ends, or one that fails.
    public Func<CancellationToken, Task<AssistantReply>> Answer { get; set; } = _ => Task.FromResult(new AssistantReply { Text = Texts.Answer });

    public IReadOnlyList<AssistantRequest> Asked
    {
        get
        {
            lock (_asked)
            {
                return [.. _asked];
            }
        }
    }

    public Task<AssistantReply> CompleteAsync(AssistantRequest request, CancellationToken cancellationToken)
    {
        lock (_asked)
        {
            _asked.Add(request);
        }

        return Answer(cancellationToken);
    }

    // A fictional journal's instructions and what a model might answer to
    // them: 1.0.x's own (AuthorInstructionsTests.vb:32-62).
    internal static class Texts
    {
        public const string Instructions =
            "Preparing your manuscript\n\n" +
            "Research articles should not exceed 8,000 words, including references. Brief reports are limited to 3,000 words.\n" +
            "Each manuscript must include a structured abstract of no more than 250 words.\n" +
            "Provide up to six keywords.\n" +
            "Remove all identifying information from the manuscript file, which is reviewed double-anonymously.\n" +
            "A data availability statement is required for all articles.\n" +
            "Authors are encouraged to follow the relevant reporting guideline, such as CONSORT or PRISMA.\n" +
            "Figures must be uploaded as separate TIFF or EPS files at 300 dpi or higher.";

        // Found; found, for every type; a number not in its sentence; already
        // in the checklist; optional; not in the text; a repeat; no title.
        public const string Answer = """
            {"requirements":[
            {"title":"Main text of at most 8,000 words","category":"Manuscript","required":true,"applies_to":"Research articles","quote":"Research articles should not exceed 8,000 words, including references."},
            {"title":"Structured abstract of at most 250 words","category":"manuscript","required":true,"applies_to":"All article types","quote":"Each manuscript must include a structured abstract of no more than 250 words."},
            {"title":"Up to 5 keywords","category":"Manuscript","required":true,"applies_to":"","quote":"Provide up to six keywords."},
            {"title":"Data availability statement","category":"Compliance","required":true,"applies_to":"","quote":"A data availability statement is required for all articles."},
            {"title":"Follow a reporting guideline","category":"Compliance","required":false,"applies_to":"","quote":"Authors are encouraged to follow the relevant reporting guideline, such as CONSORT or PRISMA."},
            {"title":"One-page cover letter","category":"Editorial","required":true,"applies_to":"","quote":"Include a one-page cover letter addressed to the editor."},
            {"title":"Data  Availability statement","category":"Compliance","required":true,"applies_to":"","quote":"A data availability statement is required for all articles."},
            {"title":"","category":"Files","required":true,"applies_to":"","quote":"Figures must be uploaded."}
            ]}
            """;
    }
}

// A service under the core's gate: answers as a test says and keeps each
// request as it would have left, with its body and its key. Nothing leaves
// the process.
internal sealed class FakeAssistantServer : HttpMessageHandler
{
    private readonly List<(string Address, string Body, string Key)> _requests = [];

    public Func<HttpResponseMessage> Answer { get; set; } = () => Claude(FakeAssistant.Texts.Answer);

    // Set, an answer waits for it, or for the request's own stop.
    public TaskCompletionSource? Hold { get; set; }

    public IReadOnlyList<(string Address, string Body, string Key)> Requests
    {
        get
        {
            lock (_requests)
            {
                return [.. _requests];
            }
        }
    }

    // An answer of Claude's Messages API; "max_tokens" says that it stopped at
    // its length limit.
    public static HttpResponseMessage Claude(string text, string stopReason = "end_turn") => Json(
        """{"id":"msg_test","type":"message","role":"assistant","model":"claude-opus-5-5","content":[{"type":"text","text":""" + JsonSerializer.Serialize(text) +
        """}],"stop_reason":""" + JsonSerializer.Serialize(stopReason) + ""","stop_sequence":null,"usage":{"input_tokens":10,"output_tokens":5}}""");

    public static HttpResponseMessage Json(string body, HttpStatusCode status = HttpStatusCode.OK) =>
        new(status) { Content = new StringContent(body, Encoding.UTF8, "application/json") };

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        string body = request.Content is null ? string.Empty : await request.Content.ReadAsStringAsync(cancellationToken);
        string key = request.Headers.Authorization?.Parameter
            ?? (request.Headers.TryGetValues("x-api-key", out IEnumerable<string>? values) ? values.First() : string.Empty);
        lock (_requests)
        {
            _requests.Add((request.Method + " " + request.RequestUri, body, key));
        }

        if (Hold is { } hold)
        {
            await hold.Task.WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        return Answer();
    }
}
