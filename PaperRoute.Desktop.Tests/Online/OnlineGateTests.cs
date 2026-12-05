using System.Net;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Startup;

namespace PaperRoute.Desktop.Tests.Online;

// The online gate (Stage panel design 2.6, ST1): the new interface's one
// caller of the core's OnlineAccess.Configure. Each test builds a
// DiskLibrarySession over a temporary folder of its own, holding the example
// library and the settings the example is seeded with when started with the
// options the test names (as TrialStartup.SeedExample writes them), so the
// person's choices come from a settings file, as in the app. The core's gate is
// process-wide: each test resets it before and after, so no test reads a gate
// another left configured. No request leaves the process: the gate's inner
// handler is the test's own.
[TestClass]
public sealed class OnlineGateTests
{
    private const string Crossref = OnlineServiceCatalog.Crossref;
    private const string Doi = "10.1000/paperroute.test";

    private string _root = string.Empty;

    [TestInitialize]
    public void Start()
    {
        OnlineAccess.ResetForTests();
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-OnlineGate-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TestCleanup]
    public void End()
    {
        OnlineAccess.ResetForTests();
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    // The example started with --work-offline: once the session has loaded
    // its settings, the gate the Navigator made refuses Crossref because Work
    // offline is on, and so does the core's gate, which every lookup passes.
    [TestMethod]
    public async Task TheGateFollowsTheLoadedSettings()
    {
        WriteExample("--example", "--work-offline");
        using DiskLibrarySession session = NewSession();
        var navigator = new Navigator(PageCatalog.Standard, session, new NoticeLog(), new QueuedUiDispatcher(), new ManualDebouncer());
        OnlineGate gate = navigator.Services.Online;
        int changes = 0;
        gate.Changed += (_, _) => changes++;
        Assert.IsNull(gate.BlockReason(Crossref), "Before the load the session holds the default settings, which block nothing.");

        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");

        Assert.IsTrue(session.Settings.OnlineServices.WorkOffline, "The example's settings file does not say Work offline: the test wrote the wrong file.");
        Assert.AreEqual(OnlineBlockReason.WorkOffline, gate.BlockReason(Crossref),
            "After the load, Crossref is not blocked by Work offline: the gate did not follow the loaded settings.");
        Assert.AreEqual(OnlineBlockReason.WorkOffline, OnlineAccess.BlockReason(Crossref),
            "The core's gate, which every lookup passes, does not hold Work offline after the load.");
        Assert.IsTrue(gate.IsWorkingOffline, "The gate does not say Work offline is on.");
        Assert.IsFalse(gate.IsAllowed(Crossref), "The gate allows Crossref while Work offline is on.");
        Assert.AreEqual(1, changes, "The gate raises Changed once after the load.");
    }

    // A service turned off in the settings and saved through the gate is
    // blocked at once, Changed is raised, and the settings file holds it.
    [TestMethod]
    public async Task TheGateFollowsASettingsSave()
    {
        WriteExample("--example");
        using DiskLibrarySession session = NewSession();
        var gate = new OnlineGate(session);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        Assert.IsTrue(gate.IsAllowed(Crossref), "Crossref is blocked before it was turned off.");
        int changes = 0;
        gate.Changed += (_, _) => changes++;

        session.Settings.OnlineServices.TurnedOff.Add(Crossref);
        Assert.IsTrue(await gate.SaveSettingsAsync(), "The settings save failed.");

        Assert.AreEqual(OnlineBlockReason.ServiceOff, gate.BlockReason(Crossref),
            "Crossref, turned off and saved, is still allowed: the gate did not follow the settings save.");
        Assert.AreEqual(OnlineBlockReason.ServiceOff, OnlineAccess.BlockReason(Crossref),
            "The core's gate still allows Crossref after the settings save.");
        Assert.AreEqual(1, changes, "The gate raises Changed once after its settings save.");
        using DiskLibrarySession again = NewSession();
        Assert.IsTrue(await again.LoadAsync(CancellationToken.None), "The second load was refused.");
        CollectionAssert.Contains(again.Settings.OnlineServices.TurnedOff, Crossref, "The settings file does not hold the service turned off.");
    }

    // The example started with Crossref turned off: the gate says why in
    // today's words, and a lookup is refused before anything is sent, with
    // the same words.
    [TestMethod]
    public async Task ABlockedServiceSaysWhyAndSendsNothing()
    {
        WriteExample("--example", "--services-off=" + Crossref);
        using DiskLibrarySession session = NewSession();
        var gate = new OnlineGate(session);
        Assert.IsTrue(await session.LoadAsync(CancellationToken.None), "The load was refused.");
        var inner = new RecordingHandler();
        OnlineAccess.InnerHandlerFactory = () => inner;

        Exception? failure = null;
        try
        {
            await new CrossrefClient().LookupAsync(Doi, CancellationToken.None);
        }
        catch (Exception ex)
        {
            failure = ex;
        }

        Assert.AreEqual(0, inner.Requests, "The inner handler saw a request: a turned-off service went online.");
        const string Why = "DOI lookup (Crossref) is turned off in Settings > Preferences > Online services, so PaperRoute didn't go online.";
        Assert.AreEqual(Why, gate.BlockedMessage(Crossref), "The gate does not say why Crossref cannot be used in today's words.");
        Assert.IsInstanceOfType<OnlineServiceBlockedException>(failure, "The lookup was not refused by the gate.");
        Assert.AreEqual(Why, FailureWords.For(failure!, "Crossref"), "The refused lookup does not read as the gate's reason.");
    }

    // The example's library and the settings its seed writes for the options
    // given (ExampleLibraryService.vb:98-99, through SessionStart's reader).
    private void WriteExample(params string[] options)
    {
        Assert.IsTrue(TrialOptions.TryParse(options, out TrialOptions? parsed, out string? error), error);
        LargeLibraryFixture.WriteExample(_root);
        new AppSettingsService(_root).Save(new AppSettings { OnlineServices = SessionStart.OnlineSettingsFrom(parsed) });
    }

    private DiskLibrarySession NewSession() =>
        new(Path.Combine(_root, "data"), Path.Combine(_root, "library"), _root, LibraryKind.Example, LargeLibraryFixture.Today);

    // Under the gate: counts each request that reaches it and answers "not
    // found", so a request the gate let through fails differently.
    private sealed class RecordingHandler : HttpMessageHandler
    {
        private int _requests;

        public int Requests => Volatile.Read(ref _requests);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _requests);
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.NotFound));
        }
    }
}
