using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.Desktop.Tests.Keys;
using PaperRoute.Desktop.Tests.Shell;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Online;
using PaperRoute.ViewModels.Shell;
using PaperRoute.ViewModels.Stage;

namespace PaperRoute.Desktop.Tests.Stage;

// The place of a Stage panel on a page (build 7's design, 2.4), the ticker
// it is given, and the gate as the panel sees it (ST7a).
[TestClass]
public sealed class StageSlotTests
{
    [TestInitialize]
    public void Start() => OnlineAccess.ResetForTests();

    [TestCleanup]
    public void End() => OnlineAccess.ResetForTests();

    [TestMethod]
    public void AFinishedRunOnAHiddenPageSaysWhereItsResultsAre()
    {
        var place = new Place();
        FakeRun run = place.Run();
        place.Ui.Do(place.Slot.Hidden);
        run.Finish(FakeResult.Of(new FakeRowSpec("Found", StartsChecked: true)));
        place.WaitFor(() => place.Slot.Panel!.Step == StageStep.Review);
        CollectionAssert.AreEqual(new[] { "Fake Lookup has finished. Its results are on Test Page." }, place.Notices.Notices);

        place.Ui.Do(place.Slot.Shown);
        Assert.IsTrue(place.Slot.Panel!.HasRows, "The review did not wait.");
        place.Ui.Do(() => place.Slot.Panel!.CloseCommand.Execute(null));
        Assert.IsNull(place.Slot.Panel);
        CollectionAssert.AreEqual(new[] { "The.Command" }, place.ClosedBy, "The page is not told which command to go back to.");
        Assert.HasCount(1, place.Notices.Notices, "Closing without applying said something.");

        // A run that failed there says that, and where to read why; one that
        // ends in sight says nothing.
        FakeRun failing = place.Run();
        place.Ui.Do(place.Slot.Hidden);
        failing.Fail(new HttpRequestException("gone"));
        place.WaitFor(() => place.Slot.Panel!.Step == StageStep.Input);
        Assert.AreEqual("Fake Lookup did not finish. Test Page says why.", place.Notices.Notices[^1]);
    }

    [TestMethod]
    public void AnAppliedPanelsOutcomeGoesToTheWindowsLine()
    {
        var place = new Place();
        place.Run().Finish(FakeResult.Of(new FakeRowSpec("Found", StartsChecked: true)));
        place.WaitFor(() => place.Slot.Panel!.Step == StageStep.Review);
        Assert.IsEmpty(place.Notices.Notices, "A run in sight was told of in the window's line.");
        place.Ui.Do(() => place.Slot.Panel!.ApplyCommand.Execute(null));
        place.WaitFor(() => place.Slot.Panel is null);
        CollectionAssert.AreEqual(new[] { "Filled 1 field." }, place.Notices.Notices);
    }

    [TestMethod]
    public void OnePanelAtATimeAndAReplacedLibraryDropsIt()
    {
        var place = new Place();
        FakeRun run = place.Run();
        StageViewModel running = place.Slot.Panel!;
        Assert.IsFalse(place.Slot.Open(new FakeStageAdapter { Service = null }, "Another"), "A panel opened over a run.");
        Assert.AreSame(running, place.Slot.Panel);
        place.Ui.Do(place.Slot.Abandon);
        Assert.IsTrue(run.Run.Cancel.IsCancellationRequested);
        Assert.IsNull(place.Slot.Panel);
        Assert.IsEmpty(place.Notices.Notices);
        run.Finish(FakeResult.Of());
    }

    [TestMethod]
    public void TheTickerTicksEachSecondOnTheInterfaceThreadUntilStopped()
    {
        var clock = new ManualClock();
        var ui = new QueuedUiDispatcher();
        using var ticker = new PostedTicker(clock, ui);
        int ticks = 0;
        ticker.Tick += (_, _) => ticks++;
        clock.Advance(TimeSpan.FromSeconds(3));
        Assert.AreEqual(0, ui.Count, "It ticks before it is started.");

        ticker.Start();
        clock.Advance(TimeSpan.FromSeconds(1));
        Assert.AreEqual(0, ticks, "The tick was raised on the timer's own thread.");
        ui.RunAll();
        clock.Advance(TimeSpan.FromSeconds(1));
        ui.RunAll();
        Assert.AreEqual(2, ticks);

        clock.Advance(TimeSpan.FromSeconds(1));
        ticker.Stop();
        ui.RunAll();
        clock.Advance(TimeSpan.FromSeconds(5));
        ui.RunAll();
        Assert.AreEqual(2, ticks, "It ticks after it was stopped.");
        Assert.AreEqual(clock.GetUtcNow(), ticker.Now);
    }

    [TestMethod]
    public async Task TheGateIsSeenAsThePersonSetIt()
    {
        var session = new MemorySession([], Papers.Today) { SavesSettings = true };
        var gate = new OnlineGate(session);
        var services = new CoreOnlineServices(gate);
        int changes = 0;
        services.Changed += (_, _) => changes++;
        Assert.IsNull(services.BlockReason(OnlineServiceCatalog.Crossref));

        session.Settings.OnlineServices.WorkOffline = true;
        Assert.IsTrue(await gate.SaveSettingsAsync());
        Assert.AreEqual("Work offline is on, so PaperRoute didn't go online. To use DOI lookup (Crossref), turn off Work offline in Settings > Preferences > Online services.",
            services.BlockReason(OnlineServiceCatalog.Crossref));
        Assert.AreEqual(1, changes);

        var unreachable = new HttpRequestException("No such host.");
        foreach ((string? id, string name) in new (string?, string)[]
        {
            (OnlineServiceCatalog.Crossref, "Crossref"), (OnlineServiceCatalog.PublicationCheck, "Crossref"), (OnlineServiceCatalog.OrcidImport, "ORCID"),
            (OnlineServiceCatalog.JournalSuggestions, "OpenAlex"), (OnlineServiceCatalog.JournalFacts, "the journal indexes"), (OnlineServiceCatalog.Citations, "ORCID or OpenAlex"),
        })
        {
            Assert.Contains("couldn't reach " + name + ".", services.DescribeFailure(id, unreachable));
        }

        Assert.AreEqual("Not a workbook.", services.DescribeFailure(null, new InvalidDataException("Not a workbook.")));
    }

    // "Don't ask again" is kept for the feature and the address it is sent to
    // now, once, and the gate follows.
    [TestMethod]
    public async Task DontAskAgainIsKeptForTheServiceSetNow()
    {
        var session = new MemorySession([], Papers.Today) { SavesSettings = true };
        AssistantSettings assistant = session.Settings.OnlineServices.Assistant;
        assistant.Enabled = true;
        assistant.Provider = AssistantProvider.Compatible;
        assistant.Endpoint = "https://models.example/v1";
        assistant.EndpointModel = "example-model";
        var gate = new OnlineGate(session);
        var services = new CoreOnlineServices(gate);
        const string feature = "Draft Cover Letter";
        Assert.IsTrue(services.NeedsBeforeSending(feature));
        await services.KeepDontAskAgainAsync(feature);
        await services.KeepDontAskAgainAsync(feature);
        CollectionAssert.AreEqual(new[] { feature + "|https://models.example:443" }, assistant.ConfirmedUses);
        Assert.IsFalse(services.NeedsBeforeSending(feature));
    }

    // A slot over a session in memory, with a fake adapter's panel.
    private sealed class Place
    {
        public Place()
        {
            var navigator = new Navigator(PageCatalog.Standard, new MemorySession([], Papers.Today), Notices, new QueuedUiDispatcher(), new ManualDebouncer());
            Slot = new StageSlot(navigator.Services, "Test Page") { Online = new FakeOnlineServices(), Ticker = new ManualTicker() };
            Slot.Closed += (_, e) => ClosedBy.Add(e.OpenedBy);
            Slot.Shown();
        }

        public InterfaceThread Ui { get; } = new();

        public NoticeLog Notices { get; } = new();

        public List<string> ClosedBy { get; } = [];

        public StageSlot Slot { get; }

        public void WaitFor(Func<bool> state) => Assert.IsTrue(Ui.RunUntil(state, StageMachineTests.Limit), "The panel did not reach the state waited for.");

        public FakeRun Run()
        {
            var adapter = new FakeStageAdapter();
            Ui.Do(() =>
            {
                Assert.IsTrue(Slot.Open(adapter, "The.Command"));
                Slot.Panel!.RunCommand.Execute(null);
            });
            return adapter.NextRun();
        }
    }
}
