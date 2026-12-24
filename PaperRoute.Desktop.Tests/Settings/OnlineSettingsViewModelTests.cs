using System.Net;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Settings;

// The Settings page's Online services and AI assistant tabs (#435, build 20,
// SETTINGSONLINE; #375): today's two cards of Preferences
// (SettingsForm.vb:744-1160) as part of the page's one copy and one Save.
// Work offline through the online gate and the rail, each service's switch,
// a key added, replaced and removed in the key store only after the settings
// are saved, the assistant's choices and what Save refuses, Test Connection
// through the core's own connection test, a failed save, a read-only library
// and a busy one. The key store is the test's own and the network is the
// test's own (KeyStoreDoubleTests, FakeModelServer): no test reads this
// computer's keys or goes online. Every key here is made up.
[TestClass]
public sealed class OnlineSettingsViewModelTests : KeyStoreDoubleTests
{
    private const string Here = "http://localhost:11434/v1";
    private const string HereOrigin = "http://localhost:11434";

    // Both tabs are built: each shows today's parts in today's words.
    [TestMethod]
    public void BothTabsAreBuiltInTodaysWords()
    {
        var harness = new OnlineSettingsHarness(new SettingsSession());
        OnlineSettingsViewModel online = harness.Online;

        Assert.AreEqual(
            string.Join(" ", OnlineServiceCatalog.Services.Select(service => service.Id)),
            string.Join(" ", online.Services.Select(row => row.Id)),
            "The services are the catalog's, in its order.");
        Assert.HasCount(9, online.Services);
        Assert.AreEqual(
            "updates crossref publication-check orcid-import journal-facts journal-suggestions citations",
            string.Join(" ", online.Services.Where(row => row.HasSwitch).Select(row => row.Id)));
        Assert.AreEqual("DOI lookup (Crossref)", Row(online, OnlineServiceCatalog.Crossref).Name);
        Assert.AreEqual("Settings.Service.crossref", Row(online, OnlineServiceCatalog.Crossref).AutomationId);
        foreach (OnlineServiceRow row in online.Services)
        {
            string[] lines = row.Details.Split(Environment.NewLine);
            Assert.HasCount(3, lines, row.Id);
            Assert.IsTrue(lines[0].StartsWith("Contacts: ", StringComparison.Ordinal) && lines[1].StartsWith("Sends: ", StringComparison.Ordinal)
                && lines[2].StartsWith("When: ", StringComparison.Ordinal), row.Details);
            Assert.DoesNotContain("Preferences", row.Details, "1.1's Preferences are the Settings page.");
            Assert.IsTrue(row.IsOn && row.CanSwitch, row.Id + " starts on, and its switch can be changed.");
            StringAssert.StartsWith(row.SendsText, "Sends ");
        }

        foreach (OnlineServiceRow assistant in online.Services.Where(row => row.IsAssistant))
        {
            Assert.AreEqual("Off until turned on under AI assistant.", assistant.StateLine);
        }

        Assert.Contains("Test Connection in Settings sends only the key", Row(online, OnlineServiceCatalog.AssistantClaude).Details);
        Assert.AreEqual("Work offline", OnlineSettingsViewModel.WorkOfflineText);
        Assert.AreEqual("Stops every service below, update checks included. Your choices below are kept for when you turn it off.", OnlineSettingsViewModel.WorkOfflineHelp);
        Assert.AreEqual("Turn on the AI assistant", OnlineSettingsViewModel.TurnOnText);
        Assert.AreEqual("Off until you turn it on. Each window shows what it will send before sending, and nothing changes until you accept a suggestion.", OnlineSettingsViewModel.AssistantIntro);
        Assert.AreEqual("Claude (Anthropic), with your own key", OnlineSettingsViewModel.ClaudeChoiceText);
        Assert.AreEqual("Another server, or a model on this computer (OpenAI-compatible)", OnlineSettingsViewModel.ServerChoiceText);
        Assert.AreEqual("Test Connection", OnlineSettingsViewModel.TestConnectionText);
        Assert.AreEqual("Forget Don't Ask Again Choices", OnlineSettingsViewModel.ForgetText);

        Assert.IsFalse(online.WorkOffline);
        Assert.IsTrue(online.AutomaticChecksAllowed);
        Assert.AreEqual(
            "Not added: Add Key... | Not added: Add Claude Key... | Not added: Add Server Key...",
            string.Join(" | ", online.Keys.Select(key => key.StatusText + ": " + key.AddText)));
        Assert.IsTrue(online.OpenAlexKey.BeginEntryCommand.CanExecute(null), "The OpenAlex key can be added at once.");
        Assert.IsFalse(online.ClaudeKey.BeginEntryCommand.CanExecute(null), "A Claude key is added once the assistant is on with Claude.");
        Assert.IsFalse(online.ServerKey.BeginEntryCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, online.WhyNot);
        Assert.IsFalse(harness.Page.IsEdited, "Reading the settings and the stored keys is no edit.");
    }

    // A section a link names opens its tab.
    [TestMethod]
    public void ALinkToOnlineOrAssistantOpensItsTab()
    {
        Assert.AreEqual(2, new OnlineSettingsHarness(new SettingsSession(), section: SettingsPageViewModel.OnlineSection).Page.SelectedTabIndex);
        Assert.AreEqual(3, new OnlineSettingsHarness(new SettingsSession(), section: SettingsPageViewModel.AssistantSection).Page.SelectedTabIndex);
    }

    // Work offline ticked on the page is saved with Save, through the online
    // gate: the core's OnlineAccess then refuses every service, and the
    // rail's Online button says Working offline. The rail's own Work Offline,
    // used while the page shows, moves the page's copy with it and is no edit.
    [TestMethod]
    public void WorkOfflineIsSavedThroughTheGateAndTheRailFollows()
    {
        MemorySession session = new MemorySession([], Papers.Today) { SavesSettings = true }.Writable();
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);
        Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.OnlineSection)).GetAwaiter().GetResult(), "Settings did not show.");
        var page = (SettingsPageViewModel)shell.CurrentPage;
        Assert.AreEqual(RailWords.Online, shell.OnlineItem.Label);

        page.Online.WorkOffline = true;
        Assert.IsTrue(page.IsEdited);
        Assert.IsFalse(OnlineAccess.IsWorkingOffline, "Nothing changes before Save.");
        Assert.IsFalse(page.Online.Services.Any(row => row.CanSwitch), "The switches are off while Work offline is ticked.");
        Assert.IsTrue(page.Online.Services.All(row => row.IsOn), "The switches keep their choices.");
        Assert.IsFalse(page.Online.AutomaticChecksAllowed, "The start-up update check cannot be chosen while Work offline is ticked.");

        page.SaveAsync().GetAwaiter().GetResult();
        Assert.IsTrue(session.Settings.OnlineServices.WorkOffline);
        Assert.IsTrue(OnlineAccess.IsWorkingOffline, "The core's gate does not hold Work offline after Save.");
        Assert.AreEqual(OnlineBlockReason.WorkOffline, OnlineAccess.BlockReason(OnlineServiceCatalog.Crossref));
        Assert.AreEqual(RailWords.WorkingOffline, shell.OnlineItem.Label);
        Assert.IsTrue(shell.OnlineItem.IsInfoTone);
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, shell.Notice);
        Assert.IsFalse(page.IsEdited);

        // The rail's Work Offline, while the page shows.
        shell.SetWorkOfflineAsync(false).GetAwaiter().GetResult();
        Assert.IsFalse(page.Online.WorkOffline, "The page's copy did not follow the rail.");
        Assert.IsFalse(page.IsEdited, "Following the rail is no edit.");
        Assert.IsTrue(page.Online.Services.All(row => row.CanSwitch));
        Assert.AreEqual(RailWords.Online, shell.OnlineItem.Label);

        // An edit made on the page is kept when the rail changes Work offline,
        // and a later Save writes the rail's choice, not the old one.
        Row(page.Online, OnlineServiceCatalog.Crossref).IsOn = false;
        shell.SetWorkOfflineAsync(true).GetAwaiter().GetResult();
        Assert.IsTrue(page.Online.WorkOffline);
        Assert.IsTrue(page.IsEdited);
        Assert.IsFalse(Row(page.Online, OnlineServiceCatalog.Crossref).IsOn, "The rail's change dropped an edit.");
        page.SaveAsync().GetAwaiter().GetResult();
        Assert.IsTrue(session.Settings.OnlineServices.WorkOffline);
        CollectionAssert.AreEqual(new[] { OnlineServiceCatalog.Crossref }, session.Settings.OnlineServices.TurnedOff);
        Assert.AreEqual(RailWords.WorkingOffline, shell.OnlineItem.Label);
    }

    // Each service's switch is saved, and the gate follows it; a service this
    // version does not know stays turned off, as the file had it; the AI
    // assistant's services are never among those turned off.
    [TestMethod]
    public void EachServiceSwitchIsSavedAndTheGateFollows()
    {
        const string Later = "a-service-of-a-later-version";
        var settings = new AppSettings();
        settings.OnlineServices.TurnedOff.Add(Later);
        settings.OnlineServices.TurnedOff.Add(OnlineServiceCatalog.Crossref);
        var session = new SettingsSession(settings);
        var harness = new OnlineSettingsHarness(session);
        OnlineSettingsViewModel online = harness.Online;
        Assert.AreEqual(
            OnlineServiceCatalog.Crossref,
            string.Join(" ", online.Services.Where(row => !row.IsOn).Select(row => row.Id)),
            "The page shows the services the file turned off.");
        Assert.IsFalse(harness.Page.IsEdited);

        foreach (OnlineServiceRow row in online.Services.Where(row => row.HasSwitch))
        {
            bool wasOn = row.IsOn;
            row.IsOn = false;
            Assert.AreEqual(wasOn, harness.Page.IsEdited, row.Id + ": turning a switch off is an edit, and only that.");
            harness.Save();
            Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice, row.Id);
            CollectionAssert.Contains(session.Settings.OnlineServices.TurnedOff, row.Id);
            Assert.AreEqual(OnlineBlockReason.ServiceOff, OnlineAccess.BlockReason(row.Id), row.Id + " is still allowed by the gate.");
            Assert.IsFalse(row.IsOn, row.Id + ": the page shows the switch on again after Save.");
        }

        CollectionAssert.Contains(session.Settings.OnlineServices.TurnedOff, Later, "A service this version does not know was dropped.");
        Assert.IsFalse(online.AutomaticChecksAllowed, "With the update check turned off, the start-up check cannot be chosen.");
        Assert.AreEqual(
            Later + " updates crossref publication-check orcid-import journal-facts journal-suggestions citations",
            string.Join(" ", session.Settings.OnlineServices.TurnedOff),
            "The services turned off are the unknown one, then the page's in its order.");

        // Work offline keeps the choices.
        online.WorkOffline = true;
        harness.Save();
        Assert.HasCount(8, session.Settings.OnlineServices.TurnedOff);
        online.WorkOffline = false;

        foreach (OnlineServiceRow row in online.Services.Where(row => row.HasSwitch))
        {
            row.IsOn = true;
        }

        harness.Save();
        CollectionAssert.AreEqual(new[] { Later }, session.Settings.OnlineServices.TurnedOff);
        Assert.IsTrue(OnlineAccess.IsAllowed(OnlineServiceCatalog.Crossref));
        Assert.IsTrue(online.AutomaticChecksAllowed);
    }

    // A key waits for Save (KeyRow, SettingsForm.vb:1692-1740): typed in the
    // panel it is held in memory, the row says it will be added, and the key
    // store holds it only once the settings are saved. Replace and Remove
    // wait the same way, and Discard drops the change. The row never shows a
    // key again, and a new visit reads from the store that a key is added.
    [TestMethod]
    public void AKeyIsAddedReplacedAndRemovedInTheKeyStoreOnlyOnSave()
    {
        var session = new SettingsSession();
        var harness = new OnlineSettingsHarness(session);
        KeyRowViewModel row = harness.Online.OpenAlexKey;

        row.BeginEntryCommand.Execute(null);
        Assert.IsTrue(row.IsEntering);
        Assert.IsFalse(row.AddEntryCommand.CanExecute(null), "Add Key is on for an empty box.");
        row.EntryText = "  " + MadeUpKeys.OpenAlex + "  ";
        Assert.IsTrue(row.AddEntryCommand.CanExecute(null));
        row.AddEntryCommand.Execute(null);
        Assert.IsFalse(row.IsEntering, "The panel stays open after Add Key.");
        Assert.AreEqual(string.Empty, row.EntryText, "The box still holds the key after the panel closed.");
        Assert.AreEqual("Will be added when you save: Replace Key...", row.StatusText + ": " + row.AddText);
        Assert.IsTrue(row.RemoveCommand.CanExecute(null));
        Assert.IsTrue(harness.Page.IsEdited);
        Assert.IsFalse(Store().HasKey(StoredKeys.OpenAlex), "The key reached the key store before Save.");

        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
        Assert.AreEqual(MadeUpKeys.OpenAlex, Store().Load(StoredKeys.OpenAlex), "The key store does not hold the key, trimmed, after Save.");
        Assert.AreEqual("Added: Replace Key...", row.StatusText + ": " + row.AddText);
        Assert.IsFalse(row.HasPendingKey, "The page still holds the key after Save.");
        Assert.IsFalse(harness.Page.IsEdited);
        Assert.AreEqual("Added", new OnlineSettingsHarness(session).Online.OpenAlexKey.StatusText, "A new visit does not read the stored key.");

        // Replace.
        OnlineSettingsHarness.Add(row, MadeUpKeys.OpenAlexAgain);
        Assert.AreEqual(MadeUpKeys.OpenAlex, Store().Load(StoredKeys.OpenAlex), "The key was replaced before Save.");
        harness.Save();
        Assert.AreEqual(MadeUpKeys.OpenAlexAgain, Store().Load(StoredKeys.OpenAlex));

        // Remove, then Discard: the key stays.
        row.RemoveCommand.Execute(null);
        Assert.AreEqual("Will be removed when you save: Add Key...", row.StatusText + ": " + row.AddText);
        Assert.IsTrue(harness.Page.IsEdited);
        harness.Page.DiscardCommand.Execute(null);
        Assert.AreEqual("Added", row.StatusText);
        Assert.IsFalse(harness.Page.IsEdited);
        Assert.IsTrue(Store().HasKey(StoredKeys.OpenAlex));

        // Remove, then Save.
        row.RemoveCommand.Execute(null);
        Assert.IsTrue(Store().HasKey(StoredKeys.OpenAlex), "The key was removed before Save.");
        harness.Save();
        Assert.IsFalse(Store().HasKey(StoredKeys.OpenAlex));
        Assert.AreEqual("Not added: Add Key...", row.StatusText + ": " + row.AddText);
        Assert.IsFalse(row.RemoveCommand.CanExecute(null));

        // A key added and removed before Save never reaches the store, and
        // one added and discarded is forgotten.
        OnlineSettingsHarness.Add(row, MadeUpKeys.OpenAlex);
        row.RemoveCommand.Execute(null);
        Assert.AreEqual("Not added", row.StatusText);
        OnlineSettingsHarness.Add(row, MadeUpKeys.OpenAlex);
        harness.Page.DiscardCommand.Execute(null);
        Assert.IsFalse(row.HasPendingKey);
        harness.Save();
        Assert.IsFalse(Store().HasKey(StoredKeys.OpenAlex));
        Assert.IsEmpty(harness.Notices.Notices.Where(notice => notice.Contains("made-up", StringComparison.Ordinal)), "A notice holds a key.");
    }

    // Today's checks of the Add Key windows (ApiKeyForm.vb:191-200): a key is
    // one word of 8 to 200 printable characters; the panel says so for a text
    // with a space or one too long, and Add Key stays off.
    [TestMethod]
    public void TheKeyPanelChecksTheTextAsTodaysWindowDid()
    {
        KeyRowViewModel row = new OnlineSettingsHarness(new SettingsSession()).Online.OpenAlexKey;
        row.BeginEntryCommand.Execute(null);

        row.EntryText = "two words";
        Assert.AreEqual("A key is one word, without spaces, line breaks, or accented letters.", row.Hint);
        Assert.IsFalse(row.AddEntryCommand.CanExecute(null));
        row.EntryText = "cl\u00E9-accentu\u00E9e";
        Assert.AreEqual(KeyWords.OneWordHint, row.Hint);
        row.EntryText = new string('k', 201);
        Assert.AreEqual("That's longer than an OpenAlex key. Copy just the key.", row.Hint);
        Assert.IsFalse(row.AddEntryCommand.CanExecute(null));
        row.EntryText = "short";
        Assert.AreEqual(string.Empty, row.Hint, "A text still being typed is not scolded.");
        Assert.IsFalse(row.AddEntryCommand.CanExecute(null));
        row.EntryText = new string('k', 200);
        Assert.IsFalse(row.HasHint);
        Assert.IsTrue(row.AddEntryCommand.CanExecute(null));

        // Cancel closes the panel and forgets the text; Show is off again.
        row.ShowEntry = true;
        row.CancelEntryCommand.Execute(null);
        Assert.IsFalse(row.IsEntering);
        Assert.AreEqual(string.Empty, row.EntryText);
        Assert.IsFalse(row.ShowEntry);
        Assert.IsFalse(row.HasPendingKey);

        // Today's words, and "your account" where there is no Windows account.
        Assert.Contains("for your Windows account only", KeyWords.OpenAlex(windows: true).Privacy);
        Assert.Contains("for your Windows account", KeyWords.Claude(windows: true).Privacy);
        Assert.Contains("for your Windows account", KeyWords.Server(windows: true).Privacy);
        foreach (KeyWords words in new[] { KeyWords.OpenAlex(windows: false), KeyWords.Claude(windows: false), KeyWords.Server(windows: false) })
        {
            Assert.DoesNotContain("Windows", words.Privacy);
            Assert.Contains("your account", words.Privacy);
        }

        Assert.AreEqual("Add OpenAlex Key | Add Claude Key | Add Server Key", string.Join(" | ", KeyWords.OpenAlex(true).PanelTitle, KeyWords.Claude(true).PanelTitle, KeyWords.Server(true).PanelTitle));
        Assert.IsFalse(KeyWords.Server(true).HasLink, "The server key has no page to open.");
    }

    // The key page's link opens through the window's launcher, and says so
    // when the system could not open it.
    [TestMethod]
    public void TheKeyPageOpensThroughTheWindowsLauncher()
    {
        OnlineSettingsViewModel online = new OnlineSettingsHarness(new SettingsSession()).Online;
        Assert.IsFalse(online.OpenAlexKey.OpenKeyPageCommand.CanExecute(null), "With no window there is nothing to open a link.");
        var links = new Startup.RecordingOpenActions();
        online.GiveLinks(links);

        online.OpenAlexKey.OpenKeyPageCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        online.GetAKeyCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        CollectionAssert.AreEqual(new[] { "link https://openalex.org/settings/api", "link https://console.anthropic.com/settings/keys" }, links.Calls.ToArray());
        Assert.IsFalse(online.OpenAlexKey.HasLinkNote);
        Assert.IsFalse(online.ServerKey.OpenKeyPageCommand.CanExecute(null));

        links.Opens = false;
        online.GetAKeyCommand.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.AreEqual("PaperRoute could not open https://console.anthropic.com/settings/keys.", online.ClaudeKey.LinkNote);
    }

    // A key is only ever in the key store, sealed: never in the settings
    // file, any other file of the library, a notice or the Diagnostics
    // report. The settings a new session reads from disk hold everything
    // else Save wrote.
    [TestMethod]
    public void AKeyIsNeverInTheSettingsFileANoticeOrTheDiagnosticsReport()
    {
        string report;
        List<string> notices;
        using (DiskLibrarySession session = OpenExample())
        {
            var harness = new OnlineSettingsHarness(session);
            OnlineSettingsViewModel online = harness.Online;
            _ = harness.Page.Diagnostics.ReportText;
            online.AssistantEnabled = true;
            OnlineSettingsHarness.Add(online.ClaudeKey, MadeUpKeys.Claude);
            online.IsCompatible = true;
            online.Endpoint = Here + "/";
            online.EndpointModel = " llama3.1 ";
            OnlineSettingsHarness.Add(online.ServerKey, MadeUpKeys.Server);
            OnlineSettingsHarness.Add(online.OpenAlexKey, MadeUpKeys.OpenAlex);
            Row(online, OnlineServiceCatalog.Citations).IsOn = false;

            harness.Save();
            harness.Posts.RunAll();
            Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
            Assert.AreEqual("Added Added Added", string.Join(" ", online.Keys.Select(key => key.StatusText)));
            report = harness.Page.Diagnostics.ReportText;
            notices = [.. harness.Notices.Notices];
        }

        Assert.AreEqual(MadeUpKeys.OpenAlex, Store().Load(StoredKeys.OpenAlex));
        Assert.AreEqual(MadeUpKeys.Claude, Store().Load(StoredKeys.Claude));
        Assert.AreEqual(MadeUpKeys.Server, Store().LoadFor(StoredKeys.Server, HereOrigin), "The server key is kept for the address it was added for.");
        Assert.IsNull(Store().LoadFor(StoredKeys.Server, "http://localhost:8080"), "The server key is given for another address.");

        string[] keys = [MadeUpKeys.OpenAlex, MadeUpKeys.Claude, MadeUpKeys.Server];
        IReadOnlyList<string> files = FilesHolding(keys);
        Assert.IsEmpty(files, "A file holds a key as text: " + string.Join(", ", files));
        foreach (string key in keys)
        {
            Assert.DoesNotContain(key, report, "The Diagnostics report holds a key.");
            Assert.IsEmpty(notices.Where(notice => notice.Contains(key, StringComparison.Ordinal)), "A notice holds a key.");
        }

        using DiskLibrarySession reread = OpenExample();
        AssistantSettings assistant = reread.Settings.OnlineServices.Assistant;
        Assert.AreEqual(
            "True Compatible http://localhost:11434/v1 llama3.1 http://localhost:11434 claude-opus-5-5",
            $"{assistant.Enabled} {assistant.Provider} {assistant.Endpoint} {assistant.EndpointModel} {assistant.EndpointKeyOrigin} {assistant.ClaudeModel}");
        CollectionAssert.AreEqual(new[] { OnlineServiceCatalog.Citations }, reread.Settings.OnlineServices.TurnedOff);
        Assert.IsFalse(reread.Settings.OnlineServices.WorkOffline);
    }

    // The assistant is off until turned on, and says what turning it on means
    // (today's consent lines). Turned on, its service and model are chosen,
    // saved, and followed by the gate; the Online services tab says which of
    // its two services is on.
    [TestMethod]
    public void TheAssistantIsTurnedOnWithItsServiceAndModel()
    {
        var session = new SettingsSession();
        var harness = new OnlineSettingsHarness(session);
        OnlineSettingsViewModel online = harness.Online;

        Assert.IsFalse(online.AssistantEnabled || online.ChoiceEnabled || online.ClaudeActive || online.ServerActive, "The assistant starts off, with nothing under it to choose.");
        Assert.IsTrue(online.IsClaude);
        Assert.AreEqual("claude-opus-5-5", online.ClaudeModel);
        Assert.AreEqual("claude-opus-5-5 claude-sonnet-5-5 claude-haiku-4-5", string.Join(" ", online.ClaudeModels));
        Assert.IsFalse(online.TestConnectionCommand.CanExecute(null));
        Assert.AreEqual(string.Empty, online.WhatTestSends);
        Assert.AreEqual("PaperRoute asks every time before sending to a service elsewhere.", online.ChoicesText);

        online.AssistantEnabled = true;
        Assert.IsTrue(online.ChoiceEnabled && online.ClaudeActive && !online.ServerActive);
        Assert.AreEqual("On. Set up under AI assistant.", Row(online, OnlineServiceCatalog.AssistantClaude).StateLine);
        Assert.AreEqual("Off until turned on under AI assistant.", Row(online, OnlineServiceCatalog.AssistantCompatible).StateLine);
        Assert.AreEqual("Add your Claude key to test the connection.", online.WhatTestSends);
        Assert.IsFalse(online.TestConnectionCommand.CanExecute(null), "Claude cannot be tested without a key.");
        Assert.IsTrue(online.ClaudeKey.BeginEntryCommand.CanExecute(null));

        // The model: typed, or chosen from the names beside the box.
        online.ClaudeModel = "claude-sonnet-5-5";
        Assert.AreEqual("claude-sonnet-5-5", online.ListedClaudeModel);
        online.ListedClaudeModel = "claude-haiku-4-5";
        Assert.AreEqual("claude-haiku-4-5", online.ClaudeModel);
        online.ClaudeModel = "a-model-of-my-own";
        Assert.IsNull(online.ListedClaudeModel);
        online.ListedClaudeModel = null;
        Assert.AreEqual("a-model-of-my-own", online.ClaudeModel, "The list with no name chosen cleared the box.");

        harness.Save();
        AssistantSettings saved = session.Settings.OnlineServices.Assistant;
        Assert.AreEqual("True Claude a-model-of-my-own", $"{saved.Enabled} {saved.Provider} {saved.ClaudeModel}");
        Assert.IsNull(OnlineAccess.BlockReason(OnlineServiceCatalog.AssistantClaude), "The gate does not allow Claude after Save.");
        Assert.AreEqual("Claude", OnlineAccess.CurrentAssistant()?.ProviderName);

        // Another server, or a model on this computer.
        online.IsCompatible = true;
        Assert.IsTrue(online.ServerActive && !online.ClaudeActive && !online.IsClaude);
        Assert.IsFalse(online.ClaudeKey.BeginEntryCommand.CanExecute(null), "A Claude key is added only while Claude is chosen.");
        Assert.IsFalse(online.ServerKey.BeginEntryCommand.CanExecute(null), "A server key needs the server's address first.");
        Assert.AreEqual("Enter the server's address, such as http://localhost:11434/v1.", online.EndpointCheckText);
        Assert.IsFalse(online.EndpointCheckIsProblem, "An empty address box is no problem yet.");
        online.Endpoint = Here + "/";
        online.EndpointModel = " llama3.1 ";
        Assert.AreEqual("On this computer: nothing leaves it.", online.EndpointCheckText);
        Assert.IsTrue(online.ServerKey.BeginEntryCommand.CanExecute(null));
        Assert.AreEqual("On. Set up under AI assistant.", Row(online, OnlineServiceCatalog.AssistantCompatible).StateLine);
        Assert.AreEqual("Off until turned on under AI assistant.", Row(online, OnlineServiceCatalog.AssistantClaude).StateLine);

        harness.Save();
        saved = session.Settings.OnlineServices.Assistant;
        Assert.AreEqual(
            "True Compatible http://localhost:11434/v1 llama3.1 a-model-of-my-own",
            $"{saved.Enabled} {saved.Provider} {saved.Endpoint} {saved.EndpointModel} {saved.ClaudeModel}");
        Assert.AreEqual(Here, online.Endpoint, "The page shows the address as saved.");
        Assert.IsNull(OnlineAccess.BlockReason(OnlineServiceCatalog.AssistantCompatible));
        Assert.AreEqual(OnlineBlockReason.NotTurnedOn, OnlineAccess.BlockReason(OnlineServiceCatalog.AssistantClaude));

        // Turned off again: the choices are kept for the next time.
        online.AssistantEnabled = false;
        harness.Save();
        saved = session.Settings.OnlineServices.Assistant;
        Assert.AreEqual("False Compatible http://localhost:11434/v1 llama3.1", $"{saved.Enabled} {saved.Provider} {saved.Endpoint} {saved.EndpointModel}");
        Assert.AreEqual(OnlineBlockReason.NotTurnedOn, OnlineAccess.BlockReason(OnlineServiceCatalog.AssistantCompatible));
        Assert.IsNull(OnlineAccess.CurrentAssistant());
    }

    // What the address box says (EndpointCheck, SettingsForm.vb:1313-1334).
    [TestMethod]
    [DataRow("http://localhost:11434/v1", "On this computer: nothing leaves it.", true, DisplayName = "TheAddressBoxSays(a server on this computer)")]
    [DataRow("http://127.0.0.1:1234", "On this computer: nothing leaves it.", true, DisplayName = "TheAddressBoxSays(a loopback address)")]
    [DataRow("https://models.example.org/v1", "Elsewhere, over https.", true, DisplayName = "TheAddressBoxSays(a server elsewhere over https)")]
    [DataRow("http://models.example.org/v1", "http works only for a server on this computer. Use https for a server elsewhere.", false, DisplayName = "TheAddressBoxSays(a server elsewhere over http)")]
    [DataRow("", "Enter the server's address, such as http://localhost:11434/v1.", false, DisplayName = "TheAddressBoxSays(nothing typed)")]
    [DataRow("models.example.org", "Enter the server's address, such as http://localhost:11434/v1.", false, DisplayName = "TheAddressBoxSays(no scheme)")]
    [DataRow("https://someone@models.example.org/v1", "Enter the server's address, such as http://localhost:11434/v1.", false, DisplayName = "TheAddressBoxSays(a user name in the address)")]
    public void TheAddressBoxSays(string typed, string says, bool usable)
    {
        (string message, bool isUsable) = OnlineSettingsViewModel.EndpointCheck(typed);
        Assert.AreEqual(says, message);
        Assert.AreEqual(usable, isUsable);
    }

    // Only an assistant PaperRoute can use is saved as turned on
    // (AssistantChoicesAreUsable, SettingsForm.vb:1590-1611): Save selects
    // the AI assistant tab, says what to enter, names the field for the
    // keyboard, and saves nothing; the edits stay.
    [TestMethod]
    public void SaveRefusesAnAssistantItCannotUseAndNamesTheField()
    {
        var session = new SettingsSession();
        var harness = new OnlineSettingsHarness(session, new MemoryStoredKeys());
        OnlineSettingsViewModel online = harness.Online;
        var fields = new List<string>();
        harness.Page.FieldProblemShown += (_, field) => fields.Add(field);

        online.AssistantEnabled = true;
        online.IsCompatible = true;
        harness.Page.SelectedTabIndex = 0;
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "Enter the server's address, such as http://localhost:11434/v1.", harness.LastNotice);
        Assert.AreEqual(3, harness.Page.SelectedTabIndex, "Save did not select the AI assistant tab.");

        online.Endpoint = "http://models.example.org/v1";
        Assert.IsTrue(online.EndpointCheckIsProblem, "An address Save refuses is not marked as a problem.");
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "http works only for a server on this computer. Use https for a server elsewhere.", harness.LastNotice);

        online.Endpoint = "https://models.example.org/v1";
        Assert.IsFalse(online.EndpointCheckIsProblem);
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "Enter the model the server should use, such as llama3.1.", harness.LastNotice);

        // A server key with no address to keep it for.
        online.EndpointModel = "llama3.1";
        OnlineSettingsHarness.Add(online.ServerKey, MadeUpKeys.Server);
        online.IsClaude = true;
        online.Endpoint = string.Empty;
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "Enter the server's address, or remove the server key, before saving.", harness.LastNotice);
        online.ServerKey.RemoveCommand.Execute(null);

        online.ClaudeModel = "two words";
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "Enter a Claude model, such as claude-opus-5-5.", harness.LastNotice);

        CollectionAssert.AreEqual(
            new[]
            {
                "Settings.Assistant.Endpoint", "Settings.Assistant.Endpoint", "Settings.Assistant.EndpointModel", "Settings.Assistant.Endpoint",
                "Settings.Assistant.ClaudeModel",
            },
            fields);
        Assert.IsEmpty(session.Saves, "A refused save wrote the settings.");
        Assert.IsTrue(harness.Page.IsEdited, "A refused save dropped the edits.");
        Assert.IsFalse(session.Settings.OnlineServices.Assistant.Enabled);

        // An empty model box is today's first model.
        online.ClaudeModel = " ";
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
        Assert.AreEqual("claude-opus-5-5", session.Settings.OnlineServices.Assistant.ClaudeModel);
        Assert.AreEqual("claude-opus-5-5", online.ClaudeModel);
    }

    // Forget Don't Ask Again Choices (SettingsForm.vb:1122-1140) waits for
    // Save, as every change here does.
    [TestMethod]
    public void ForgetDontAskAgainChoicesWaitsForSave()
    {
        var settings = new AppSettings();
        settings.OnlineServices.Assistant.ConfirmedUses.AddRange(["decision-letter|https://api.anthropic.com:443", "cover-letter|https://api.anthropic.com:443"]);
        var session = new SettingsSession(settings);
        var harness = new OnlineSettingsHarness(session, new MemoryStoredKeys());
        OnlineSettingsViewModel online = harness.Online;

        Assert.AreEqual("Don't Ask Again choices saved: 2. Each is for one feature with one service.", online.ChoicesText);
        Assert.IsTrue(online.ForgetChoicesCommand.CanExecute(null));
        online.ForgetChoicesCommand.Execute(null);
        Assert.AreEqual("Will be forgotten when you save.", online.ChoicesText);
        Assert.IsFalse(online.ForgetChoicesCommand.CanExecute(null));
        Assert.IsTrue(harness.Page.IsEdited);
        Assert.HasCount(2, session.Settings.OnlineServices.Assistant.ConfirmedUses, "The choices were forgotten before Save.");

        harness.Page.DiscardCommand.Execute(null);
        Assert.AreEqual("Don't Ask Again choices saved: 2. Each is for one feature with one service.", online.ChoicesText);
        online.ForgetChoicesCommand.Execute(null);
        harness.Save();
        Assert.IsEmpty(session.Settings.OnlineServices.Assistant.ConfirmedUses);
        Assert.AreEqual("PaperRoute asks every time before sending to a service elsewhere.", online.ChoicesText);
        Assert.IsFalse(online.ForgetChoicesCommand.CanExecute(null));
    }

    // A settings file that could not be read: the core works offline, the tab
    // says why in today's words (SettingsForm.vb:798-808), and the line goes
    // once the settings are saved again.
    [TestMethod]
    public void SettingsThatCouldNotBeReadSayWhyWorkOfflineIsOn()
    {
        using (DiskLibrarySession first = OpenExample())
        {
            Assert.IsFalse(new OnlineSettingsHarness(first).Online.SettingsWereUnreadable);
        }

        File.WriteAllText(Path.Combine(Root, "settings.json"), "{ not settings");
        using (DiskLibrarySession session = OpenExample())
        {
            var harness = new OnlineSettingsHarness(session);
            Assert.IsTrue(harness.Online.SettingsWereUnreadable && harness.Online.WorkOffline);
            Assert.AreEqual("PaperRoute couldn't read your saved settings, so Work offline is on. Review these choices, then choose Save.", OnlineSettingsViewModel.UnreadableText);

            harness.Online.WorkOffline = false;
            harness.Save();
            Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
            Assert.IsFalse(harness.Online.SettingsWereUnreadable, "The line stays after the settings were saved again.");
        }

        // The rail's Work Offline writes the settings again too.
        File.WriteAllText(Path.Combine(Root, "settings.json"), "{ not settings");
        using (DiskLibrarySession session = OpenExample())
        {
            var harness = new OnlineSettingsHarness(session);
            Assert.IsTrue(harness.Online.SettingsWereUnreadable);
            session.Settings.OnlineServices.WorkOffline = false;
            Assert.IsTrue(harness.Gate.SaveSettingsAsync().GetAwaiter().GetResult());
            Assert.IsFalse(harness.Online.SettingsWereUnreadable || harness.Online.WorkOffline, "The line stays after the rail saved the settings.");
        }

        using DiskLibrarySession reread = OpenExample();
        Assert.IsFalse(reread.SettingsWereUnreadable || reread.Settings.OnlineServices.WorkOffline);
    }

    // Test Connection (SettingsForm.vb:1429-1490) tries the setup as typed,
    // before Save, through the core's connection test and the gate: it asks
    // the server for its models, sends a key not yet saved only as the
    // request's header, saves nothing, and says what it found.
    [TestMethod]
    public void TestConnectionSaysWhatTheServerAnswered()
    {
        var server = new FakeModelServer { Answer = _ => FakeModelServer.Models("llama3.1:latest", "mistral") };
        OnlineAccess.InnerHandlerFactory = () => server;
        var session = new SettingsSession();
        var harness = new OnlineSettingsHarness(session);
        OnlineSettingsViewModel online = harness.Online;
        online.AssistantEnabled = true;
        online.IsCompatible = true;
        online.Endpoint = Here;
        Assert.IsFalse(online.TestConnectionCommand.CanExecute(null), "A server with no model named can be tested.");
        online.EndpointModel = "llama3.1";
        Assert.AreEqual("Test Connection asks localhost:11434 for its models and sends nothing else. Nothing leaves this computer.", online.WhatTestSends);
        Assert.IsTrue(online.TestConnectionCommand.CanExecute(null));

        Test(online);
        Assert.AreEqual("Connected. The server at localhost:11434 has llama3.1.", online.TestResult);
        Assert.IsFalse(online.TestResultIsWarning);
        Assert.IsFalse(online.IsTesting);
        CollectionAssert.AreEqual(new[] { "GET http://localhost:11434/v1/models" }, server.Requests.ToArray());
        Assert.AreEqual(string.Empty, server.Keys.Single(), "A key was sent with none added.");

        // The result is for the setup tested: it goes when the setup changes.
        online.EndpointModel = "phi";
        Assert.AreEqual(string.Empty, online.TestResult);
        Test(online);
        Assert.AreEqual("The server at localhost:11434 is running, but doesn't list phi. It lists: llama3.1:latest, mistral.", online.TestResult);
        Assert.IsTrue(online.TestResultIsWarning, "A model the server does not list is a warning.");

        // A key added and not yet saved is tried, as the request's header.
        OnlineSettingsHarness.Add(online.ServerKey, MadeUpKeys.Server);
        Assert.AreEqual(string.Empty, online.TestResult, "The result outlived a change of the key.");
        Assert.AreEqual("Test Connection sends only your server key to localhost:11434, to list its models. Nothing leaves this computer.", online.WhatTestSends);
        Test(online);
        Assert.AreEqual(MadeUpKeys.Server, server.Keys[^1], "The key added on the page was not the one tried.");
        Assert.DoesNotContain(MadeUpKeys.Server, online.TestResult + online.WhatTestSends);

        server.Answer = _ => FakeModelServer.Models();
        Test(online);
        Assert.AreEqual("The server at localhost:11434 is running, but lists no models. Load or download one on it first.", online.TestResult);
        Assert.IsTrue(online.TestResultIsWarning);

        server.Answer = _ => FakeModelServer.Json("{\"error\":\"no\"}", HttpStatusCode.Unauthorized);
        Test(online);
        Assert.AreEqual("The server at localhost:11434 didn't accept the request. Add its key, or check the one you added.", online.TestResult);
        Assert.IsFalse(online.TestResultIsWarning);

        server.Answer = _ => FakeModelServer.Json("{}", HttpStatusCode.NotFound);
        Test(online);
        Assert.AreEqual("The server at localhost:11434 has no list of models at /v1/models. Check the address; it usually ends in /v1.", online.TestResult);

        server.Answer = _ => FakeModelServer.Json("<html>not a list</html>");
        Test(online);
        Assert.AreEqual("The server answered, but not with a list of models. Check the address; it usually ends in /v1.", online.TestResult);

        server.Answer = _ => throw new HttpRequestException("No connection could be made.");
        Test(online);
        Assert.AreEqual("PaperRoute couldn't reach the server at localhost:11434. Check that it is running.", online.TestResult);

        // Nothing was saved or stored by any test.
        Assert.IsEmpty(session.Saves);
        Assert.IsFalse(session.Settings.OnlineServices.Assistant.Enabled);
        Assert.IsFalse(Store().HasKey(StoredKeys.Server), "Testing stored the key.");
        Assert.IsTrue(online.ServerKey.HasPendingKey, "Testing dropped the key that waits for Save.");
        Assert.IsTrue(server.Requests.All(request => request == "GET http://localhost:11434/v1/models"), string.Join(", ", server.Requests));
    }

    // For Claude a test sends the key not yet saved as a header to
    // api.anthropic.com alone, fills the list of models with the account's
    // own, writes the model as the list writes it, and stores nothing.
    [TestMethod]
    public void TestConnectionForClaudeFillsTheListOfModels()
    {
        var server = new FakeModelServer { Answer = _ => ClaudeModels("claude-opus-5-5", "claude-haiku-4-5") };
        OnlineAccess.InnerHandlerFactory = () => server;
        var session = new SettingsSession();
        OnlineSettingsViewModel online = new OnlineSettingsHarness(session).Online;
        online.AssistantEnabled = true;
        OnlineSettingsHarness.Add(online.ClaudeKey, MadeUpKeys.Claude);
        online.ClaudeModel = "Claude-Haiku-4-5";

        Test(online);
        Assert.AreEqual("Connected. Claude accepted your key, and your account can use claude-haiku-4-5. The Model list now shows your account's 2 models.", online.TestResult);
        Assert.IsFalse(online.TestResultIsWarning);
        Assert.AreEqual("claude-opus-5-5 claude-haiku-4-5", string.Join(" ", online.ClaudeModels));
        Assert.AreEqual("claude-haiku-4-5", online.ClaudeModel);
        Assert.AreEqual("claude-haiku-4-5", online.ListedClaudeModel);
        CollectionAssert.AreEqual(new[] { "GET https://api.anthropic.com/v1/models?limit=1000" }, server.Requests.ToArray());
        Assert.AreEqual(MadeUpKeys.Claude, server.Keys.Single());
        Assert.IsEmpty(session.Saves);
        Assert.IsFalse(Store().HasKey(StoredKeys.Claude), "Testing stored the key.");

        server.Answer = _ => FakeModelServer.Json("{\"type\":\"error\",\"error\":{\"type\":\"authentication_error\",\"message\":\"no\"}}", HttpStatusCode.Unauthorized);
        Test(online);
        Assert.AreEqual("Claude didn't accept the key. Check that you copied all of it, or add it again.", online.TestResult);
    }

    // Test Connection sends nothing while Work offline is saved as on, even
    // once its box is cleared on the page; for Claude it needs a key and a
    // usable model, and says so without going online.
    [TestMethod]
    public void TestConnectionGoesNowhereWhileOfflineOrWithoutAClaudeKey()
    {
        var server = new FakeModelServer();
        OnlineAccess.InnerHandlerFactory = () => server;
        var settings = new AppSettings();
        settings.OnlineServices.WorkOffline = true;
        settings.OnlineServices.Assistant.Enabled = true;
        settings.OnlineServices.Assistant.Provider = AssistantProvider.Compatible;
        settings.OnlineServices.Assistant.Endpoint = Here;
        settings.OnlineServices.Assistant.EndpointModel = "llama3.1";
        var harness = new OnlineSettingsHarness(new SettingsSession(settings));
        OnlineSettingsViewModel online = harness.Online;

        Assert.IsTrue(online.WorkOffline);
        Assert.IsFalse(online.TestConnectionCommand.CanExecute(null), "Test Connection is offered while Work offline is ticked.");
        online.WorkOffline = false;
        Assert.IsTrue(online.TestConnectionCommand.CanExecute(null));
        Test(online);
        Assert.AreEqual("Work offline is on until you save, so PaperRoute didn't go online. Save with Work offline turned off, then test again.", online.TestResult);

        // Claude: a key first, and a model PaperRoute can send.
        online.IsClaude = true;
        Assert.IsFalse(online.TestConnectionCommand.CanExecute(null));
        Assert.AreEqual("Add your Claude key to test the connection.", online.WhatTestSends);
        OnlineSettingsHarness.Add(online.ClaudeKey, MadeUpKeys.Claude);
        Assert.IsTrue(online.TestConnectionCommand.CanExecute(null));
        Assert.AreEqual(
            "Test Connection sends only your Claude key to api.anthropic.com, to list the models your account can use and check the one you chose.",
            online.WhatTestSends);
        online.ClaudeModel = "two words";
        Test(online);
        Assert.AreEqual("Enter a Claude model, such as claude-opus-5-5. Nothing was sent.", online.TestResult);
        Assert.IsTrue(online.TestResultIsWarning);

        Assert.IsEmpty(server.Requests, "A request left the gate: " + string.Join(", ", server.Requests));
    }

    // Why a test failed, in today's words (AssistantConsentForm.vb:205-285),
    // with the Settings page named where today's named Preferences.
    [TestMethod]
    public void AFailedTestIsSaidInTodaysWords()
    {
        AssistantConnection claude = OnlineAccess.ConnectionFor(new AssistantSettings { Provider = AssistantProvider.Claude });
        AssistantConnection here = OnlineAccess.ConnectionFor(new AssistantSettings { Provider = AssistantProvider.Compatible, Endpoint = Here, EndpointModel = "llama3.1" });
        AssistantConnection elsewhere = OnlineAccess.ConnectionFor(new AssistantSettings { Provider = AssistantProvider.Compatible, Endpoint = "https://models.example.org/v1", EndpointModel = "m" });

        Assert.AreEqual("Claude didn't accept the key. Check that you copied all of it, or add it again.",
            AssistantTestWords.DescribeTest(new HttpRequestException("no", null, HttpStatusCode.Unauthorized), claude));
        Assert.AreEqual("Claude didn't recognize the model or address. Check them in Settings > AI assistant.",
            AssistantTestWords.DescribeTest(new HttpRequestException("no", null, HttpStatusCode.NotFound), claude));
        Assert.AreEqual("Claude had a problem on its side (HTTP 500). Try again later.",
            AssistantTestWords.DescribeTest(new HttpRequestException("no", null, HttpStatusCode.InternalServerError), claude));
        Assert.AreEqual("Claude is overloaded right now. Try again in a few minutes.",
            AssistantTestWords.DescribeTest(new HttpRequestException("no", null, (HttpStatusCode)529), claude));
        Assert.AreEqual("PaperRoute couldn't reach Claude. Check your internet connection, then try again.",
            AssistantTestWords.DescribeTest(new HttpRequestException("no"), claude));
        Assert.AreEqual("The server didn't answer in time. A model on this computer can take a while to load; try again.",
            AssistantTestWords.DescribeTest(new TaskCanceledException("late", new TimeoutException()), here));
        Assert.AreEqual("The server didn't answer in time. Try again later.",
            AssistantTestWords.DescribeTest(new TaskCanceledException("late", new TimeoutException()), elsewhere));
        Assert.AreEqual("PaperRoute couldn't reach the server at models.example.org. Check the address and your internet connection.",
            AssistantTestWords.DescribeTest(new HttpRequestException("no"), elsewhere));
        Assert.AreEqual("Stopped.", AssistantTestWords.DescribeTest(new OperationCanceledException(), here));
        Assert.AreEqual("Add your Claude key first. Nothing was sent.",
            AssistantTestWords.DescribeTest(new AssistantException("Add your Claude key first. Nothing was sent."), claude));
        Assert.AreEqual("Check it in Settings > AI assistant, or in Settings.", SettingsWords.Here("Check it in Settings > Preferences > AI assistant, or in Preferences."));
    }

    // A failed settings save changes nothing PaperRoute uses: the settings
    // are put back, the gate follows them again, no key reaches the key
    // store, and the page keeps the edits and the key for the next Save.
    [TestMethod]
    [DataRow(false, DisplayName = "AFailedSettingsSaveKeepsTheEditsAndTheKey(the save answers no)")]
    [DataRow(true, DisplayName = "AFailedSettingsSaveKeepsTheEditsAndTheKey(the save throws)")]
    public void AFailedSettingsSaveKeepsTheEditsAndTheKey(bool throws)
    {
        var session = new SettingsSession { SaveAnswer = false };
        if (throws)
        {
            session.DuringSave = () => throw new IOException("The settings folder is gone.");
        }

        var keys = new MemoryStoredKeys();
        var harness = new OnlineSettingsHarness(session, keys);
        OnlineSettingsViewModel online = harness.Online;
        online.WorkOffline = true;
        Row(online, OnlineServiceCatalog.Crossref).IsOn = false;
        online.AssistantEnabled = true;
        online.ClaudeModel = "claude-haiku-4-5";
        OnlineSettingsHarness.Add(online.OpenAlexKey, MadeUpKeys.OpenAlex);

        harness.Save();
        Assert.HasCount(1, session.Saves, "The save was not tried.");
        Assert.AreEqual(SettingsPageViewModel.FailedNotice + (throws ? " The settings folder is gone." : string.Empty), harness.LastNotice);
        OnlineServicesSettings held = session.Settings.OnlineServices;
        Assert.AreEqual("False 0 False claude-opus-5-5", $"{held.WorkOffline} {held.TurnedOff.Count} {held.Assistant.Enabled} {held.Assistant.ClaudeModel}", "The failed save did not put the settings back.");
        Assert.IsFalse(OnlineAccess.IsWorkingOffline, "The gate still follows the copy the save refused.");
        Assert.IsTrue(OnlineAccess.IsAllowed(OnlineServiceCatalog.Crossref));
        Assert.AreEqual(OnlineBlockReason.NotTurnedOn, OnlineAccess.BlockReason(OnlineServiceCatalog.AssistantClaude));
        Assert.IsFalse(keys.Has(StoredKeys.OpenAlex), "A key reached the key store though the settings were not saved.");
        Assert.IsEmpty(keys.Calls.Where(call => call != "read"), "The key store was asked to change: " + string.Join(", ", keys.Calls));

        Assert.IsTrue(harness.Page.IsEdited, "The failed save dropped the edits.");
        Assert.IsTrue(online.WorkOffline && online.AssistantEnabled && !Row(online, OnlineServiceCatalog.Crossref).IsOn);
        Assert.AreEqual("claude-haiku-4-5", online.ClaudeModel);
        Assert.AreEqual("Will be added when you save", online.OpenAlexKey.StatusText, "The failed save dropped the key that waits.");

        session.DuringSave = null;
        session.SaveAnswer = true;
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
        Assert.AreEqual(MadeUpKeys.OpenAlex, keys.KeyOf(StoredKeys.OpenAlex));
        Assert.IsTrue(OnlineAccess.IsWorkingOffline);
        Assert.AreEqual("Added", online.OpenAlexKey.StatusText);
    }

    // A key the store could not keep, or could not remove, is said in
    // today's sentence in place of "Settings saved." (SettingsForm.vb:2036-
    // 2068); the settings stay saved, and the sentence never holds the key.
    // The key that could not be added still waits, and the next Save adds it.
    [TestMethod]
    public void AKeyTheStoreRefusesIsSaidInTodaysSentence()
    {
        var session = new SettingsSession();
        var keys = new MemoryStoredKeys().Holding(StoredKeys.Claude, MadeUpKeys.Claude);
        keys.SaveFailure = new InvalidOperationException("The keyring is locked.");
        keys.RemoveFailure = new IOException("The key file is in use.");
        var harness = new OnlineSettingsHarness(session, keys);
        OnlineSettingsViewModel online = harness.Online;
        Assert.AreEqual("Added", online.ClaudeKey.StatusText);
        Assert.IsTrue(online.ClaudeKey.RemoveCommand.CanExecute(null), "A stored key can be removed whichever service is chosen.");

        OnlineSettingsHarness.Add(online.OpenAlexKey, MadeUpKeys.OpenAlex);
        online.ClaudeKey.RemoveCommand.Execute(null);
        Row(online, OnlineServiceCatalog.Updates).IsOn = false;
        harness.Save();

        Assert.AreEqual(
            "PaperRoute saved your settings, but couldn't add the OpenAlex key. The keyring is locked. " +
            "PaperRoute saved your settings, but couldn't remove the Claude key. The key file is in use.",
            harness.LastNotice);
        Assert.HasCount(1, session.Saves);
        CollectionAssert.AreEqual(new[] { OnlineServiceCatalog.Updates }, session.Settings.OnlineServices.TurnedOff, "The settings were not saved.");
        Assert.AreEqual("Will be added when you save | Added", online.OpenAlexKey.StatusText + " | " + online.ClaudeKey.StatusText, "The key typed was dropped, or a row does not show what the store holds.");
        Assert.IsTrue(harness.Page.IsEdited, "The page may be left without a word about the key that waits.");
        Assert.DoesNotContain("made-up", harness.LastNotice);

        keys.SaveFailure = null;
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
        Assert.AreEqual(MadeUpKeys.OpenAlex, keys.KeyOf(StoredKeys.OpenAlex), "The next Save did not add the key.");
        Assert.AreEqual("Added", online.OpenAlexKey.StatusText);
        Assert.IsFalse(harness.Page.IsEdited);
    }

    // A key typed in the panel and not added yet is an unsaved change: the
    // page is not left without a word, and Save takes the key as Add Key
    // would. Discard drops it, and Cancel in the panel does.
    [TestMethod]
    public void AKeyTypedAndNotAddedIsNeverLostWithoutAWord()
    {
        var session = new SettingsSession();
        var keys = new MemoryStoredKeys();
        var harness = new OnlineSettingsHarness(session, keys);
        KeyRowViewModel row = harness.Online.OpenAlexKey;

        row.BeginEntryCommand.Execute(null);
        Assert.IsFalse(harness.Page.IsEdited, "Opening the panel is no edit.");
        Assert.IsTrue(harness.Page.CanLeaveAsync().AsTask().GetAwaiter().GetResult());
        row.EntryText = MadeUpKeys.OpenAlex;
        Assert.IsTrue(harness.Page.IsEdited);
        Assert.IsFalse(harness.Page.CanLeaveAsync().AsTask().GetAwaiter().GetResult(), "The page is left with a key in the box and no question.");

        session.RaiseChanged();
        Assert.AreEqual(MadeUpKeys.OpenAlex, row.EntryText, "A library read again cleared the key being typed.");

        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
        Assert.AreEqual(MadeUpKeys.OpenAlex, keys.KeyOf(StoredKeys.OpenAlex), "Save dropped the key typed in the open panel.");
        Assert.AreEqual("Added", row.StatusText);
        Assert.IsFalse(row.IsEntering || harness.Page.IsEdited);

        row.BeginEntryCommand.Execute(null);
        row.EntryText = MadeUpKeys.OpenAlexAgain;
        harness.Page.DiscardCommand.Execute(null);
        Assert.IsFalse(row.IsEntering || harness.Page.IsEdited);
        harness.Save();
        Assert.AreEqual(MadeUpKeys.OpenAlex, keys.KeyOf(StoredKeys.OpenAlex), "Discard kept the key typed.");
    }

    // A text in the box that is no key stops Save, as today's Add Key window
    // stood before it: nothing is saved, and the box is named on its tab.
    [TestMethod]
    public void SaveNamesTheBoxOfAKeyItCannotAdd()
    {
        var session = new SettingsSession();
        var harness = new OnlineSettingsHarness(session, new MemoryStoredKeys());
        OnlineSettingsViewModel online = harness.Online;
        var fields = new List<string>();
        harness.Page.FieldProblemShown += (_, field) => fields.Add(field);

        online.WorkOffline = true;
        online.OpenAlexKey.BeginEntryCommand.Execute(null);
        online.OpenAlexKey.EntryText = "two words";
        harness.Page.SelectedTabIndex = 0;
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "The OpenAlex key you typed can't be added. Correct it, or choose Cancel under it, then save.", harness.LastNotice);
        Assert.AreEqual(2, harness.Page.SelectedTabIndex);
        Assert.AreEqual("two words", online.OpenAlexKey.EntryText, "The refused save cleared the box.");
        Assert.IsEmpty(session.Saves);
        online.OpenAlexKey.CancelEntryCommand.Execute(null);

        // A server key being typed outlives an address being corrected; with
        // no usable address it cannot be added.
        online.AssistantEnabled = true;
        online.IsCompatible = true;
        online.Endpoint = Here;
        online.EndpointModel = "llama3.1";
        online.ServerKey.BeginEntryCommand.Execute(null);
        online.ServerKey.EntryText = MadeUpKeys.Server;
        online.Endpoint = "http";
        Assert.IsTrue(online.ServerKey.IsEntering, "Correcting the address closed the panel.");
        Assert.AreEqual(MadeUpKeys.Server, online.ServerKey.EntryText, "Correcting the address cleared the key typed.");
        Assert.IsFalse(online.ServerKey.AddEntryCommand.CanExecute(null), "A server key can be added with no address to keep it for.");
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "The server key you typed can't be added. Correct it, or choose Cancel under it, then save.", harness.LastNotice);
        Assert.AreEqual(3, harness.Page.SelectedTabIndex);
        CollectionAssert.AreEqual(new[] { "Settings.OpenAlexKey.Box", "Settings.ServerKey.Box" }, fields);
        Assert.IsEmpty(session.Saves);

        online.Endpoint = Here;
        Assert.IsTrue(online.ServerKey.AddEntryCommand.CanExecute(null));
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
        Assert.AreEqual("Added", online.ServerKey.StatusText);
        Assert.AreEqual(HereOrigin, session.Settings.OnlineServices.Assistant.EndpointKeyOrigin);
    }

    // What the person changes while a save runs is kept, still to be saved:
    // a field, and a key added after the save took the settings.
    [TestMethod]
    public void AnEditMadeWhileASaveRunsIsKept()
    {
        var session = new SettingsSession();
        var keys = new MemoryStoredKeys();
        var harness = new OnlineSettingsHarness(session, keys);
        OnlineSettingsViewModel online = harness.Online;
        online.WorkOffline = true;
        OnlineSettingsHarness.Add(online.OpenAlexKey, MadeUpKeys.OpenAlex);
        session.DuringSave = () =>
        {
            Row(online, OnlineServiceCatalog.Crossref).IsOn = false;
            OnlineSettingsHarness.Add(online.OpenAlexKey, MadeUpKeys.OpenAlexAgain);
        };

        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
        Assert.IsTrue(session.Settings.OnlineServices.WorkOffline);
        Assert.AreEqual(MadeUpKeys.OpenAlex, keys.KeyOf(StoredKeys.OpenAlex), "The save wrote a key added after it began.");
        Assert.IsFalse(Row(online, OnlineServiceCatalog.Crossref).IsOn, "The save dropped an edit made while it ran.");
        Assert.AreEqual("Will be added when you save", online.OpenAlexKey.StatusText, "The save dropped a key added while it ran.");
        Assert.IsTrue(harness.Page.IsEdited);

        session.DuringSave = null;
        harness.Save();
        CollectionAssert.AreEqual(new[] { OnlineServiceCatalog.Crossref }, session.Settings.OnlineServices.TurnedOff);
        Assert.AreEqual(MadeUpKeys.OpenAlexAgain, keys.KeyOf(StoredKeys.OpenAlex));
        Assert.IsFalse(harness.Page.IsEdited);
    }

    // A load that ran during the save replaced the settings, and the second
    // write failed: the page does not say it saved them.
    [TestMethod]
    public void ASecondWriteThatFailsIsNotSaidToBeSaved()
    {
        var session = new SettingsSession();
        var harness = new OnlineSettingsHarness(session, new MemoryStoredKeys());
        session.DuringSave = () =>
        {
            if (session.Saves.Count > 1)
            {
                throw new InvalidOperationException("The disk is full.");
            }

            session.Settings = new AppSettings();
        };
        harness.Online.WorkOffline = true;

        harness.Save();
        Assert.HasCount(2, session.Saves);
        Assert.AreEqual(SettingsPageViewModel.FailedNotice + " The disk is full.", harness.LastNotice);
        Assert.IsTrue(harness.Page.IsEdited && harness.Online.WorkOffline);
        Assert.IsFalse(session.Settings.OnlineServices.WorkOffline || OnlineAccess.IsWorkingOffline);
    }

    // A save made while the keyring is still being asked leaves the server
    // key's address in the settings, and the keys show once it has answered.
    [TestMethod]
    public void ASaveBeforeTheKeysAreReadForgetsNoKey()
    {
        var settings = new AppSettings();
        settings.OnlineServices.Assistant.Provider = AssistantProvider.Compatible;
        settings.OnlineServices.Assistant.Endpoint = Here;
        settings.OnlineServices.Assistant.EndpointModel = "llama3.1";
        settings.OnlineServices.Assistant.EndpointKeyOrigin = HereOrigin;
        var session = new SettingsSession(settings);
        var asked = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        MemoryStoredKeys keys = new MemoryStoredKeys { Asked = asked.Task }.Holding(StoredKeys.Server, MadeUpKeys.Server, HereOrigin);
        SynchronizationContext? before = SynchronizationContext.Current;
        SynchronizationContext.SetSynchronizationContext(new SynchronizationContext());
        try
        {
            var harness = new OnlineSettingsHarness(session, keys);
            Assert.IsFalse(harness.Page.KeysRead.IsCompleted);
            harness.Online.WorkOffline = true;
            harness.Save();
            Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.LastNotice);
            Assert.AreEqual(HereOrigin, session.Settings.OnlineServices.Assistant.EndpointKeyOrigin, "The save took a key not read yet for no key.");

            asked.SetResult();
            Assert.IsTrue(harness.Page.KeysRead.Wait(TimeSpan.FromSeconds(30)), "The read did not end.");
            Assert.AreEqual("Added", harness.Online.ServerKey.StatusText, "The save threw the read away.");
            Assert.IsTrue(keys.Has(StoredKeys.Server));
        }
        finally
        {
            SynchronizationContext.SetSynchronizationContext(before);
        }
    }

    // A stored server key goes only to the address it was added for
    // (RefreshKeyState, SettingsForm.vb:1340-1361): once the address changes
    // the row says the key will be removed, Save removes it, and a key added
    // for the new address is kept for that one.
    [TestMethod]
    public void AServerKeyForAnotherAddressIsRemovedOnSave()
    {
        var settings = new AppSettings();
        settings.OnlineServices.Assistant.Enabled = true;
        settings.OnlineServices.Assistant.Provider = AssistantProvider.Compatible;
        settings.OnlineServices.Assistant.Endpoint = Here;
        settings.OnlineServices.Assistant.EndpointModel = "llama3.1";
        settings.OnlineServices.Assistant.EndpointKeyOrigin = HereOrigin;
        var session = new SettingsSession(settings);
        var keys = new MemoryStoredKeys().Holding(StoredKeys.Server, MadeUpKeys.Server, HereOrigin);
        var harness = new OnlineSettingsHarness(session, keys);
        OnlineSettingsViewModel online = harness.Online;
        Assert.AreEqual("Added: Replace Server Key...", online.ServerKey.StatusText + ": " + online.ServerKey.AddText);
        Assert.AreEqual("Test Connection sends only your server key to localhost:11434, to list its models. Nothing leaves this computer.", online.WhatTestSends);

        online.Endpoint = "http://localhost:8080/v1";
        Assert.AreEqual("Will be removed when you save: it wasn't added for this address", online.ServerKey.StatusText);
        Assert.AreEqual("Add Server Key...", online.ServerKey.AddText);
        Assert.AreEqual("Test Connection asks localhost:8080 for its models and sends nothing else. Nothing leaves this computer.", online.WhatTestSends);
        online.Endpoint = Here;
        Assert.AreEqual("Added", online.ServerKey.StatusText, "The address the key was added for no longer keeps it.");

        online.Endpoint = "http://localhost:8080/v1";
        harness.Save();
        Assert.IsFalse(keys.Has(StoredKeys.Server), "The key for another address was kept.");
        Assert.AreEqual(string.Empty, session.Settings.OnlineServices.Assistant.EndpointKeyOrigin);
        Assert.AreEqual("Not added", online.ServerKey.StatusText);

        OnlineSettingsHarness.Add(online.ServerKey, MadeUpKeys.Server);
        harness.Save();
        Assert.AreEqual("http://localhost:8080", keys.OriginOf(StoredKeys.Server));
        Assert.AreEqual("http://localhost:8080", session.Settings.OnlineServices.Assistant.EndpointKeyOrigin);
        CollectionAssert.Contains(keys.Calls, "save " + StoredKeys.Server + " for http://localhost:8080");
        Assert.AreEqual("Added", online.ServerKey.StatusText);
    }

    // A key that is kept but cannot be read now (a locked keyring) is not
    // "Not added": the row says so, and offers Replace and Remove. A save of
    // something else leaves it, and the address it was added for, alone.
    [TestMethod]
    public void AKeyThatCannotBeReadSaysSoAndIsLeftAlone()
    {
        var settings = new AppSettings();
        settings.OnlineServices.Assistant.Enabled = true;
        settings.OnlineServices.Assistant.Provider = AssistantProvider.Compatible;
        settings.OnlineServices.Assistant.Endpoint = Here;
        settings.OnlineServices.Assistant.EndpointModel = "llama3.1";
        settings.OnlineServices.Assistant.EndpointKeyOrigin = HereOrigin;
        var session = new SettingsSession(settings);
        MemoryStoredKeys keys = new MemoryStoredKeys().Holding(StoredKeys.Server, MadeUpKeys.Server, HereOrigin).Holding(StoredKeys.OpenAlex, MadeUpKeys.OpenAlex);
        keys.Unread.UnionWith([StoredKeys.Server, StoredKeys.OpenAlex]);
        var harness = new OnlineSettingsHarness(session, keys);
        OnlineSettingsViewModel online = harness.Online;
        Assert.AreEqual("Added, but PaperRoute can't read it now: Replace Server Key...", online.ServerKey.StatusText + ": " + online.ServerKey.AddText);
        Assert.AreEqual("Added, but PaperRoute can't read it now: Replace Key...", online.OpenAlexKey.StatusText + ": " + online.OpenAlexKey.AddText);
        Assert.IsTrue(online.ServerKey.HasKeyToRemove && !online.ServerKey.WillHaveKey, "A key that cannot be read counts as one that can be sent.");
        Assert.IsFalse(harness.Page.IsEdited);

        // Something else is saved: both keys and the address stay.
        online.Services[1].IsOn = false;
        harness.Save();
        Assert.HasCount(1, session.Saves);
        Assert.IsTrue(keys.Has(StoredKeys.Server) && keys.Has(StoredKeys.OpenAlex), "A save of something else removed a key.");
        Assert.AreEqual(HereOrigin, session.Settings.OnlineServices.Assistant.EndpointKeyOrigin, "A save of something else forgot the key's address.");

        // Remove, then Discard, then Remove and Save.
        online.ServerKey.RemoveCommand.Execute(null);
        Assert.AreEqual("Will be removed when you save: Add Server Key...", online.ServerKey.StatusText + ": " + online.ServerKey.AddText);
        harness.Page.DiscardCommand.Execute(null);
        Assert.AreEqual(KeyWords.CannotBeRead, online.ServerKey.StatusText);
        online.ServerKey.RemoveCommand.Execute(null);
        harness.Save();
        Assert.IsFalse(keys.Has(StoredKeys.Server), "The key was not removed.");
        Assert.AreEqual("Not added", online.ServerKey.StatusText);
        Assert.AreEqual(string.Empty, session.Settings.OnlineServices.Assistant.EndpointKeyOrigin);

        // Replace: the new key can be read.
        OnlineSettingsHarness.Add(online.OpenAlexKey, MadeUpKeys.OpenAlexAgain);
        harness.Save();
        Assert.AreEqual(MadeUpKeys.OpenAlexAgain, keys.KeyOf(StoredKeys.OpenAlex));
        Assert.AreEqual("Added", online.OpenAlexKey.StatusText);
    }

    // A library that cannot save its settings changes no key and says why on
    // both tabs: a snapshot's fields can be edited, and Save says it saved
    // nothing; a person's own library that is read-only cannot be saved at all.
    [TestMethod]
    public void AReadOnlyLibraryChangesNoKeyAndSaysWhy()
    {
        var session = new SettingsSession { IsReadOnly = true };
        var keys = new MemoryStoredKeys().Holding(StoredKeys.OpenAlex, MadeUpKeys.OpenAlex);
        var harness = new OnlineSettingsHarness(session, keys);
        OnlineSettingsViewModel online = harness.Online;

        Assert.AreEqual(LibraryWrites.ReadOnlyLine, online.WhyNot);
        Assert.AreEqual("Added", online.OpenAlexKey.StatusText);
        Assert.IsFalse(online.OpenAlexKey.BeginEntryCommand.CanExecute(null), "A key can be replaced on a library that saves nothing.");
        Assert.IsFalse(online.OpenAlexKey.RemoveCommand.CanExecute(null), "A key can be removed on a library that saves nothing.");
        online.AssistantEnabled = true;
        Assert.IsFalse(online.ClaudeKey.BeginEntryCommand.CanExecute(null));

        online.WorkOffline = true;
        harness.Save();
        Assert.AreEqual(SettingsPageViewModel.ReadOnlyNotice, harness.LastNotice);
        Assert.IsFalse(session.Settings.OnlineServices.WorkOffline || session.Settings.OnlineServices.Assistant.Enabled, "The settings were not put back.");
        Assert.IsFalse(OnlineAccess.IsWorkingOffline);
        CollectionAssert.AreEqual(new[] { "read" }, keys.Calls);

        var own = new MemorySession([], Papers.Today) { Kind = LibraryKind.Own };
        var locked = new OnlineSettingsHarness(own, new MemoryStoredKeys());
        Assert.IsFalse(locked.Page.IsEditable);
        Assert.IsFalse(locked.Page.CanSave);
        Assert.AreEqual(LibraryWrites.ReadOnlyLine, locked.Online.WhyNot);
        Assert.IsFalse(locked.Online.OpenAlexKey.BeginEntryCommand.CanExecute(null));
    }

    // While library work runs Save waits and both tabs say so; the edits and
    // a key that waits are kept, and saved once the work has ended.
    [TestMethod]
    public void WhileTheLibraryIsBusyTheTabsSayWhyAndSaveWaits()
    {
        var session = new SettingsSession();
        var keys = new MemoryStoredKeys();
        var harness = new OnlineSettingsHarness(session, keys);
        OnlineSettingsViewModel online = harness.Online;
        online.WorkOffline = true;
        OnlineSettingsHarness.Add(online.OpenAlexKey, MadeUpKeys.OpenAlex);

        session.SetWorking(true);
        Assert.AreEqual(LibrarySaveReport.SavingText, online.WhyNot);
        Assert.IsFalse(harness.Page.CanSave);
        harness.Save();
        Assert.IsEmpty(session.Saves, "Settings were saved while library work ran.");
        Assert.IsFalse(keys.Has(StoredKeys.OpenAlex));

        session.SetWorking(false);
        Assert.AreEqual(string.Empty, online.WhyNot);
        Assert.IsTrue(online.WorkOffline, "The edit was dropped while library work ran.");
        Assert.IsTrue(online.OpenAlexKey.HasPendingKey, "The key that waits was dropped while library work ran.");
        harness.Save();
        Assert.HasCount(1, session.Saves);
        Assert.IsTrue(keys.Has(StoredKeys.OpenAlex));
    }

    // The app's stored keys, over the key store the gate reads: which keys
    // are stored and the server key's address, a key added, replaced and
    // removed, and the store's own rule for what a key is. A key file is
    // sealed: it never holds the key as text.
    [TestMethod]
    public void TheAppsStoredKeysAreTheGatesKeyStore()
    {
        var stored = new StoredKeys();
        Assert.AreEqual(StoredKeyStates.None, stored.ReadAsync().GetAwaiter().GetResult());
        Assert.AreEqual("openalex anthropic assistant-endpoint", string.Join(" ", StoredKeys.OpenAlex, StoredKeys.Claude, StoredKeys.Server));

        stored.KeepAsync(StoredKeys.OpenAlex, MadeUpKeys.OpenAlex).GetAwaiter().GetResult();
        stored.KeepForAsync(StoredKeys.Server, HereOrigin, MadeUpKeys.Server).GetAwaiter().GetResult();
        Assert.AreEqual(new StoredKeyStates(true, false, true, HereOrigin), stored.ReadAsync().GetAwaiter().GetResult());
        Assert.AreEqual(MadeUpKeys.OpenAlex, Store().Load(StoredKeys.OpenAlex));
        Assert.AreEqual(MadeUpKeys.Server, Store().LoadFor(StoredKeys.Server, HereOrigin));
        IReadOnlyList<string> files = FilesHolding(MadeUpKeys.OpenAlex, MadeUpKeys.Server);
        Assert.IsEmpty(files, "A key file holds its key as text: " + string.Join(", ", files));

        stored.KeepAsync(StoredKeys.OpenAlex, MadeUpKeys.OpenAlexAgain).GetAwaiter().GetResult();
        Assert.AreEqual(MadeUpKeys.OpenAlexAgain, Store().Load(StoredKeys.OpenAlex));
        stored.RemoveAsync(StoredKeys.OpenAlex).GetAwaiter().GetResult();
        stored.RemoveAsync(StoredKeys.Server).GetAwaiter().GetResult();
        Assert.AreEqual(StoredKeyStates.None, stored.ReadAsync().GetAwaiter().GetResult());

        Assert.IsTrue(StoredKeys.IsPlausible("eight-ch") && StoredKeys.IsPlausible(new string('k', 200)));
        Assert.IsFalse(StoredKeys.IsPlausible("seven-c") || StoredKeys.IsPlausible(new string('k', 201)) || StoredKeys.IsPlausible("two words here")
            || StoredKeys.IsPlausible(string.Empty) || StoredKeys.IsPlausible(null));
    }

    private static OnlineServiceRow Row(OnlineSettingsViewModel online, string id) => online.Services.Single(row => row.Id == id);

    // An answer of Anthropic's list of models.
    private static HttpResponseMessage ClaudeModels(params string[] names) =>
        FakeModelServer.Json("{\"data\":[" + string.Join(",", names.Select(name =>
            "{\"type\":\"model\",\"id\":\"" + name + "\",\"display_name\":\"" + name + "\",\"created_at\":\"2026-01-01T00:00:00Z\"}")) + "],\"has_more\":false,\"first_id\":null,\"last_id\":null}");

    // Runs Test Connection to its end.
    private static void Test(OnlineSettingsViewModel online)
    {
        Assert.IsTrue(online.TestConnectionCommand.CanExecute(null), "Test Connection is off.");
        online.TestConnectionCommand.ExecuteAsync(null).GetAwaiter().GetResult();
    }
}
