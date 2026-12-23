using System.Text.Json;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.TestFixtures;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Shell.Rail;

// The rail's collapse and its Online button, in the shell's view model (#420,
// build 5, RAILLOOK; Form1.Shell.vb:196-208, 312-361; Form1.Online.vb:45-138):
// Collapse navigation and Expand navigation, the shared settings file's
// NavigationCollapsed read and written without losing any other setting,
// Work offline turned on and off through the setting the core's
// OnlineAccess reads, and the Online button's states in today's words.
[TestClass]
public sealed class RailLookModelTests : StorageCheckedTests
{
    private string _root = string.Empty;

    [TestInitialize]
    public void CreateRoot()
    {
        _root = Path.Combine(Path.GetTempPath(), "PaperRoute-RailLook-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    // The gate is process-wide: each test leaves it as a fresh settings file has it.
    [TestCleanup]
    public void Clean()
    {
        OnlineAccess.Configure(new OnlineServicesSettings());
        try
        {
            Directory.Delete(_root, recursive: true);
        }
        catch (IOException)
        {
            // Left for the system's temporary-file clean-up.
        }
        catch (UnauthorizedAccessException)
        {
            // Left for the system's temporary-file clean-up.
        }
    }

    [TestMethod]
    public async Task CollapseAndExpandChangeTheRailItsToggleAndTheSetting()
    {
        var session = new MemorySession([], Papers.Today) { SavesSettings = true };
        ShellViewModel shell = ShellOver(session);

        var seen = new List<string> { Look(shell, session) };
        await shell.ToggleRailCommand.ExecuteAsync(null);
        seen.Add(Look(shell, session));
        await shell.ToggleRailCommand.ExecuteAsync(null);
        seen.Add(Look(shell, session));

        CollectionAssert.AreEqual(
            new[]
            {
                "collapsed False, toggle \"Collapse navigation\" CollapseRail, summary shown False, setting False",
                "collapsed True, toggle \"Expand navigation\" ExpandRail, summary shown False, setting True",
                "collapsed False, toggle \"Collapse navigation\" CollapseRail, summary shown False, setting False",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // The summary under the brand shows only while the rail is expanded
    // (Form1.Shell.vb:335).
    [TestMethod]
    public async Task TheSummaryShowsOnlyWhileTheRailIsExpanded()
    {
        var session = new MemorySession([], Papers.Today) { SavesSettings = true };
        ShellViewModel shell = ShellOver(session);
        shell.Board.Render();
        Assert.IsTrue(shell.ShowsRailSummary, shell.RailSummary);

        await shell.ToggleRailCommand.ExecuteAsync(null);

        Assert.IsFalse(shell.ShowsRailSummary, "The summary shows on a collapsed rail.");
    }

    // A count is a pill beside the label, and a dot on the icon while the
    // rail is collapsed (RailItems.vb:80-91, 98-128); what a screen reader
    // reads keeps the number either way.
    [TestMethod]
    public async Task ACountIsAPillOnAnExpandedRailAndADotOnACollapsedOne()
    {
        var session = new MemorySession([], Papers.Today) { SavesSettings = true };
        ShellViewModel shell = ShellOver(session);
        RailItemViewModel deadlines = shell.DeadlinesItem;
        deadlines.Count = 3;
        var seen = new List<string> { CountLook(deadlines) };

        await shell.ToggleRailCommand.ExecuteAsync(null);
        seen.Add(CountLook(deadlines));
        deadlines.Count = 0;
        seen.Add(CountLook(deadlines));
        await shell.ToggleRailCommand.ExecuteAsync(null);
        deadlines.Count = 1;
        seen.Add(CountLook(deadlines));

        CollectionAssert.AreEqual(
            new[]
            {
                "pill True, dot False, \"Deadlines (Ctrl+4), 3 due\"",
                "pill False, dot True, \"Deadlines (Ctrl+4), 3 due\"",
                "pill False, dot False, \"\"",
                "pill True, dot False, \"Deadlines (Ctrl+4), 1 due\"",
            },
            seen,
            string.Join(Environment.NewLine, seen));
    }

    // At start the rail is as the settings hold it (Form1.vb:668).
    [TestMethod]
    public void TheRailStartsAsTheSettingsHoldIt()
    {
        var session = new MemorySession([], Papers.Today, new AppSettings { NavigationCollapsed = true });

        ShellViewModel shell = ShellOver(session);

        Assert.IsTrue(shell.IsRailCollapsed);
        Assert.AreEqual(RailWords.Expand, shell.RailToggleName);
    }

    // A load replaces the settings: the rail follows what it read.
    [TestMethod]
    public void ARailFollowsTheSettingsALoadRead()
    {
        var session = new MemorySession([], Papers.Today);
        ShellViewModel shell = ShellOver(session);
        Assert.IsFalse(shell.IsRailCollapsed);

        session.Settings = new AppSettings { NavigationCollapsed = true };
        session.RaiseChanged();

        Assert.IsTrue(shell.IsRailCollapsed, "The rail did not follow the settings the load read.");
    }

    // A library that cannot save its settings (a snapshot) keeps the choice
    // for the session, and nothing is said: a layout preference never blocks
    // work (Form1.Shell.vb:356-360).
    [TestMethod]
    public async Task ARefusedSaveKeepsTheChoiceForTheSessionAndSaysNothing()
    {
        var session = new MemorySession([], Papers.Today) { Kind = LibraryKind.Snapshot, SavesSettings = false };
        ShellViewModel shell = ShellOver(session);
        string before = shell.Notice;

        await shell.ToggleRailCommand.ExecuteAsync(null);

        Assert.IsTrue(shell.IsRailCollapsed);
        Assert.AreEqual(before, shell.Notice, "A refused layout save said something.");
    }

    // The round trip: the choice written to the shared settings file, every
    // setting 1.0.x wrote there kept as it was, and read back by a new session.
    [TestMethod]
    public async Task TheChoiceIsSavedToTheSettingsFileKeepingEveryOtherSetting()
    {
        LargeLibraryFixture.WriteExample(_root);
        string file = Path.Combine(_root, "settings.json");
        await File.WriteAllTextAsync(file, OneZeroSettings);

        using (DiskLibrarySession session = Open())
        {
            await session.LoadAsync(CancellationToken.None);
            ShellViewModel shell = ShellOver(session);
            Assert.IsFalse(shell.IsRailCollapsed);

            await shell.ToggleRailCommand.ExecuteAsync(null);
        }

        using JsonDocument written = JsonDocument.Parse(await File.ReadAllTextAsync(file));
        using JsonDocument original = JsonDocument.Parse(OneZeroSettings);
        Assert.IsTrue(written.RootElement.GetProperty("NavigationCollapsed").GetBoolean(), "The choice was not written.");
        var lost = new List<string>();
        foreach (JsonProperty setting in original.RootElement.EnumerateObject().Where(setting => setting.Name != "NavigationCollapsed"))
        {
            if (!written.RootElement.TryGetProperty(setting.Name, out JsonElement now))
            {
                lost.Add(setting.Name + " is gone");
            }
            else if (setting.Name == "OnlineServices")
            {
                if (now.GetProperty("WorkOffline").GetBoolean() || string.Join(",", now.GetProperty("TurnedOff").EnumerateArray().Select(id => id.GetString())) != "crossref,citations")
                {
                    lost.Add("OnlineServices changed: " + now.GetRawText());
                }
            }
            else if (setting.Value.GetRawText() != now.GetRawText())
            {
                lost.Add($"{setting.Name}: {setting.Value.GetRawText()} became {now.GetRawText()}");
            }
        }

        Assert.IsEmpty(lost, string.Join(Environment.NewLine, lost));

        using DiskLibrarySession again = Open();
        await again.LoadAsync(CancellationToken.None);
        Assert.IsTrue(ShellOver(again).IsRailCollapsed, "A new session's rail is not collapsed.");
    }

    // A collapse while a load runs is written into the settings the load read
    // (ILibrarySession.SaveSettingsAsync), and the load does not undo it.
    [TestMethod]
    public async Task ACollapseDuringALoadIsWrittenIntoTheSettingsItRead()
    {
        string file = Path.Combine(_root, "settings.json");
        await File.WriteAllTextAsync(file, "{ \"NavigationCollapsed\": false, \"RevisionWarningDays\": 21 }");
        using var gate = new ManualResetEventSlim();
        using var entered = new ManualResetEventSlim();
        using var session = new DiskLibrarySession(
            Path.Combine(_root, "data"),
            Path.Combine(_root, "library"),
            _root,
            LibraryKind.Example,
            LargeLibraryFixture.Today,
            prepare: () =>
            {
                entered.Set();
                gate.Wait(TimeSpan.FromSeconds(60));
            },
            snapshot: null);
        ShellViewModel shell = ShellOver(session);

        Task<bool> load = session.LoadAsync(CancellationToken.None);
        Assert.IsTrue(entered.Wait(TimeSpan.FromSeconds(30)), "The load did not start.");
        Task toggle = shell.ToggleRailCommand.ExecuteAsync(null);
        Assert.IsTrue(shell.IsRailCollapsed, "The rail did not collapse at once.");
        gate.Set();
        Assert.IsTrue(await load);
        await toggle.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.IsTrue(shell.IsRailCollapsed, "The load undid the collapse.");
        Assert.IsTrue(session.Settings.NavigationCollapsed, "The settings in use lost the collapse.");
        using JsonDocument written = JsonDocument.Parse(await File.ReadAllTextAsync(file));
        Assert.IsTrue(written.RootElement.GetProperty("NavigationCollapsed").GetBoolean(), "The file lost the collapse.");
        Assert.AreEqual(21, written.RootElement.GetProperty("RevisionWarningDays").GetInt32(), "The file lost a setting the load read.");
    }

    // Work Offline on and off (Form1.Online.vb:109-127): the setting the
    // core's OnlineAccess reads, saved; every online feature then says it is
    // off; the rail's Online button and its menu's check follow; the status
    // line says today's words.
    [TestMethod]
    public async Task WorkOfflineTurnsEveryOnlineFeatureOffAndOnAgain()
    {
        LargeLibraryFixture.WriteExample(_root);
        string file = Path.Combine(_root, "settings.json");
        using DiskLibrarySession session = Open();
        await session.LoadAsync(CancellationToken.None);
        ShellViewModel shell = ShellOver(session);
        Assert.IsFalse(OnlineAccess.IsWorkingOffline);

        await shell.SetWorkOfflineAsync(true);

        Assert.IsTrue(OnlineAccess.IsWorkingOffline, "The gate is not working offline.");
        Assert.AreEqual(OnlineBlockReason.WorkOffline, OnlineAccess.BlockReason(OnlineServiceCatalog.Crossref));
        Assert.IsNotNull(shell.Services.Online.BlockedMessage(OnlineServiceCatalog.JournalFacts), "Journal facts do not say they are off.");
        Assert.AreEqual(RailWords.NowOffline, shell.Notice);
        Assert.IsTrue(shell.WorkOfflineItem.IsChecked);
        Assert.IsTrue(shell.IsWorkingOffline);
        Assert.AreEqual(
            "Working offline, Offline, Info, \"Working offline: PaperRoute contacts no online service. Opens a menu to work offline or review Online services.\", \"Working offline: PaperRoute contacts no online service. Choose to work offline or review Online services.\"",
            Face(shell.OnlineItem));
        using (JsonDocument written = JsonDocument.Parse(await File.ReadAllTextAsync(file)))
        {
            Assert.IsTrue(written.RootElement.GetProperty("OnlineServices").GetProperty("WorkOffline").GetBoolean(), "Work offline was not saved.");
        }

        await ((CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)shell.WorkOfflineItem.Command).ExecuteAsync(null);

        Assert.IsFalse(OnlineAccess.IsWorkingOffline, "The gate is still working offline.");
        Assert.IsNull(OnlineAccess.BlockReason(OnlineServiceCatalog.Crossref));
        Assert.AreEqual(RailWords.NowOnline, shell.Notice);
        Assert.IsFalse(shell.WorkOfflineItem.IsChecked);
        Assert.AreEqual("Online, Online, Success", Face(shell.OnlineItem).Split(", \"")[0]);
        using (JsonDocument written = JsonDocument.Parse(await File.ReadAllTextAsync(file)))
        {
            Assert.IsFalse(written.RootElement.GetProperty("OnlineServices").GetProperty("WorkOffline").GetBoolean(), "Work offline off was not saved.");
        }

        // A new session reads it back through the gate as today's start does.
        await shell.SetWorkOfflineAsync(true);
        OnlineAccess.Configure(new OnlineServicesSettings());
        using DiskLibrarySession again = Open();
        await again.LoadAsync(CancellationToken.None);
        ShellViewModel next = ShellOver(again);
        Assert.IsTrue(OnlineAccess.IsWorkingOffline, "A new session's gate is not working offline.");
        Assert.AreEqual(RailWords.WorkingOffline, next.OnlineItem.Label);
    }

    // Where the choice cannot be saved (a snapshot), the gate follows it all
    // the same, and the line says it lasts until PaperRoute closes.
    [TestMethod]
    public async Task WorkOfflineThatCannotBeSavedLastsForTheSession()
    {
        var session = new MemorySession([], Papers.Today) { Kind = LibraryKind.Snapshot, SavesSettings = false };
        ShellViewModel shell = ShellOver(session);

        await shell.SetWorkOfflineAsync(true);

        Assert.IsTrue(OnlineAccess.IsWorkingOffline);
        Assert.AreEqual(RailWords.NowOffline + RailWords.NotKept, shell.Notice);
        Assert.AreEqual(
            "Working offline. PaperRoute won't contact any online service until you turn Work Offline off. PaperRoute couldn't save this choice, so it lasts until PaperRoute closes.",
            shell.Notice);

        await shell.SetWorkOfflineAsync(false);

        Assert.IsFalse(OnlineAccess.IsWorkingOffline);
        Assert.AreEqual("Online services are available again. PaperRoute couldn't save this choice, so it lasts until PaperRoute closes.", shell.Notice);
    }

    // The Online button's states in today's words (Form1.Online.vb:51-72):
    // online; online with services turned off, by name, the assistant's never
    // among them; with the AI assistant on; and working offline. Each follows
    // a settings save through the gate's Changed.
    [TestMethod]
    public async Task TheOnlineButtonSaysTheStateAsTodaysDoes()
    {
        var session = new MemorySession([], Papers.Today);
        ShellViewModel shell = ShellOver(session);
        var seen = new List<string> { Face(shell.OnlineItem) };

        session.Settings.OnlineServices.TurnedOff = [OnlineServiceCatalog.Crossref, OnlineServiceCatalog.Citations, OnlineServiceCatalog.AssistantClaude];
        await shell.Services.Online.SaveSettingsAsync();
        seen.Add(Face(shell.OnlineItem));

        session.Settings.OnlineServices.TurnedOff = [];
        session.Settings.OnlineServices.Assistant = new AssistantSettings { Enabled = true, Provider = AssistantProvider.Claude };
        await shell.Services.Online.SaveSettingsAsync();
        seen.Add(Face(shell.OnlineItem));

        session.Settings.OnlineServices.WorkOffline = true;
        await shell.Services.Online.SaveSettingsAsync();
        seen.Add(Face(shell.OnlineItem));

        const string Online = "Online: PaperRoute goes online for the features listed in Online services";
        CollectionAssert.AreEqual(
            new[]
            {
                $"Online, Online, Success, \"{Online}. Opens a menu to work offline or review Online services.\", \"{Online}. Choose to work offline or review Online services.\"",
                $"Online, Online, Success, \"{Online} (turned off: DOI lookup (Crossref), Your citations (ORCID and OpenAlex)). Opens a menu to work offline or review Online services.\", \"{Online} (turned off: DOI lookup (Crossref), Your citations (ORCID and OpenAlex)). Choose to work offline or review Online services.\"",
                $"Online, Online, Success, \"{Online}. AI assistant: on (Claude). Opens a menu to work offline or review Online services.\", \"{Online}. AI assistant: on (Claude). Choose to work offline or review Online services.\"",
                "Working offline, Offline, Info, \"Working offline: PaperRoute contacts no online service. Opens a menu to work offline or review Online services.\", \"Working offline: PaperRoute contacts no online service. Choose to work offline or review Online services.\"",
            },
            seen,
            string.Join(Environment.NewLine, seen));
        Assert.AreEqual("Rail.Online", shell.OnlineItem.AutomationId, "The Online button's automation id changed with its icon.");
        Assert.AreEqual(shell.OnlineItem.Description, shell.OnlineItem.HelpText, "A screen reader does not read the state.");
    }

    // The button's menu, which a press opens: Work Offline, a check
    // with today's tooltip, then Online Services..., which opens what a press
    // opened (Form1.Online.vb:85).
    [TestMethod]
    public async Task TheOnlineButtonsMenuHoldsWorkOfflineAndOnlineServices()
    {
        var session = new MemorySession([], Papers.Today);
        ShellViewModel shell = ShellOver(session);

        Assert.AreEqual("Online", string.Join(", ", shell.RailPages.Concat(shell.RailCommands).Where(item => item.HasMenu).Select(item => item.Label)), "The items with a menu of their own.");
        shell.OnlineItem.Menu[1].Command.Execute(null);
        await Task.Yield();

        Assert.AreEqual(new PageRequest(PageKey.Settings, Section: ShellViewModel.OnlineSection), shell.Navigator.Current);
        Assert.AreEqual("Work Offline (choice True): Stop every online service, update checks included, until you turn this off. | Online Services... (choice False): ",
            string.Join(" | ", shell.OnlineItem.Menu.Select(item => $"{item.Header} (choice {item.IsChoice}): {item.ToolTip}")));
        Assert.AreSame(shell.WorkOfflineItem, shell.OnlineItem.Menu[0]);
    }

    // 1.0.x's settings file, as its AppSettingsService writes it: every setting
    // changed from its default but the rail's.
    private const string OneZeroSettings = """
        {
          "Appearance": "Dark",
          "FileDrawerSuggestionThreshold": 5,
          "LongReviewThresholdDays": 120,
          "RevisionWarningDays": 10,
          "RecentRejectionThresholdDays": 45,
          "ReminderNotificationsEnabled": true,
          "ReminderNotificationDaysAhead": 7,
          "LastReminderNotificationDate": "2026-11-30T00:00:00",
          "UpdateChannel": "Preview",
          "CheckForUpdatesAutomatically": false,
          "OnlineServices": {
            "WorkOffline": false,
            "TurnedOff": [
              "crossref",
              "citations"
            ]
          },
          "NavigationCollapsed": false
        }
        """;

    private static ShellViewModel ShellOver(ILibrarySession session)
    {
        var board = new BoardViewModel(session, new ManualDebouncer(), new QueuedUiDispatcher());
        return new ShellViewModel(session, board, PageCatalog.Standard, new QueuedUiDispatcher(), new ManualDebouncer());
    }

    private static string Look(ShellViewModel shell, MemorySession session) =>
        $"collapsed {shell.IsRailCollapsed}, toggle \"{shell.RailToggleName}\" {shell.RailToggleGlyph}, summary shown {shell.ShowsRailSummary}, setting {session.Settings.NavigationCollapsed}";

    private static string CountLook(RailItemViewModel item) =>
        $"pill {item.ShowsCountPill}, dot {item.ShowsCountDot}, \"{item.HelpText}\"";

    private static string Face(RailItemViewModel item) =>
        $"{item.Label}, {item.Glyph}, {item.Tone}, \"{item.Description}\", \"{item.ToolTip}\"";

    private DiskLibrarySession Open() => new(
        Path.Combine(_root, "data"),
        Path.Combine(_root, "library"),
        _root,
        LibraryKind.Example,
        LargeLibraryFixture.Today);
}
