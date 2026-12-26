using System.Net;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Updates;

namespace PaperRoute.Desktop.Tests.Updates;

// The updater's downloads behind the Online services gate (GatedDownloader),
// run as Velopack runs them: tried once more on a connection the network has
// forgotten (#339), sent only to GitHub's own hosts through every redirect,
// and refused, with nothing sent, while Work offline is on or the update
// check is turned off (#86). The core's OnlineServicesTests hold the same
// rules of the gate's own client. The gate is process-wide, so each test
// resets it before and after; no request leaves the process, as what lies
// under the gate is the test's own (ScriptedNetwork).
[TestClass]
public sealed class GatedDownloaderTests
{
    private const string Releases = "https://api.github.com/repos/JUhalt/PaperRoute-Tracker/releases";
    private const string Feed = "https://github.com/JUhalt/PaperRoute-Tracker/releases/download/v0.9.0/releases.win.json";

    [TestInitialize]
    public void Start() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void End() => OnlineAccess.ResetForTests();

    // After a computer or a virtual machine resumes, the first request can
    // fail on a connection that is gone: the check is sent once more, to the
    // address as Velopack wrote it, letter case included.
    [TestMethod]
    public async Task ACheckOnAForgottenConnectionIsSentOnceMore()
    {
        ScriptedNetwork network = UseNetwork((request, sent) => sent == 1
            ? throw new HttpRequestException(HttpRequestError.ConnectionError, "An existing connection was forcibly closed by the remote host.", new IOException("reset"))
            : Ok("[]"));

        Assert.AreEqual("[]", await new GatedDownloader().DownloadString(Releases, null, 1));
        CollectionAssert.AreEqual(new[] { Releases, Releases }, network.Addresses);
    }

    // GitHub answers a download with a redirect to its own file host, which
    // is followed, under PaperRoute's one user agent.
    [TestMethod]
    public async Task ADownloadFollowsGitHubToItsOwnFileHost()
    {
        ScriptedNetwork network = UseNetwork((request, sent) => request.RequestUri!.Host == "github.com"
            ? Redirect("https://release-assets.githubusercontent.com/asset/1")
            : Ok("release"));

        byte[] read = await new GatedDownloader().DownloadBytes(Feed, null, 1);

        Assert.AreEqual("release", System.Text.Encoding.UTF8.GetString(read));
        CollectionAssert.AreEqual(new[] { Feed, "https://release-assets.githubusercontent.com/asset/1" }, network.Addresses);
        CollectionAssert.AreEqual(new[] { OnlineAccess.UserAgent(), OnlineAccess.UserAgent() }, network.UserAgents);
    }

    // A redirect to any other host is refused by its name, and nothing is
    // sent there, whichever of the three downloads Velopack asks for.
    [TestMethod]
    public async Task ADownloadSentToAnotherHostIsRefused()
    {
        ScriptedNetwork network = UseNetwork((request, sent) => Redirect("https://downloads.example.net/PaperRoute-Setup.exe"));
        string target = NewTarget();

        foreach (Func<Task> download in Downloads(Feed, target))
        {
            OnlineServiceBlockedException refused = await Assert.ThrowsExactlyAsync<OnlineServiceBlockedException>(download);
            Assert.Contains("downloads.example.net", refused.Message);
        }

        // Velopack asks for an address that failed once more in lower case.
        Assert.IsGreaterThanOrEqualTo(3, network.Addresses.Count);
        Assert.IsEmpty(network.Addresses.Where(address => !string.Equals(address, Feed, StringComparison.OrdinalIgnoreCase)), "A request went to the other host.");
        Assert.IsFalse(File.Exists(target) && new FileInfo(target).Length > 0, "A file of the other host was written.");
        File.Delete(target);
    }

    // Work offline, or the update check turned off: every download is
    // refused with its reason before anything is sent.
    [TestMethod]
    [DataRow(true, DisplayName = "Work offline is on")]
    [DataRow(false, DisplayName = "The update check is turned off")]
    public async Task ARefusedDownloadSendsNothing(bool offline)
    {
        ScriptedNetwork network = UseNetwork((request, sent) => Ok("release"));
        var settings = new OnlineServicesSettings { WorkOffline = offline };
        if (!offline)
        {
            settings.TurnedOff.Add(OnlineServiceCatalog.Updates);
        }

        OnlineAccess.Configure(settings);
        string target = NewTarget();
        foreach (Func<Task> download in Downloads(Releases, target))
        {
            OnlineServiceBlockedException refused = await Assert.ThrowsExactlyAsync<OnlineServiceBlockedException>(download);
            Assert.AreEqual(offline ? OnlineBlockReason.WorkOffline : OnlineBlockReason.ServiceOff, refused.Reason);
        }

        Assert.IsEmpty(network.Addresses, "A refused download was sent.");
        Assert.IsFalse(File.Exists(target), "A refused download made its file.");
    }

    // The three downloads Velopack makes: the list of releases, a feed and a
    // package.
    private static Func<Task>[] Downloads(string address, string target) =>
    [
        () => new GatedDownloader().DownloadString(address, null, 1),
        () => new GatedDownloader().DownloadBytes(address, null, 1),
        () => new GatedDownloader().DownloadFile(address, target, _ => { }, null, 1, CancellationToken.None),
    ];

    private static string NewTarget() => Path.Combine(Path.GetTempPath(), "PaperRoute-GatedDownloader-" + Guid.NewGuid().ToString("N") + ".tmp");

    private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };

    private static HttpResponseMessage Redirect(string address)
    {
        var response = new HttpResponseMessage(HttpStatusCode.Found);
        response.Headers.Location = new Uri(address);
        return response;
    }

    private static ScriptedNetwork UseNetwork(Func<HttpRequestMessage, int, HttpResponseMessage> answer)
    {
        var network = new ScriptedNetwork(answer);
        OnlineAccess.InnerHandlerFactory = () => network;
        return network;
    }

    // Under the gate: keeps each request that reaches it, and answers as the
    // test says, given the request and how many were sent.
    private sealed class ScriptedNetwork(Func<HttpRequestMessage, int, HttpResponseMessage> answer) : HttpMessageHandler
    {
        public List<string> Addresses { get; } = [];

        public List<string> UserAgents { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Addresses.Add(request.RequestUri!.AbsoluteUri);
            UserAgents.Add(request.Headers.UserAgent.ToString());
            HttpResponseMessage response = answer(request, Addresses.Count);
            response.RequestMessage = request;
            return Task.FromResult(response);
        }
    }
}
