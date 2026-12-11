using ManuscriptPipeline.Models;
using PaperRoute.Desktop.Tests.Board;
using PaperRoute.ViewModels;
using PaperRoute.ViewModels.Board;
using PaperRoute.ViewModels.Keys;
using PaperRoute.ViewModels.Settings;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Settings;

// The Settings page's model (#375, #435; survey of December 9, SE1): the
// four tabs, today's words, ranges and defaults (SettingsForm.vb), loading
// from the session, the one Save through SaveSettingsAsync from a copy,
// Cancel, a refused value, the busy flag and the leave guard. Every page is
// made from the standard catalog's row through a navigator, as the shell
// makes it, over a library held in memory: nothing here touches storage.
[TestClass]
public sealed class SettingsPageViewModelTests
{
    [TestMethod]
    public void AllFourTabsAreListedInOrder()
    {
        SettingsPageViewModel page = new SettingsHarness(new MemorySession([], Papers.Today)).Page;

        Assert.AreEqual("General | Attention & reminders | Online services | AI assistant", string.Join(" | ", page.Tabs.Select(tab => tab.Name)));
        Assert.AreEqual("_General | _Attention & reminders | _Online services | A_I assistant", string.Join(" | ", page.Tabs.Select(tab => tab.Header)));
        Assert.AreEqual("G A O I", string.Join(" ", page.Tabs.Select(tab => tab.AccessKey)));
        Assert.AreEqual("1 of 4 | 2 of 4 | 3 of 4 | 4 of 4", string.Join(" | ", page.Tabs.Select(tab => tab.PlaceText)));
        Assert.AreEqual("False False True True", string.Join(" ", page.Tabs.Select(tab => tab.IsComing)));
        StringAssert.Contains(page.Tabs[2].ComingText, "Work offline");
        StringAssert.Contains(page.Tabs[2].ComingText, "OpenAlex key");
        StringAssert.Contains(page.Tabs[3].ComingText, "Test Connection");
        Assert.AreEqual(SettingsPageViewModel.PageTitle, page.Title);
        Assert.AreEqual(PageCatalog.Standard.Find(PageKey.Settings).Label, page.Title, "The title is the catalog row's label.");
    }

    // Today's LoadValues over a new AppSettings (SettingsForm.vb:1796-1843;
    // AppSettings.vb), and today's words and ranges (:383-391, 438-464,
    // 514-558, 609-631, 683-718).
    [TestMethod]
    public void TheDefaultsAndLabelsMatchTodaysPreferences()
    {
        SettingsPageViewModel page = new SettingsHarness(new MemorySession([], Papers.Today)).Page;

        Assert.IsTrue(page.IsLoaded);
        Assert.AreEqual(AppAppearance.System, page.Appearance);
        Assert.IsTrue(page.IsFollowSystem);
        Assert.IsFalse(page.IsLight || page.IsDark);
        Assert.AreEqual("Stable | Preview", string.Join(" | ", page.UpdateChannels));
        Assert.AreEqual(0, page.UpdateChannelIndex);
        Assert.IsTrue(page.CheckForUpdatesAutomatically);
        Assert.IsFalse(page.ReminderNotificationsEnabled);
        Assert.AreEqual(
            "Suggest the File Drawer after [1-20] rejections = 3 | Flag a long review after [1-730] days = 90 | " +
            "Warn about revision deadlines [1-180] days early = 14 | Treat a rejection as recent for [1-365] days = 30 | " +
            "Include upcoming reminders [0-30] days ahead = 3",
            string.Join(" | ", page.Numbers.Select(number => $"{number.Label} [{number.Minimum}-{number.Maximum}] {number.Suffix} = {number.Value}")));
        Assert.AreEqual("General AttentionReminders AttentionReminders AttentionReminders AttentionReminders", string.Join(" ", page.Numbers.Select(number => number.Tab)));
        Assert.IsFalse(page.Numbers.Any(number => number.HasProblem));
        if (OperatingSystem.IsWindows())
        {
            Assert.AreEqual("Follow Windows", SettingsPageViewModel.FollowSystemText);
        }

        StringAssert.StartsWith(SettingsPageViewModel.RemindersHelp, "Notifications are optional.");
        Assert.IsFalse(page.IsEdited, "Reading the settings is no edit.");
    }

    // The reminder card's words per system (wave 2's join): Windows keeps
    // today's exactly; Linux and macOS name no Windows notification. The page
    // shows the running system's.
    [TestMethod]
    [DataRow(true, "Reminders & Windows Notifications", "Show a Windows reminder notification when PaperRoute starts",
        "Notifications are optional. The Deadlines page remains available even if Windows suppresses notifications.", DisplayName = "Windows")]
    [DataRow(false, "Reminders & Notifications", "Show a reminder notification when PaperRoute starts",
        "Notifications are optional. The Deadlines page remains available even if the system suppresses notifications.", DisplayName = "Linux and macOS")]
    public void TheReminderWordsNameWindowsOnlyOnWindows(bool windows, string title, string showAtStart, string help)
    {
        ReminderWords words = ReminderWords.For(windows);
        Assert.AreEqual(title, words.Title);
        Assert.AreEqual(showAtStart, words.ShowAtStart);
        Assert.AreEqual(help, words.Help);
        if (windows == OperatingSystem.IsWindows())
        {
            Assert.AreSame(words, SettingsPageViewModel.Reminders, "The page shows the running system's words.");
            Assert.AreEqual(title, SettingsPageViewModel.RemindersTitle);
            Assert.AreEqual(showAtStart, SettingsPageViewModel.RemindersShowAtStart);
            Assert.AreEqual(help, SettingsPageViewModel.RemindersHelp);
        }
    }

    [TestMethod]
    public void ShownReadsTheSessionsSettings()
    {
        var settings = new AppSettings
        {
            Appearance = AppAppearance.Dark,
            FileDrawerSuggestionThreshold = 5,
            LongReviewThresholdDays = 120,
            RevisionWarningDays = 21,
            RecentRejectionThresholdDays = 60,
            ReminderNotificationsEnabled = true,
            ReminderNotificationDaysAhead = 7,
            UpdateChannel = AppUpdateChannel.Preview,
            CheckForUpdatesAutomatically = false,
        };

        SettingsPageViewModel page = new SettingsHarness(new MemorySession([], Papers.Today, settings)).Page;

        Assert.IsTrue(page.IsDark);
        Assert.AreEqual(1, page.UpdateChannelIndex);
        Assert.AreEqual(AppUpdateChannel.Preview, page.UpdateChannel);
        Assert.IsFalse(page.CheckForUpdatesAutomatically);
        Assert.IsTrue(page.ReminderNotificationsEnabled);
        Assert.AreEqual("5 120 21 60 7", string.Join(" ", page.Numbers.Select(number => number.Value)));
    }

    // Values outside today's ranges are shown inside them, as today's boxes did.
    [TestMethod]
    public void AValueOutsideItsRangeIsShownInsideIt()
    {
        var settings = new AppSettings { LongReviewThresholdDays = 5000, ReminderNotificationDaysAhead = -4 };

        SettingsPageViewModel page = new SettingsHarness(new MemorySession([], Papers.Today, settings)).Page;

        Assert.AreEqual(730m, page.LongReview.Value);
        Assert.AreEqual(0m, page.ReminderDaysAhead.Value);
    }

    // A link's section selects its tab (today's OnShown scrolled to a card,
    // SettingsForm.vb:149-163); the rail's Online is ShellViewModel's section.
    [TestMethod]
    public void ASectionOpensItsTab()
    {
        var found = new List<string>();
        foreach ((string? section, int tab) in new (string?, int)[]
                 {
                     (null, 0), ("General", 0), ("Attention", 1), (ShellViewModel.OnlineSection, 2), ("online", 2), ("Assistant", 3), ("Nowhere", 0),
                 })
        {
            int selected = new SettingsHarness(new MemorySession([], Papers.Today), section).Page.SelectedTabIndex;
            if (selected != tab)
            {
                found.Add($"\"{section}\" selected tab {selected}, not {tab}");
            }
        }

        Assert.IsEmpty(found, string.Join(Environment.NewLine, found));
    }

    // Asked for another section while it shows, the page changes tab and keeps the edits.
    [TestMethod]
    public void ASecondRequestChangesTheTabAndKeepsTheEdits()
    {
        var harness = new SettingsHarness(new MemorySession([], Papers.Today));
        harness.Page.LongReview.Value = 45;

        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: ShellViewModel.OnlineSection)).GetAwaiter().GetResult());

        Assert.AreSame(harness.Page, harness.Navigator.CurrentPage);
        Assert.AreEqual(2, harness.Page.SelectedTabIndex);
        Assert.AreEqual(45m, harness.Page.LongReview.Value);
        Assert.IsTrue(harness.Page.IsEdited);
    }

    [TestMethod]
    public void TheTabKeysGoRoundTheStrip()
    {
        SettingsPageViewModel page = new SettingsHarness(new MemorySession([], Papers.Today)).Page;
        var seen = new List<int>();
        for (int press = 0; press < 5; press++)
        {
            page.SelectNextTab();
            seen.Add(page.SelectedTabIndex);
        }

        page.SelectNextTab(backwards: true);
        seen.Add(page.SelectedTabIndex);
        page.SelectedTabIndex = 0;
        page.SelectNextTab(backwards: true);
        seen.Add(page.SelectedTabIndex);

        Assert.AreEqual("1 2 3 0 1 0 3", string.Join(" ", seen));
        Assert.IsTrue(page.SelectTabByAccessKey('o'));
        Assert.AreEqual(2, page.SelectedTabIndex);
        Assert.IsTrue(page.SelectTabByAccessKey('I'));
        Assert.AreEqual(3, page.SelectedTabIndex);
        Assert.IsFalse(page.SelectTabByAccessKey('Z'));
        Assert.AreEqual(3, page.SelectedTabIndex, "A letter no tab has changes nothing.");
    }

    // One Save writes every tab's values into the session's settings, once,
    // through SaveSettingsAsync (SettingsForm.vb ApplyTo, :1892-1941), and
    // leaves what the other tabs and the rest of the app keep.
    [TestMethod]
    public void SaveAppliesEveryTabOnce()
    {
        var settings = new AppSettings { NavigationCollapsed = true, LastReminderNotificationDate = Papers.Today };
        settings.OnlineServices.WorkOffline = true;
        settings.OnlineServices.TurnedOff.Add("openalex");
        var session = new SettingsSession(settings);
        var harness = new SettingsHarness(session);
        SettingsPageViewModel page = harness.Page;

        page.IsLight = true;
        page.FileDrawerThreshold.Value = 6;
        page.UpdateChannelIndex = 1;
        page.CheckForUpdatesAutomatically = false;
        page.SelectedTabIndex = 1;
        page.LongReview.Value = 100;
        page.RevisionWarning.Value = 7;
        page.RecentRejection.Value = 45;
        page.ReminderNotificationsEnabled = true;
        page.ReminderDaysAhead.Value = 10;
        Assert.IsTrue(page.IsEdited);
        harness.Save();

        Assert.HasCount(1, session.Saves);
        Assert.AreEqual("Light, drawer 6, long 100, revision 7, rejection 45, reminders True 10, Preview, check False", SettingsCopy.Line(session.Saves[0]));
        Assert.AreEqual(SettingsCopy.Line(session.Saves[0]), SettingsCopy.Line(session.Settings));
        Assert.AreSame(settings, session.Settings, "The session's own settings are changed in place.");
        Assert.IsTrue(settings.NavigationCollapsed);
        Assert.AreEqual(Papers.Today, settings.LastReminderNotificationDate);
        Assert.IsTrue(settings.OnlineServices.WorkOffline);
        CollectionAssert.AreEqual(new[] { "openalex" }, settings.OnlineServices.TurnedOff);
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.Notices.Notices.Last());
        Assert.IsFalse(page.IsEdited);
        Assert.AreEqual(1, page.SelectedTabIndex, "Save stays on the tab shown.");
        Assert.AreSame(page, harness.Navigator.CurrentPage, "Save stays on the page.");
    }

    // A saved threshold reaches the Board with no library change: today's
    // window renders again after Preferences' OK (Form1.vb:5017). Through the
    // shell and its navigator, as the window does; a failed save renders
    // nothing new.
    [TestMethod]
    public void ASavedThresholdReachesTheBoard()
    {
        var session = new MemorySession([Papers.Waiting("long wait", 100)], Papers.Today);
        ShellViewModel shell = LibrarySessionTests.ShellOver(session);
        shell.Board.Render();
        ChipViewModel chip = shell.Board.Chips.Single(candidate => candidate.Filter == AttentionFilter.LongReview);
        Assert.AreEqual("1 waiting 90+ days", chip.Text);
        Assert.IsTrue(shell.Navigator.GoAsync(new PageRequest(PageKey.Settings, Section: SettingsPageViewModel.AttentionSection)).GetAwaiter().GetResult(), "Settings did not show.");
        var page = (SettingsPageViewModel)shell.CurrentPage;

        page.LongReview.Value = 120;
        page.SaveAsync().GetAwaiter().GetResult();
        Assert.AreEqual("1 waiting 90+ days", chip.Text, "A refused save rendered the Board with values not kept.");

        session.SavesSettings = true;
        page.SaveAsync().GetAwaiter().GetResult();
        Assert.AreEqual(120, session.Settings.LongReviewThresholdDays);
        Assert.AreEqual(0, chip.Count, "The saved threshold did not reach the Board.");
        Assert.AreEqual("0 waiting 120+ days", chip.Text);
    }

    // Today's save is made from a copy, so a failed save changes nothing
    // PaperRoute is using (SettingsForm.vb:2002-2028); the page keeps the edits.
    [TestMethod]
    public void AFailedSaveChangesNothingInUse()
    {
        var session = new SettingsSession { SaveAnswer = false };
        string before = SettingsCopy.Line(session.Settings);
        var harness = new SettingsHarness(session);
        harness.Page.IsDark = true;
        harness.Page.LongReview.Value = 200;
        var saved = new List<AppAppearance>();
        harness.Page.AppearanceSaved += (_, appearance) => saved.Add(appearance);

        harness.Save();

        Assert.HasCount(1, session.Saves, "The save was tried.");
        Assert.AreEqual(before, SettingsCopy.Line(session.Settings), "The settings in use are as they were.");
        Assert.AreEqual(SettingsPageViewModel.FailedNotice, harness.Notices.Notices.Last());
        Assert.IsTrue(harness.Page.IsDark, "The page keeps what was chosen.");
        Assert.AreEqual(200m, harness.Page.LongReview.Value);
        Assert.IsEmpty(saved, "No appearance was saved.");
        Assert.IsTrue(harness.Page.CanSave, "Save can be tried again.");
    }

    // A library that may not be saved (a snapshot; the memory session is
    // one) refuses the save: nothing is written and nothing in use changes.
    [TestMethod]
    public void AReadOnlyLibraryRefusesTheSave()
    {
        var session = new MemorySession([], Papers.Today);
        string before = SettingsCopy.Line(session.Settings);
        var harness = new SettingsHarness(session);
        harness.Page.RevisionWarning.Value = 30;
        harness.Page.IsDark = true;

        harness.Save();

        Assert.AreEqual(before, SettingsCopy.Line(session.Settings));
        Assert.AreEqual(SettingsPageViewModel.ReadOnlyNotice, harness.Notices.Notices.Last());
        Assert.AreEqual(30m, harness.Page.RevisionWarning.Value);

        var snapshot = new SettingsSession { IsReadOnly = true };
        var refused = new SettingsHarness(snapshot);
        refused.Page.IsLight = true;
        refused.Save();
        Assert.IsEmpty(snapshot.Saves);
        Assert.AreEqual(AppAppearance.System, snapshot.Settings.Appearance);
        Assert.AreEqual(SettingsPageViewModel.ReadOnlyNotice, refused.Notices.Notices.Last());
    }

    // A value Save cannot write stops it: its tab is selected, its box
    // named, and the view asked to give it the keyboard (#375: "an error is
    // never on a tab the person is not looking at").
    [TestMethod]
    public void ARefusedValueSelectsItsTabAndNamesTheField()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        SettingsPageViewModel page = harness.Page;
        var asked = new List<NumberSetting>();
        page.ProblemShown += (_, number) => asked.Add(number);
        page.SelectedTabIndex = 1;
        page.LongReview.Value = 60;
        page.FileDrawerThreshold.Value = null;

        harness.Save();

        Assert.IsEmpty(session.Saves, "Nothing was saved.");
        Assert.AreEqual(0, page.SelectedTabIndex, "The File Drawer's tab, General, is selected.");
        Assert.AreEqual(
            SettingsPageViewModel.RefusedNoticeStart + "Suggest the File Drawer after: enter a whole number from 1 to 20.",
            harness.Notices.Notices.Last());
        Assert.AreEqual("Enter a whole number from 1 to 20.", page.FileDrawerThreshold.Problem);
        CollectionAssert.AreEqual(new[] { page.FileDrawerThreshold }, asked);
        Assert.AreEqual(90, session.Settings.LongReviewThresholdDays, "No value of the save went in.");

        page.FileDrawerThreshold.Value = 4;
        page.ReminderDaysAhead.Value = null;
        harness.Save();
        Assert.AreEqual(1, page.SelectedTabIndex);
        Assert.AreSame(page.ReminderDaysAhead, asked.Last());
        Assert.IsEmpty(session.Saves);
    }

    [TestMethod]
    public void AProblemShowsBesideItsBoxOnlyWhileTheValueIsBad()
    {
        NumberSetting days = new SettingsHarness(new MemorySession([], Papers.Today)).Page.RevisionWarning;
        var problems = new List<string>();
        foreach (decimal? value in new decimal?[] { null, 0m, 181m, 2.5m, 1m, 180m })
        {
            days.Value = value;
            problems.Add(value + ": " + (days.HasProblem ? days.Problem : "none"));
        }

        Assert.AreEqual(
            ": Enter a whole number from 1 to 180. | 0: Enter a whole number from 1 to 180. | 181: Enter a whole number from 1 to 180. | " +
            "2.5: Enter a whole number from 1 to 180. | 1: none | 180: none",
            string.Join(" | ", problems));
    }

    // Cancel drops the copy and goes back to the page before, as today's
    // Cancel closed the window; nothing is saved.
    [TestMethod]
    public void CancelDropsTheCopyAndGoesBack()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        string before = SettingsCopy.Line(session.Settings);
        harness.Page.IsDark = true;
        harness.Page.LongReview.Value = 31;

        harness.Page.CancelCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.IsEmpty(session.Saves);
        Assert.AreEqual(before, SettingsCopy.Line(session.Settings));
        Assert.AreEqual(PageKey.Board, harness.Navigator.Current?.Page);
        Assert.IsTrue(harness.Page.IsFollowSystem, "The copy shows the saved values again.");
        Assert.AreEqual(90m, harness.Page.LongReview.Value);

        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
        var again = (SettingsPageViewModel)harness.Navigator.CurrentPage!;
        Assert.AreNotSame(harness.Page, again, "Settings is made afresh on each visit.");
        Assert.IsTrue(again.IsFollowSystem);
    }

    // An untouched page is left without a word.
    [TestMethod]
    public void LeavingAnUntouchedPageAsksNothing()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        harness.Page.SelectedTabIndex = 1;

        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());

        Assert.IsEmpty(harness.Notices.Shown);
        Assert.IsEmpty(session.Saves);
    }

    // Today's Preferences was a dialog, so its changes could not be left
    // behind unseen. A leave with unsaved changes keeps the page and offers
    // Discard and Save in the notice strip; Discard drops the copy, and then
    // the page may be left, with nothing saved.
    [TestMethod]
    public void LeavingAnEditedPageStaysAndOffersDiscard()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        harness.Page.LongReview.Value = 31;

        Assert.IsFalse(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The edited page was left.");

        Assert.AreSame(harness.Page, harness.Navigator.CurrentPage);
        Assert.AreEqual(31m, harness.Page.LongReview.Value, "The edits are kept.");
        PaperRoute.ViewModels.Notices.StandingNotice notice = harness.Notices.Shown.Single();
        Assert.AreEqual(SettingsPageViewModel.UnsavedNoticeKey, notice.Key);
        Assert.AreEqual(SettingsPageViewModel.UnsavedNotice, notice.Text);
        Assert.AreEqual(PaperRoute.ViewModels.Notices.NoticeKind.Warning, notice.Kind);
        Assert.AreEqual("Save Discard", string.Join(" ", notice.Actions.Select(action => action.Label)));

        notice.Actions[1].Command.Execute(null);

        CollectionAssert.AreEqual(new[] { SettingsPageViewModel.UnsavedNoticeKey }, harness.Notices.Withdrawn);
        Assert.AreEqual(90m, harness.Page.LongReview.Value, "Discard shows the saved value again.");
        Assert.IsFalse(harness.Page.IsEdited);
        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        Assert.IsEmpty(session.Saves);
        Assert.AreEqual(90, session.Settings.LongReviewThresholdDays);
    }

    // The notice's Save saves every tab, withdraws the notice, and the page
    // may then be left; a save that fails keeps the page and the notice.
    [TestMethod]
    public void TheUnsavedNoticesSaveSavesAndThenThePageMayBeLeft()
    {
        var session = new SettingsSession { SaveAnswer = false };
        var harness = new SettingsHarness(session);
        harness.Page.RecentRejection.Value = 50;
        Assert.IsFalse(harness.Page.CanLeaveAsync().AsTask().GetAwaiter().GetResult());
        var save = (CommunityToolkit.Mvvm.Input.IAsyncRelayCommand)harness.Notices.Shown.Single().Actions[0].Command;

        save.ExecuteAsync(null).GetAwaiter().GetResult();
        Assert.IsEmpty(harness.Notices.Withdrawn, "A failed save keeps the notice.");
        Assert.IsFalse(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult(), "The page was left with its changes unsaved.");

        session.SaveAnswer = true;
        save.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.AreEqual(50, session.Settings.RecentRejectionThresholdDays);
        Assert.AreEqual(SettingsPageViewModel.SavedNotice, harness.Notices.Notices.Last());
        Assert.Contains(SettingsPageViewModel.UnsavedNoticeKey, harness.Notices.Withdrawn);
        Assert.IsTrue(harness.Navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
    }

    // Cancel drops the edits while library work runs too, and the notice
    // goes; the move itself waits for the work, as every move does (library
    // save window design W-3: the navigator refuses a move while the library
    // works, and the window holds the click). Once the work has ended, Cancel
    // leaves.
    [TestMethod]
    public void CancelDropsTheEditsWhileTheLibraryIsBusyAndLeavesOnceItEnds()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        harness.Page.FileDrawerThreshold.Value = 9;
        Assert.IsFalse(harness.Page.CanLeaveAsync().AsTask().GetAwaiter().GetResult());
        session.SetWorking(true);

        harness.Page.CancelCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.AreEqual(PageKey.Settings, harness.Navigator.Current?.Page, "No move while the library works.");
        Assert.Contains(SettingsPageViewModel.UnsavedNoticeKey, harness.Notices.Withdrawn);
        Assert.IsTrue(harness.Page.CanLeaveAsync().AsTask().GetAwaiter().GetResult(), "The edits were dropped.");
        Assert.IsEmpty(session.Saves);

        session.SetWorking(false);
        harness.Page.CancelCommand.ExecuteAsync(null).GetAwaiter().GetResult();

        Assert.AreEqual(PageKey.Board, harness.Navigator.Current?.Page);
        Assert.IsEmpty(session.Saves);
    }

    // A save that throws (the session lets through what is not an
    // IOException or UnauthorizedAccessException) is named in the status
    // line, as today's message box named it (SettingsForm.vb:2010-2026), and
    // nothing in use changes.
    [TestMethod]
    public void ASaveThatThrowsIsNamedAndChangesNothingInUse()
    {
        var session = new SettingsSession { DuringSave = () => throw new InvalidOperationException("The settings folder is gone.") };
        string before = SettingsCopy.Line(session.Settings);
        var harness = new SettingsHarness(session);
        harness.Page.IsDark = true;
        harness.Page.ReminderDaysAhead.Value = 20;

        harness.Save();

        Assert.AreEqual(SettingsPageViewModel.FailedNotice + " The settings folder is gone.", harness.Notices.Notices.Last());
        Assert.AreEqual(before, SettingsCopy.Line(session.Settings));
        Assert.IsTrue(harness.Page.IsEdited, "The page keeps what was chosen.");
        Assert.IsTrue(harness.Page.CanSave, "Save can be tried again.");
        Assert.IsFalse(harness.Page.IsSaving);
    }

    // While library work runs the page reads nothing and cannot save; it
    // reads the settings once the busy flag falls (shell design 2.6).
    [TestMethod]
    public void WhileTheLibraryIsBusyThePageWaitsAndCannotSave()
    {
        var session = new SettingsSession(new AppSettings { LongReviewThresholdDays = 77 });
        session.SetWorking(true);
        var harness = SettingsHarness.ShownWhileTheLibraryIsBusy(session);
        SettingsPageViewModel page = harness.Page;
        int changes = 0;
        page.CanSaveChanged += (_, _) => changes++;

        Assert.IsFalse(page.IsLoaded);
        Assert.IsFalse(page.CanSave);
        Assert.IsNull(page.LongReview.Value, "Nothing was read while the library was busy.");
        harness.Save();
        Assert.IsEmpty(session.Saves);

        session.SetWorking(false);
        Assert.IsTrue(page.IsLoaded);
        Assert.IsTrue(page.CanSave);
        Assert.AreEqual(77m, page.LongReview.Value);
        Assert.AreEqual(1, changes);

        session.SetWorking(true);
        Assert.IsFalse(page.CanSave, "A save waits while library work runs.");
        Assert.AreEqual(2, changes);
        session.SetWorking(false);
        Assert.AreEqual(3, changes);
    }

    // The memory session's busy flag: set by the test, then the library's
    // LibraryChanged after the work lets the page read.
    [TestMethod]
    public void APageShownDuringLibraryWorkReadsAtTheNextLibraryChange()
    {
        var session = new MemorySession([], Papers.Today, new AppSettings { RecentRejectionThresholdDays = 12 }) { IsWorking = true };
        var harness = SettingsHarness.ShownWhileTheLibraryIsBusy(session);
        Assert.IsFalse(harness.Page.IsLoaded);

        session.IsWorking = false;
        session.RaiseChanged();

        Assert.IsTrue(harness.Page.IsLoaded);
        Assert.AreEqual(12m, harness.Page.RecentRejection.Value);
    }

    // A load replaces the settings: an untouched page shows them; an edited one keeps its edits.
    [TestMethod]
    public void ALoadShowsNewSettingsUnlessThePageWasEdited()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);

        session.Settings = new AppSettings { RevisionWarningDays = 9 };
        session.RaiseChanged();
        Assert.AreEqual(9m, harness.Page.RevisionWarning.Value);

        harness.Page.LongReview.Value = 300;
        session.Settings = new AppSettings { RevisionWarningDays = 11 };
        session.RaiseChanged();
        Assert.AreEqual(9m, harness.Page.RevisionWarning.Value, "The edited copy is kept.");
        Assert.AreEqual(300m, harness.Page.LongReview.Value);

        harness.Save();
        Assert.AreEqual(300, session.Settings.LongReviewThresholdDays, "Save writes into the settings the session holds now.");
    }

    // A load that replaces the settings during the save: the change goes again into what it read.
    [TestMethod]
    public void ASaveDuringALoadIsWrittenAgainIntoTheSettingsLoaded()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        var loaded = new AppSettings();
        session.DuringSave = () =>
        {
            if (session.Saves.Count == 1)
            {
                session.Settings = loaded;
            }
        };
        harness.Page.RecentRejection.Value = 99;

        harness.Save();

        Assert.HasCount(2, session.Saves);
        Assert.AreSame(loaded, session.Settings);
        Assert.AreEqual(99, loaded.RecentRejectionThresholdDays);
    }

    [TestMethod]
    public void AppearanceSavedIsRaisedOnlyForANewAppearance()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        var saved = new List<AppAppearance>();
        harness.Page.AppearanceSaved += (_, appearance) => saved.Add(appearance);

        harness.Page.LongReview.Value = 100;
        harness.Save();
        harness.Page.IsDark = true;
        harness.Save();
        harness.Page.IsLight = true;
        harness.Save();
        harness.Page.IsFollowSystem = true;
        harness.Save();

        Assert.AreEqual("Dark Light System", string.Join(" ", saved));
        Assert.HasCount(4, session.Saves);
    }

    // Hidden drops every handler the page added.
    [TestMethod]
    public void ALeftPageHoldsNoHandler()
    {
        var session = new SettingsSession();
        var navigator = new Navigator(PageCatalog.Standard, session, new PaperRoute.Desktop.Tests.Shell.NoticeLog(), new PaperRoute.ViewModels.QueuedUiDispatcher(), new ManualDebouncer());
        Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());
        int before = session.ChangedHandlers;

        Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Settings)).GetAwaiter().GetResult());
        var page = (SettingsPageViewModel)navigator.CurrentPage!;
        Assert.AreEqual(before + 1, session.ChangedHandlers);
        Assert.IsTrue(navigator.GoAsync(new PageRequest(PageKey.Board)).GetAwaiter().GetResult());

        Assert.AreEqual(before, session.ChangedHandlers);
        session.SetWorking(true);
        session.SetWorking(false);
        session.Settings = new AppSettings { LongReviewThresholdDays = 5 };
        session.RaiseChanged();
        Assert.AreEqual(90m, page.LongReview.Value, "A page left reads nothing more.");
    }

    // Save's tooltip names the key the window binds, in the shell's names.
    [TestMethod]
    public void SavesToolTipNamesTheWindowsSaveKey()
    {
        Assert.AreEqual("Save preferences (" + ShortcutNames.Pc.Save + ")", new SettingsHarness(new MemorySession([], Papers.Today)).Page.SaveToolTip);
        Assert.AreEqual("Save preferences (" + ShortcutNames.Mac.Save + ")", new SettingsHarness(new MemorySession([], Papers.Today), names: ShortcutNames.Mac).Page.SaveToolTip);
    }

    // Ctrl+S reaches the page through the shell's Save command, which follows CanSave.
    [TestMethod]
    public void TheShellsSaveKeySavesThePage()
    {
        var session = new SettingsSession();
        var harness = new SettingsHarness(session);
        ISavingPage saving = harness.Page;
        harness.Page.RecentRejection.Value = 40;

        Assert.IsTrue(saving.CanSave);
        saving.SaveAsync().GetAwaiter().GetResult();

        Assert.HasCount(1, session.Saves);
        Assert.AreEqual(40, session.Settings.RecentRejectionThresholdDays);
    }
}
