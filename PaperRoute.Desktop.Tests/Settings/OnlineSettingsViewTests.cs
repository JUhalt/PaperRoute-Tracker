using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Presenters;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.Desktop.Settings;
using PaperRoute.Desktop.Tests.Input;
using PaperRoute.Desktop.Tests.Legibility;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Settings.OnlineAndAssistant;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Settings;

// The Settings page's Online services and AI assistant tabs in the real
// window (#435, build 20, SETTINGSONLINE; #375), over the example library in
// a temporary folder: both tabs' parts and their names for a screen reader in
// Light, Dark and the four contrast themes, the keyboard's order, a key typed
// into the masked box and saved to the key store, Enter and Escape kept in
// the key panel, a refused field taking the keyboard, Work offline reaching
// the rail, and the settings read back from disk by a new session. The key
// store is the test's own (KeyStoreDoubleTests) and every key is made up.
[TestClass]
public sealed class OnlineSettingsViewTests : KeyStoreDoubleTests
{
    // The main window's own size (MainWindow.axaml).
    private const double DefaultWidth = 1280;
    private const double DefaultHeight = 840;

    private static readonly TimeSpan s_limit = TimeSpan.FromSeconds(30);

    private static readonly string[] s_switches =
    [
        "Settings.Service.updates", "Settings.Service.crossref", "Settings.Service.publication-check", "Settings.Service.orcid-import",
        "Settings.Service.journal-facts", "Settings.Service.journal-suggestions", "Settings.Service.citations",
    ];

    public TestContext TestContext { get; set; } = null!;

    // Both tabs as a person first sees them, in each theme: today's parts in
    // today's words, each control with its AutomationId, its name and its
    // description, the headings marked, and everything under "Turn on the AI
    // assistant" off until it is ticked. A picture of each tab.
    [TestMethod]
    [DataRow("Light", DisplayName = "BothTabsShowTheirPartsNamedForAScreenReader(Light)")]
    [DataRow("Dark", DisplayName = "BothTabsShowTheirPartsNamedForAScreenReader(Dark)")]
    [DataRow("hc1", DisplayName = "BothTabsShowTheirPartsNamedForAScreenReader(hc1)")]
    [DataRow("hc2", DisplayName = "BothTabsShowTheirPartsNamedForAScreenReader(hc2)")]
    [DataRow("hcblack", DisplayName = "BothTabsShowTheirPartsNamedForAScreenReader(hcblack)")]
    [DataRow("hcwhite", DisplayName = "BothTabsShowTheirPartsNamedForAScreenReader(hcwhite)")]
    public void BothTabsShowTheirPartsNamedForAScreenReader(string theme)
    {
        ThemeCase themeCase = ThemeCase.All.Single(known => known.Name == theme);
        using DiskLibrarySession session = OpenExample();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            themeCase.Apply(Application.Current!);
            try
            {
                using BoardWindow board = BoardWindow.Show(session, themeCase.Variant, DefaultWidth, DefaultHeight);
                SettingsPageView view = Open(board, SettingsPageViewModel.OnlineSection);
                var page = (SettingsPageViewModel)view.DataContext!;
                OnlineSettingsViewModel online = page.Online;

                // Online services.
                found.AddRange(Shows(view, "Online services", [
                    OnlineSettingsViewModel.OnlineTitle, OnlineSettingsViewModel.OnlineIntro, OnlineSettingsViewModel.WorkOfflineText,
                    OnlineSettingsViewModel.WorkOfflineHelp, OnlineSettingsViewModel.NewServicesText, OnlineSettingsViewModel.OpenAlexKeyLabel,
                    OnlineSettingsViewModel.OpenAlexKeyHelp, KeyWords.NotAdded, "Add Key...",
                    .. online.Services.Select(row => row.Name), OnlineServiceRow.OpenText, OnlineServiceRow.AssistantOff,
                ]));
                found.AddRange(HasIds(view, "Online services", [.. online.Services.Select(row => row.ToggleId)]));
                if (VisibleTexts(view).Any(text => text.StartsWith("Contacts: ", StringComparison.Ordinal)) || Shown<Control>(view, "Settings.Unreadable") is not null)
                {
                    found.Add("A service's details are open at first, or the page says the settings could not be read");
                }

                // What a service contacts, sends and when opens under its row.
                foreach (OnlineServiceRow row in new[] { online.Services[1], online.Services[7] })
                {
                    found.AddRange(Named(view, row.ToggleId, "What it sends: " + row.Name, null));
                    Click(board, ById<Button>(view, row.ToggleId));
                    found.AddRange(Shows(view, "Online services, " + row.Id + " opened", row.Details, OnlineServiceRow.CloseText));
                    found.AddRange(Named(view, row.ToggleId, "Hide: " + row.Name, null));
                }

                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "settings-onlineservices-open-" + theme.ToLowerInvariant(), TestContext);
                Click(board, ById<Button>(view, online.Services[1].ToggleId));
                Click(board, ById<Button>(view, online.Services[7].ToggleId));
                ById<CheckBox>(view, "Settings.WorkOffline").BringIntoView();
                found.AddRange(HasIds(view, "Online services", ["Settings.WorkOffline", "Settings.OpenAlexKey.Status", "Settings.OpenAlexKey.Add", .. s_switches]));
                found.AddRange(Named(view, "Settings.WorkOffline", OnlineSettingsViewModel.WorkOfflineText, OnlineSettingsViewModel.WorkOfflineHelp));
                found.AddRange(Named(view, "Settings.OpenAlexKey.Add", "Add Key...", KeyWords.NotAdded));
                foreach (OnlineServiceRow row in online.Services.Where(row => row.HasSwitch))
                {
                    found.AddRange(Named(view, row.AutomationId, row.Name, row.SendsText));
                    if (ById<CheckBox>(view, row.AutomationId).IsChecked != true)
                    {
                        found.Add(row.Name + " is not ticked at first");
                    }
                }

                if (Shown<Control>(view, "Settings.OpenAlexKey.Remove") is not null || Shown<Control>(view, "Settings.OpenAlexKey.Box") is not null
                    || Shown<Control>(view, "Settings.Online.WhyNot") is not null)
                {
                    found.Add("Online services shows Remove Key, the key box or the read-only line with no key and a library that saves");
                }

                if (HeadingLevels(view, OnlineSettingsViewModel.OnlineTitle, OnlineSettingsViewModel.OpenAlexKeyLabel) != "2 3")
                {
                    found.Add("Online services' headings are levels " + HeadingLevels(view, OnlineSettingsViewModel.OnlineTitle, OnlineSettingsViewModel.OpenAlexKeyLabel));
                }

                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "settings-onlineservices-" + theme.ToLowerInvariant(), TestContext);

                // AI assistant.
                board.Press(Key.I, RawInputModifiers.Alt);
                found.AddRange(Shows(view, "AI assistant", [
                    OnlineSettingsViewModel.AssistantTitle, OnlineSettingsViewModel.TurnOnText, OnlineSettingsViewModel.AssistantIntro,
                    OnlineSettingsViewModel.ClaudeChoiceText, OnlineSettingsViewModel.ModelLabel, OnlineSettingsViewModel.ClaudeKeyLabel,
                    "Add Claude Key...", OnlineSettingsViewModel.GetAKeyText, OnlineSettingsViewModel.ServerChoiceText, OnlineSettingsViewModel.AddressLabel,
                    OnlineSettingsViewModel.EnterAddressText, OnlineSettingsViewModel.ServerKeyLabel, "Add Server Key...",
                    OnlineSettingsViewModel.TestConnectionText, OnlineSettingsViewModel.ForgetText, OnlineSettingsViewModel.AsksEveryTimeText,
                ]));
                string[] off =
                [
                    "Settings.Assistant.Claude", "Settings.Assistant.ClaudeModel", "Settings.Assistant.ClaudeModels", "Settings.ClaudeKey.Add",
                    "Settings.Assistant.GetAKey", "Settings.Assistant.Compatible", "Settings.Assistant.Endpoint", "Settings.Assistant.EndpointModel",
                    "Settings.ServerKey.Add", "Settings.Assistant.TestConnection", "Settings.Assistant.Forget",
                ];
                found.AddRange(HasIds(view, "AI assistant", ["Settings.Assistant.Enabled", "Settings.ClaudeKey.Status", "Settings.ServerKey.Status",
                    "Settings.Assistant.EndpointCheck", "Settings.Assistant.Choices", .. off]));
                found.AddRange(Named(view, "Settings.Assistant.Enabled", OnlineSettingsViewModel.TurnOnText, OnlineSettingsViewModel.AssistantIntro));
                found.AddRange(Named(view, "Settings.Assistant.Claude", OnlineSettingsViewModel.ClaudeChoiceText, null));
                found.AddRange(Named(view, "Settings.Assistant.Compatible", OnlineSettingsViewModel.ServerChoiceText, null));
                found.AddRange(Named(view, "Settings.Assistant.ClaudeModel", OnlineSettingsViewModel.ClaudeModelName, null));
                found.AddRange(Named(view, "Settings.Assistant.ClaudeModels", OnlineSettingsViewModel.ClaudeModelsName, null));
                found.AddRange(Named(view, "Settings.Assistant.Endpoint", OnlineSettingsViewModel.ServerAddressName, OnlineSettingsViewModel.EnterAddressText));
                found.AddRange(Named(view, "Settings.Assistant.EndpointModel", OnlineSettingsViewModel.ServerModelName, null));
                found.AddRange(Named(view, "Settings.Assistant.TestConnection", OnlineSettingsViewModel.TestConnectionText, null));
                found.AddRange(Named(view, "Settings.Assistant.Forget", OnlineSettingsViewModel.ForgetText, OnlineSettingsViewModel.AsksEveryTimeText));
                found.AddRange(Named(view, "Settings.ClaudeKey.Add", "Add Claude Key...", KeyWords.NotAdded));
                found.AddRange(Named(view, "Settings.ServerKey.Add", "Add Server Key...", KeyWords.NotAdded));
                found.AddRange(off.Where(id => ById<Control>(view, id).IsEffectivelyEnabled).Select(id => id + " is on while the assistant is off"));
                if (ById<TextBox>(view, "Settings.Assistant.Endpoint").PlaceholderText != OnlineSettingsViewModel.AddressExample
                    || ById<TextBox>(view, "Settings.Assistant.EndpointModel").PlaceholderText != OnlineSettingsViewModel.ServerModelExample)
                {
                    found.Add("The server's boxes do not show today's examples");
                }

                if (Shown<Control>(view, "Settings.Assistant.Offline") is not null || Shown<Control>(view, "Settings.Assistant.TestResult") is not null
                    || Shown<Control>(view, "Settings.Assistant.TestSends") is not null)
                {
                    found.Add("AI assistant shows the offline line or a test's lines with the assistant off and online");
                }

                // Turned on: Claude's part is on, the server's stays off.
                Click(board, ById<CheckBox>(view, "Settings.Assistant.Enabled"));
                string[] on = ["Settings.Assistant.Claude", "Settings.Assistant.ClaudeModel", "Settings.Assistant.ClaudeModels", "Settings.ClaudeKey.Add",
                    "Settings.Assistant.GetAKey", "Settings.Assistant.Compatible"];
                found.AddRange(on.Where(id => !ById<Control>(view, id).IsEffectivelyEnabled).Select(id => id + " is off though the assistant is on with Claude"));
                found.AddRange(new[] { "Settings.Assistant.Endpoint", "Settings.Assistant.EndpointModel", "Settings.ServerKey.Add", "Settings.Assistant.TestConnection" }
                    .Where(id => ById<Control>(view, id).IsEffectivelyEnabled).Select(id => id + " is on though Claude is chosen and has no key"));
                found.AddRange(Shows(view, "AI assistant, turned on", OnlineSettingsViewModel.NeedsClaudeKeyText));
                if (ById<RadioButton>(view, "Settings.Assistant.Claude").IsChecked != true || ById<ComboBox>(view, "Settings.Assistant.ClaudeModels").SelectedItem as string != "claude-opus-5-5"
                    || ById<TextBox>(view, "Settings.Assistant.ClaudeModel").Text != "claude-opus-5-5")
                {
                    found.Add("Claude and today's first model are not chosen at first");
                }

                if (HeadingLevels(view, OnlineSettingsViewModel.AssistantTitle) != "2")
                {
                    found.Add("AI assistant's heading is level " + HeadingLevels(view, OnlineSettingsViewModel.AssistantTitle));
                }

                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "settings-aiassistant-" + theme.ToLowerInvariant(), TestContext);
                page.DiscardCommand.Execute(null);
                Dispatcher.UIThread.RunJobs();
            }
            finally
            {
                ThemeCase.Light.Apply(Application.Current!);
            }

            return found;
        });

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // Tab walks each tab in today's order, top to bottom, and every stop is
    // named for a screen reader; walking the tabs edits nothing.
    [TestMethod]
    public void TabWalksBothTabsInOrderAndEveryStopIsNamed()
    {
        using DiskLibrarySession session = OpenExample();

        (List<string> problems, string onlineStops, string offStops, string onStops, bool compatibleIsLast) = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            SettingsPageView view = Open(board, SettingsPageViewModel.OnlineSection);
            var page = (SettingsPageViewModel)view.DataContext!;

            board.Press(Key.O, RawInputModifiers.Alt);
            string online = string.Join(" ", Walk(board, view, found, "Online services")
                .Where(id => id == "Settings.WorkOffline" || id.StartsWith("Settings.Service.", StringComparison.Ordinal) || id.StartsWith("Settings.OpenAlexKey.", StringComparison.Ordinal)));

            board.Press(Key.I, RawInputModifiers.Alt);
            string assistantOff = string.Join(" ", Walk(board, view, found, "AI assistant").Where(IsAssistantStop));
            if (page.IsEdited)
            {
                found.Add("Walking the tabs edited the page");
            }

            Click(board, ById<CheckBox>(view, "Settings.Assistant.Enabled"));
            board.Press(Key.I, RawInputModifiers.Alt);
            List<string> walked = [.. Walk(board, view, found, "AI assistant, turned on").Where(IsAssistantStop)];

            // The tab's link to the guide is its last stop (#435, build 20, HELP).
            if (!walked.Remove("Settings.Assistant.WhatItSends"))
            {
                found.Add("What the AI assistant sends is not reached");
            }

            bool last = !walked.Contains("Settings.Assistant.Compatible") || walked[^1] == "Settings.Assistant.Compatible";
            string assistantOn = string.Join(" ", walked.Where(id => id != "Settings.Assistant.Compatible"));
            page.DiscardCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            return (found, online, assistantOff, assistantOn, last);
        });

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
        Assert.AreEqual(
            "Settings.WorkOffline " + string.Join(" ", s_switches.Select(id => id + " " + id + ".Details")) +
            " Settings.Service.assistant-claude.Details Settings.Service.assistant-compatible.Details Settings.OpenAlexKey.Add",
            onlineStops);
        Assert.AreEqual("Settings.Assistant.Enabled Settings.Assistant.WhatItSends", offStops, "With the assistant off, only its switch and the link to the guide take the keyboard.");
        Assert.AreEqual(
            "Settings.Assistant.Enabled Settings.Assistant.Claude Settings.Assistant.ClaudeModel Settings.Assistant.ClaudeModels Settings.ClaudeKey.Add Settings.Assistant.GetAKey",
            onStops);
        Assert.IsTrue(compatibleIsLast, "The other service's choice is reached before Claude's own fields.");
    }

    // A key typed into the key panel: the box takes the keyboard and is
    // masked, Show shows it, Enter adds it without saving the page, Escape
    // closes the panel without leaving the page; then a service turned off,
    // the assistant turned on with a server on this computer and its key,
    // and Save. The keys are in the key store, sealed, and nowhere else; a
    // new session reads the settings back from disk.
    [TestMethod]
    public void AKeyTypedInTheMaskedBoxIsSavedAndTheSettingsAreReadBackFromDisk()
    {
        List<string> problems;
        using (DiskLibrarySession session = OpenExample())
        {
            problems = Headless.Run(() =>
            {
                var found = new List<string>();
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);

                // The rail's Online button opens Online services.
                board.Shell.RailCommands[0].Command.Execute(null);
                Dispatcher.UIThread.RunJobs();
                SettingsPageView view = PageView(board);
                var page = (SettingsPageViewModel)view.DataContext!;
                Assert.IsTrue(BoardWindow.WaitFor(() => page.KeysRead.IsCompleted, s_limit), "The stored keys were not read.");
                KeyRowViewModel openAlex = page.Online.OpenAlexKey;
                Click(board, ById<CheckBox>(view, "Settings.Service.crossref"));

                Click(board, ById<Button>(view, "Settings.OpenAlexKey.Add"));
                TextBox box = ById<TextBox>(view, "Settings.OpenAlexKey.Box");
                if (!ReferenceEquals(FocusWalk.Focused(board.Window), box))
                {
                    found.Add("The key box did not take the keyboard when its panel opened");
                }

                TextPresenter drawn = box.GetVisualDescendants().OfType<TextPresenter>().First();
                if (box.PasswordChar != '\u2022' || box.RevealPassword || drawn.PasswordChar != '\u2022' || drawn.RevealPassword)
                {
                    found.Add("The key box is not masked");
                }

                found.AddRange(Named(view, "Settings.OpenAlexKey.Box", "OpenAlex key", null));
                found.AddRange(Shows(view, "The key panel", "Add OpenAlex Key", openAlex.Words.Intro, openAlex.Words.Privacy, "Open openalex.org/settings/api",
                    KeyWords.KeyLabel, KeyWords.ShowText, KeyWords.AddKeyText, KeyWords.CancelText));
                found.AddRange(HasIds(view, "The key panel", "Settings.OpenAlexKey.Box", "Settings.OpenAlexKey.Show", "Settings.OpenAlexKey.AddKey",
                    "Settings.OpenAlexKey.Cancel", "Settings.OpenAlexKey.KeyPage"));

                // A text that is no key: the panel says so, and Enter neither
                // adds it nor saves the page.
                PaperRoute.Desktop.Tests.Input.Keyboard.Type(board.Window, "two words");
                found.AddRange(Shows(view, "The key panel", KeyWords.OneWordHint));
                if (ById<Button>(view, "Settings.OpenAlexKey.AddKey").IsEffectivelyEnabled)
                {
                    found.Add("Add Key is on for a text that is no key");
                }

                board.Press(Key.Enter);
                if (!openAlex.IsEntering || openAlex.HasPendingKey || !page.IsEdited || board.Shell.Notice == SettingsPageViewModel.SavedNotice)
                {
                    found.Add("Enter on a text that is no key closed the panel, added it, or saved the page");
                }

                // Escape closes the panel; the page stays, edits and all.
                board.Press(Key.Escape);
                if (openAlex.IsEntering || !page.IsEdited || !ReferenceEquals(board.Shell.CurrentPage, page))
                {
                    found.Add("Escape in the key box did not close the panel, or left the page");
                }

                if (!(FocusWalk.Focused(board.Window) is Button back && AutomationProperties.GetAutomationId(back) == "Settings.OpenAlexKey.Add"))
                {
                    found.Add("After Escape the keyboard is not back on Add Key...");
                }

                // The key itself: typed, shown with Show, added with Enter.
                Click(board, ById<Button>(view, "Settings.OpenAlexKey.Add"));
                box = ById<TextBox>(view, "Settings.OpenAlexKey.Box");
                if (box.Text is { Length: > 0 })
                {
                    found.Add("The key box opens with the text typed before");
                }

                PaperRoute.Desktop.Tests.Input.Keyboard.Type(board.Window, MadeUpKeys.OpenAlex);
                if (openAlex.EntryText != MadeUpKeys.OpenAlex)
                {
                    found.Add("The text typed did not reach the key panel");
                }

                Click(board, ById<CheckBox>(view, "Settings.OpenAlexKey.Show"));
                if (!box.RevealPassword)
                {
                    found.Add("Show does not show the key");
                }

                Click(board, ById<CheckBox>(view, "Settings.OpenAlexKey.Show"));
                box.Focus(NavigationMethod.Tab);
                Dispatcher.UIThread.RunJobs();
                board.Press(Key.Enter);
                if (openAlex.IsEntering || !openAlex.HasPendingKey || !page.IsEdited || board.Shell.Notice == SettingsPageViewModel.SavedNotice)
                {
                    found.Add("Enter in the key box did not add the key, or saved the page");
                }

                found.AddRange(Shows(view, "Online services, a key added", KeyWords.WillBeAdded, "Replace Key...", "Remove Key"));
                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "settings-key-added-light", TestContext);

                // The assistant, with a server on this computer and its key.
                board.Press(Key.I, RawInputModifiers.Alt);
                Click(board, ById<CheckBox>(view, "Settings.Assistant.Enabled"));
                Click(board, ById<RadioButton>(view, "Settings.Assistant.Compatible"));
                TypeInto(board, ById<TextBox>(view, "Settings.Assistant.Endpoint"), "http://localhost:11434/v1");
                found.AddRange(Shows(view, "AI assistant", OnlineSettingsViewModel.OnThisComputerText));
                TypeInto(board, ById<TextBox>(view, "Settings.Assistant.EndpointModel"), "llama3.1");
                Click(board, ById<Button>(view, "Settings.ServerKey.Add"));
                if (!ReferenceEquals(FocusWalk.Focused(board.Window), ById<TextBox>(view, "Settings.ServerKey.Box")))
                {
                    found.Add("The server key's box did not take the keyboard");
                }

                PaperRoute.Desktop.Tests.Input.Keyboard.Type(board.Window, MadeUpKeys.Server);
                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "settings-key-panel-light", TestContext);
                Click(board, ById<Button>(view, "Settings.ServerKey.AddKey"));
                if (!page.Online.ServerKey.HasPendingKey)
                {
                    found.Add("Add Key did not add the server key");
                }

                found.AddRange(Shows(view, "AI assistant",
                    "Test Connection sends only your server key to localhost:11434, to list its models. Nothing leaves this computer."));

                board.Click(view.FindControl<Button>("SaveButton") ?? throw new AssertFailedException("The page has no Save."));
                if (!BoardWindow.WaitFor(() => board.Shell.Notice == SettingsPageViewModel.SavedNotice, s_limit))
                {
                    found.Add("Save said \"" + board.Shell.Notice + "\"");
                }

                Dispatcher.UIThread.RunJobs();
                string states = string.Join(" | ", page.Online.Keys.Select(key => key.StatusText));
                if (states != "Added | Not added | Added" || page.IsEdited)
                {
                    found.Add("After Save the keys read " + states + (page.IsEdited ? ", and the page is still edited" : string.Empty));
                }

                foreach (Key letter in new[] { Key.O, Key.I })
                {
                    board.Press(letter, RawInputModifiers.Alt);
                    found.AddRange(VisibleTexts(view).Where(text => text.Contains("made-up", StringComparison.Ordinal)).Select(text => "The page shows a key: " + text));
                }

                return found;
            });
        }

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
        Assert.AreEqual(MadeUpKeys.OpenAlex, Store().Load(StoredKeys.OpenAlex), "The key store does not hold the OpenAlex key typed.");
        Assert.AreEqual(MadeUpKeys.Server, Store().LoadFor(StoredKeys.Server, "http://localhost:11434"), "The key store does not hold the server key for its address.");
        IReadOnlyList<string> files = FilesHolding(MadeUpKeys.OpenAlex, MadeUpKeys.Server);
        Assert.IsEmpty(files, "A file holds a key as text: " + string.Join(", ", files));

        using DiskLibrarySession reread = OpenExample();
        OnlineServicesSettings saved = reread.Settings.OnlineServices;
        Assert.AreEqual(
            "False | crossref | True Compatible http://localhost:11434/v1 llama3.1 http://localhost:11434",
            $"{saved.WorkOffline} | {string.Join(" ", saved.TurnedOff)} | {saved.Assistant.Enabled} {saved.Assistant.Provider} {saved.Assistant.Endpoint} " +
            $"{saved.Assistant.EndpointModel} {saved.Assistant.EndpointKeyOrigin}");
    }

    // Work offline ticked and saved in the window: the switches go off and
    // keep their ticks, General's start-up update check and the assistant say
    // they are stopped, the rail's Online button says Working offline, the
    // core's gate refuses, and a new session reads it back from disk.
    [TestMethod]
    public void WorkOfflineSavedInTheWindowReachesTheRailAndTheDisk()
    {
        List<string> problems;
        using (DiskLibrarySession session = OpenExample())
        {
            problems = Headless.Run(() =>
            {
                var found = new List<string>();
                using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
                SettingsPageView view = Open(board, SettingsPageViewModel.OnlineSection);
                if (board.Shell.OnlineItem.Label != RailWords.Online)
                {
                    found.Add("The rail says \"" + board.Shell.OnlineItem.Label + "\" before Work offline is ticked");
                }

                Click(board, ById<CheckBox>(view, "Settings.WorkOffline"));
                found.AddRange(s_switches.Where(id => ById<CheckBox>(view, id).IsEffectivelyEnabled).Select(id => id + " can be switched while Work offline is ticked"));
                found.AddRange(s_switches.Where(id => ById<CheckBox>(view, id).IsChecked != true).Select(id => id + " lost its tick"));
                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "settings-onlineservices-offline-light", TestContext);

                board.Press(Key.G, RawInputModifiers.Alt);
                if ((view.FindControl<CheckBox>("CheckAtStartBox") ?? throw new AssertFailedException("General has no start-up check box.")).IsEffectivelyEnabled)
                {
                    found.Add("General's start-up update check can be chosen while Work offline is ticked");
                }

                board.Press(Key.I, RawInputModifiers.Alt);
                found.AddRange(Shows(view, "AI assistant", OnlineSettingsViewModel.AssistantOfflineText));

                board.Click(view.FindControl<Button>("SaveButton") ?? throw new AssertFailedException("The page has no Save."));
                if (!BoardWindow.WaitFor(() => board.Shell.Notice == SettingsPageViewModel.SavedNotice, s_limit))
                {
                    found.Add("Save said \"" + board.Shell.Notice + "\"");
                }

                Dispatcher.UIThread.RunJobs();
                if (board.Shell.OnlineItem.Label != RailWords.WorkingOffline || !OnlineAccess.IsWorkingOffline)
                {
                    found.Add("After Save the rail says \"" + board.Shell.OnlineItem.Label + "\" and the gate holds Work offline " + OnlineAccess.IsWorkingOffline);
                }

                Easing.WaitUntilSteady(board.Window);
                Pictures.Save(board.Window, "settings-aiassistant-offline-light", TestContext);
                return found;
            });
        }

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
        using DiskLibrarySession reread = OpenExample();
        Assert.IsTrue(reread.Settings.OnlineServices.WorkOffline, "The settings file does not hold Work offline.");
        Assert.IsEmpty(reread.Settings.OnlineServices.TurnedOff, "Work offline turned services off in the file.");
    }

    // A settings file that could not be read: the line that says why Work
    // offline is on shows over the tabs, whichever is open (#375), and goes
    // once the settings are saved.
    [TestMethod]
    public void SettingsThatCouldNotBeReadAreSaidOnEveryTab()
    {
        OpenExample().Dispose();
        File.WriteAllText(Path.Combine(Root, "settings.json"), "{ not settings");
        using DiskLibrarySession session = OpenExample();

        List<string> problems = Headless.Run(() =>
        {
            var found = new List<string>();
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            SettingsPageView view = Open(board, SettingsPageViewModel.GeneralSection);
            foreach (Key letter in new[] { Key.G, Key.A, Key.O, Key.I })
            {
                board.Press(letter, RawInputModifiers.Alt);
                found.AddRange(Shows(view, "The tab of " + letter, OnlineSettingsViewModel.UnreadableText));
            }

            board.Press(Key.O, RawInputModifiers.Alt);
            Easing.WaitUntilSteady(board.Window);
            Pictures.Save(board.Window, "settings-unreadable-light", TestContext);
            board.Click(view.FindControl<Button>("SaveButton") ?? throw new AssertFailedException("The page has no Save."));
            if (!BoardWindow.WaitFor(() => board.Shell.Notice == SettingsPageViewModel.SavedNotice, s_limit) || Shown<Control>(view, "Settings.Unreadable") is not null)
            {
                found.Add("After Save the page still says the settings could not be read, or said \"" + board.Shell.Notice + "\"");
            }

            return found;
        });

        Assert.IsEmpty(problems, Environment.NewLine + string.Join(Environment.NewLine, problems));
    }

    // A save refused for the assistant's address selects the AI assistant
    // tab, says what to enter in the notice, and gives the address box the
    // keyboard.
    [TestMethod]
    public void ARefusedAssistantFieldTakesTheKeyboard()
    {
        using DiskLibrarySession session = OpenExample();

        (int tab, string notice, string focused) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            SettingsPageView view = Open(board, SettingsPageViewModel.GeneralSection);
            var page = (SettingsPageViewModel)view.DataContext!;
            page.Online.AssistantEnabled = true;
            page.Online.IsCompatible = true;
            Dispatcher.UIThread.RunJobs();

            board.Click(view.FindControl<Button>("SaveButton") ?? throw new AssertFailedException("The page has no Save."));
            Dispatcher.UIThread.RunJobs();
            string id = FocusWalk.Focused(board.Window) is Control control ? AutomationProperties.GetAutomationId(control) ?? control.GetType().Name : "nothing";
            int selected = (view.FindControl<TabControl>("SettingsTabs") ?? throw new AssertFailedException("The page has no tabs.")).SelectedIndex;
            string said = board.Shell.Notice;
            page.DiscardCommand.Execute(null);
            Dispatcher.UIThread.RunJobs();
            return (selected, said, id);
        });

        Assert.AreEqual(3, tab, "Save did not select the AI assistant tab.");
        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + OnlineSettingsViewModel.EnterAddressText, notice);
        Assert.AreEqual("Settings.Assistant.Endpoint", focused, "The address box did not take the keyboard.");
    }

    // Save with a text in the key box that is no key selects Online services
    // and gives that box the keyboard; with a key in it, Save adds the key.
    [TestMethod]
    public void SaveWithAKeyStillInTheBoxNamesTheBoxOrAddsTheKey()
    {
        using DiskLibrarySession session = OpenExample();

        (string refused, string text, string focused, string saved) = Headless.Run(() =>
        {
            using BoardWindow board = BoardWindow.Show(session, ThemeVariant.Light, DefaultWidth, DefaultHeight);
            SettingsPageView view = Open(board, SettingsPageViewModel.OnlineSection);
            Click(board, ById<Button>(view, "Settings.OpenAlexKey.Add"));
            PaperRoute.Desktop.Tests.Input.Keyboard.Type(board.Window, "two words");
            board.Press(Key.G, RawInputModifiers.Alt);
            board.Click(view.FindControl<Button>("SaveButton") ?? throw new AssertFailedException("The page has no Save."));
            Dispatcher.UIThread.RunJobs();
            string said = board.Shell.Notice;
            string id = FocusWalk.Focused(board.Window) is Control control ? AutomationProperties.GetAutomationId(control) ?? control.GetType().Name : "nothing";
            string kept = ById<TextBox>(view, "Settings.OpenAlexKey.Box").Text ?? string.Empty;

            PaperRoute.Desktop.Tests.Input.Keyboard.Type(board.Window, MadeUpKeys.OpenAlex);
            board.Click(view.FindControl<Button>("SaveButton") ?? throw new AssertFailedException("The page has no Save."));
            BoardWindow.WaitFor(() => board.Shell.Notice == SettingsPageViewModel.SavedNotice, s_limit);
            return (said, kept, id, board.Shell.Notice);
        });

        Assert.AreEqual(SettingsPageViewModel.RefusedNoticeStart + "The OpenAlex key you typed can't be added. Correct it, or choose Cancel under it, then save.", refused);
        Assert.AreEqual("two words", text, "The refused save cleared the box.");
        Assert.AreEqual("Settings.OpenAlexKey.Box", focused, "The key box did not take the keyboard.");
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, saved);
        Assert.AreEqual(MadeUpKeys.OpenAlex, Store().Load(StoredKeys.OpenAlex), "Save did not add the key left in the box.");
    }

    // Opens Settings at a section and waits for the stored keys' read.
    private static SettingsPageView Open(BoardWindow board, string section)
    {
        Assert.IsTrue(board.Shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: section)).GetAwaiter().GetResult(), "Settings did not show.");
        Dispatcher.UIThread.RunJobs();
        SettingsPageView view = PageView(board);
        var page = (SettingsPageViewModel)view.DataContext!;
        Assert.IsTrue(BoardWindow.WaitFor(() => page.KeysRead.IsCompleted, s_limit), "The stored keys were not read.");
        Dispatcher.UIThread.RunJobs();
        return view;
    }

    // The one Settings view the page host shows.
    private static SettingsPageView PageView(BoardWindow board) =>
        board.Window.GetVisualDescendants().OfType<SettingsPageView>().SingleOrDefault(view => view.IsEffectivelyVisible)
        ?? throw new AssertFailedException("The window shows no Settings page.");

    // The control shown with that AutomationId, or none.
    private static T? Shown<T>(Control root, string id)
        where T : Control =>
        root.GetVisualDescendants().OfType<T>().FirstOrDefault(control => control.IsEffectivelyVisible && AutomationProperties.GetAutomationId(control) == id);

    private static T ById<T>(Control root, string id)
        where T : Control =>
        Shown<T>(root, id) ?? throw new AssertFailedException($"The tab shown has no {typeof(T).Name} {id}.");

    // Scrolls a control into its tab's view, then clicks it.
    private static void Click(BoardWindow board, Control control)
    {
        control.BringIntoView();
        Dispatcher.UIThread.RunJobs();
        board.Click(control);
    }

    // Gives a box the keyboard, selects its text and types over it.
    private static void TypeInto(BoardWindow board, TextBox box, string text)
    {
        box.BringIntoView();
        box.Focus(NavigationMethod.Tab);
        box.SelectAll();
        Dispatcher.UIThread.RunJobs();
        PaperRoute.Desktop.Tests.Input.Keyboard.Type(board.Window, text);
    }

    // The AutomationIds of the stops Tab reaches on the page, in order; a
    // stop with no name for a screen reader is a finding.
    private static List<string> Walk(BoardWindow board, SettingsPageView view, List<string> found, string tab)
    {
        var ids = new List<string>();
        foreach (Control stop in FocusWalk.Tab(board.Window, 90).Where(stop => stop.GetVisualAncestors().Contains(view)))
        {
            string id = AutomationProperties.GetAutomationId(stop) ?? string.Empty;
            ids.Add(id);
            if (string.IsNullOrWhiteSpace(ControlAutomationPeer.CreatePeerForElement(stop).GetName()))
            {
                found.Add($"{tab}: {stop.GetType().Name} {id} has no name");
            }
        }

        if (ids.Count == 0)
        {
            found.Add(tab + ": Tab reaches nothing on the page");
        }

        return ids;
    }

    private static bool IsAssistantStop(string id) =>
        id.StartsWith("Settings.Assistant.", StringComparison.Ordinal) || id.StartsWith("Settings.ClaudeKey.", StringComparison.Ordinal)
        || id.StartsWith("Settings.ServerKey.", StringComparison.Ordinal);

    // What is wrong with the name or the description a screen reader is
    // given for the control with that AutomationId; description null: none
    // is checked.
    private static IEnumerable<string> Named(SettingsPageView view, string id, string name, string? description)
    {
        Control? control = Shown<Control>(view, id);
        if (control is null)
        {
            return [$"No control {id} is shown"];
        }

        var found = new List<string>();
        string said = ControlAutomationPeer.CreatePeerForElement(control).GetName();
        if (said != name)
        {
            found.Add($"{id} is named \"{said}\", not \"{name}\"");
        }

        if (description is not null && AutomationProperties.GetHelpText(control) != description)
        {
            found.Add($"{id} is described as \"{AutomationProperties.GetHelpText(control)}\", not \"{description}\"");
        }

        return found;
    }

    // The heading levels of the text blocks shown with those texts.
    private static string HeadingLevels(SettingsPageView view, params string[] texts) =>
        string.Join(" ", texts.Select(text => view.GetVisualDescendants().OfType<TextBlock>()
            .Where(block => block.IsEffectivelyVisible && block.Text == text).Select(AutomationProperties.GetHeadingLevel).DefaultIfEmpty(-1).Max()));

    private static List<string> VisibleTexts(SettingsPageView view)
    {
        Dispatcher.UIThread.RunJobs();
        return [.. view.GetVisualDescendants().Where(visual => visual is Visual { IsEffectivelyVisible: true }).SelectMany(TextsOf)];
    }

    // Each text the tab shown should draw, that it does not.
    private static IEnumerable<string> Shows(SettingsPageView view, string tab, params string[] texts)
    {
        HashSet<string> drawn = [.. VisibleTexts(view)];
        return texts.Where(text => !drawn.Contains(text)).Select(text => $"{tab}: \"{text}\" is not shown");
    }

    private static IEnumerable<string> TextsOf(Visual visual) => visual switch
    {
        AccessText { Text: { Length: > 0 } text } => [text.Replace("_", string.Empty, StringComparison.Ordinal)],
        TextBlock { Text: { Length: > 0 } text } => [text],
        ContentPresenter { Content: string text } => [text],
        TextPresenter { Text: { Length: > 0 } text, PasswordChar: '\0' } => [text],
        TextPresenter { Text: { Length: > 0 } text, RevealPassword: true } => [text],
        _ => [],
    };

    // Each AutomationId the tab shown should hold, that it does not.
    private static IEnumerable<string> HasIds(SettingsPageView view, string tab, params string[] ids)
    {
        HashSet<string> held = [.. view.GetVisualDescendants().OfType<Control>().Where(control => control.IsEffectivelyVisible)
            .Select(AutomationProperties.GetAutomationId).OfType<string>()];
        return ids.Where(id => !held.Contains(id)).Select(id => $"{tab}: no control {id}");
    }
}
