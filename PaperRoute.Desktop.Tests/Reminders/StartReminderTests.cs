using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Reminders;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.Desktop.Tests.Reminders;

// The start-up reminder's model (#432, build 17; Form1.RemindersHelp.vb:39-98)
// under a fixed day (ReminderPapers.Today), over a person's own library held
// in memory: 1.0.x's words and items, at most once a day, nothing when the
// setting is off, nothing due or the library may not be written, the day
// recorded and saved, the system notification called once with the same
// words, and the notice's two buttons, the busy case included. Nothing here
// touches storage or the system.
[TestClass]
public sealed class StartReminderTests
{
    // The overdue, today's and the one in two days, in 1.0.x's words, as one
    // notice that stays, with its two buttons; the day is recorded and saved.
    [TestMethod]
    public void TheDueItemsShowInTodaysWordsAndTheDayIsSaved()
    {
        var session = new ReminderSession([ReminderPapers.Due()], ReminderPapers.On());
        var harness = new ReminderHarness(session);
        var reminder = new StartReminder(harness.Services);

        Assert.IsTrue(reminder.ShowAtStart());

        StandingNotice notice = harness.Notices.Shown.Single();
        Assert.AreEqual(StartReminder.NoticeKey, notice.Key);
        Assert.AreEqual(ReminderPapers.ThreeDaysWords, notice.Text);
        Assert.AreEqual(
            ReminderService.CreateNotificationSummary(ReminderService.NotificationCandidates(session.Manuscripts, ReminderPapers.Today, 3), 3),
            notice.Text,
            "The words are the core's, over the core's items.");
        Assert.AreEqual(NoticeKind.Info, notice.Kind);
        Assert.AreEqual("Open Deadlines | Dismiss", string.Join(" | ", notice.Actions.Select(action => action.Label)));
        Assert.AreEqual("Open Deadlines | Dismiss", string.Join(" | ", notice.Actions.Select(action => action.AccessibleName)));
        Assert.AreSame(notice, reminder.Notice);
        Assert.IsFalse(reminder.Notified, "No system notification was given.");

        Assert.AreEqual(ReminderPapers.Today, session.Settings.LastReminderNotificationDate);
        Assert.AreEqual(ReminderPapers.Today, session.Saves.Single(), "One settings save, with the day in it.");
        Assert.IsTrue(reminder.Recorded!.Result);
    }

    // The chosen days ahead widen or narrow the window, overdue items always
    // in; a negative number counts as none, as today.
    [TestMethod]
    [DataRow(0, "1 overdue, 1 due today. Open Deadlines in PaperRoute for details.")]
    [DataRow(1, "1 overdue, 1 due today. Open Deadlines in PaperRoute for details.")]
    [DataRow(2, "1 overdue, 1 due today, 1 upcoming within 2 days. Open Deadlines in PaperRoute for details.")]
    [DataRow(5, "1 overdue, 1 due today, 2 upcoming within 5 days. Open Deadlines in PaperRoute for details.")]
    [DataRow(-3, "1 overdue, 1 due today. Open Deadlines in PaperRoute for details.")]
    public void TheDaysAheadChooseTheItems(int daysAhead, string expected)
    {
        var harness = new ReminderHarness(new ReminderSession([ReminderPapers.Due()], ReminderPapers.On(daysAhead)));

        Assert.IsTrue(new StartReminder(harness.Services).ShowAtStart());

        Assert.AreEqual(expected, harness.Notices.Shown.Single().Text);
    }

    // One day ahead with one item in a day: "1 upcoming within 1 day." (#245).
    [TestMethod]
    public void OneDayAheadSaysOneDay()
    {
        var harness = new ReminderHarness(new ReminderSession([ReminderPapers.Paper("Paper", ("Tomorrow", 1, false))], ReminderPapers.On(1)));

        Assert.IsTrue(new StartReminder(harness.Services).ShowAtStart());

        Assert.AreEqual("1 upcoming within 1 day. Open Deadlines in PaperRoute for details.", harness.Notices.Shown.Single().Text);
    }

    // On Windows the system notification gets one call, with today's title and
    // the notice's words; what it answers changes nothing else.
    [TestMethod]
    [DataRow(true)]
    [DataRow(false)]
    public void TheSystemNotificationGetsOneCall(bool answer)
    {
        var session = new ReminderSession([ReminderPapers.Due()], ReminderPapers.On());
        var harness = new ReminderHarness(session);
        var notifier = new RecordingNotifier { Answer = answer };
        var reminder = new StartReminder(harness.Services, notifier);

        Assert.IsTrue(reminder.ShowAtStart());

        Assert.AreEqual(("PaperRoute reminders", ReminderPapers.ThreeDaysWords), notifier.Calls.Single());
        Assert.AreEqual(answer, reminder.Notified);
        Assert.HasCount(1, harness.Notices.Shown, "The notice shows whatever the system answers.");
        Assert.AreEqual(ReminderPapers.Today, session.Settings.LastReminderNotificationDate);
    }

    // At most once a day: a second start that day, or a start after an
    // earlier one recorded the day, shows nothing and saves nothing; a day
    // recorded before today shows it again.
    [TestMethod]
    public void ItShowsAtMostOnceADay()
    {
        var session = new ReminderSession([ReminderPapers.Due()], ReminderPapers.On());
        var notifier = new RecordingNotifier();
        Assert.IsTrue(new StartReminder(new ReminderHarness(session).Services, notifier).ShowAtStart());

        var again = new ReminderHarness(session);
        Assert.IsFalse(new StartReminder(again.Services, notifier).ShowAtStart(), "A second start the same day reminds again.");
        Assert.IsEmpty(again.Notices.Shown);
        Assert.HasCount(1, notifier.Calls);
        Assert.HasCount(1, session.Saves);

        // The day is compared, not the time.
        session.Settings.LastReminderNotificationDate = ReminderPapers.Today.AddHours(15);
        Assert.IsFalse(StartReminder.IsWanted(session));

        session.Settings.LastReminderNotificationDate = ReminderPapers.Today.AddDays(-1);
        var nextDay = new ReminderHarness(session);
        Assert.IsTrue(new StartReminder(nextDay.Services, notifier).ShowAtStart(), "Yesterday's reminder does not hold today's back.");
        Assert.HasCount(1, nextDay.Notices.Shown);
        Assert.HasCount(2, notifier.Calls);
    }

    // The setting off (1.0.x's default): nothing shows, nothing is called,
    // recorded or saved, however much is due.
    [TestMethod]
    public void NothingShowsWhenTheSettingIsOff()
    {
        var session = new ReminderSession([ReminderPapers.Due()], new AppSettings());
        var harness = new ReminderHarness(session);
        var notifier = new RecordingNotifier();
        var reminder = new StartReminder(harness.Services, notifier);

        Assert.IsFalse(session.Settings.ReminderNotificationsEnabled, "1.0.x's default is off.");
        Assert.IsFalse(reminder.ShowAtStart());

        Assert.IsEmpty(harness.Notices.Shown);
        Assert.IsEmpty(notifier.Calls);
        Assert.IsEmpty(session.Saves);
        Assert.IsNull(session.Settings.LastReminderNotificationDate);
        Assert.IsNull(reminder.Notice);
        Assert.IsNull(reminder.Recorded);
    }

    // Nothing due within the days ahead (only later and finished reminders, or
    // none): nothing shows, and the day is not recorded, so a later start that
    // day still reminds once something is due.
    [TestMethod]
    public void NothingShowsWhenNothingIsDue()
    {
        var session = new ReminderSession(
            [ReminderPapers.Paper("Later Paper", ("Later", 5, false), ("Finished", -2, true)), new Manuscript { Title = "Quiet Paper" }],
            ReminderPapers.On());
        var harness = new ReminderHarness(session);
        var notifier = new RecordingNotifier();

        Assert.IsNull(StartReminder.SummaryFor(session));
        Assert.IsFalse(new StartReminder(harness.Services, notifier).ShowAtStart());

        Assert.IsEmpty(harness.Notices.Shown);
        Assert.IsEmpty(notifier.Calls);
        Assert.IsEmpty(session.Saves);
        Assert.IsNull(session.Settings.LastReminderNotificationDate);
        Assert.IsTrue(StartReminder.IsWanted(session), "The reminder is still wanted that day.");
    }

    // A library that may not be written (a read-only snapshot, LibraryWrites)
    // could not record the day, so it shows nothing at all.
    [TestMethod]
    public void AReadOnlyLibraryShowsNothing()
    {
        var session = new ReminderSession([ReminderPapers.Due()], ReminderPapers.On()) { IsReadOnly = true };
        var harness = new ReminderHarness(session);
        var notifier = new RecordingNotifier();

        Assert.IsFalse(LibraryWrites.MayWrite(session));
        Assert.IsFalse(new StartReminder(harness.Services, notifier).ShowAtStart());

        Assert.IsEmpty(harness.Notices.Shown);
        Assert.IsEmpty(notifier.Calls);
        Assert.IsNull(session.Settings.LastReminderNotificationDate);
    }

    // A settings save that fails leaves the notice and the day in memory, as
    // today ("Reminder persistence must never block normal PaperRoute use").
    [TestMethod]
    public void AFailedSettingsSaveChangesNothingElse()
    {
        var session = new ReminderSession([ReminderPapers.Due()], ReminderPapers.On()) { SaveAnswer = false };
        var harness = new ReminderHarness(session);
        var reminder = new StartReminder(harness.Services);

        Assert.IsTrue(reminder.ShowAtStart());

        Assert.IsFalse(reminder.Recorded!.Result);
        Assert.HasCount(1, harness.Notices.Shown);
        Assert.IsEmpty(harness.Notices.Withdrawn);
        Assert.AreEqual(ReminderPapers.Today, session.Settings.LastReminderNotificationDate);
        Assert.IsFalse(StartReminder.IsWanted(session), "This session reminds once, saved or not.");
    }

    // A settings save or a system notification that throws stops nothing, as
    // today's two catch-alls: the start goes on, the notice stays, the save
    // answers false and the system notification counts as not shown.
    [TestMethod]
    public void AFaultInTheSaveOrTheSystemNotificationStopsNothing()
    {
        var session = new ReminderSession([ReminderPapers.Due()], ReminderPapers.On()) { SaveFault = new InvalidOperationException("The settings could not be written.") };
        var harness = new ReminderHarness(session);
        var notifier = new RecordingNotifier { Fault = new InvalidOperationException("The system refused.") };
        var reminder = new StartReminder(harness.Services, notifier);

        Assert.IsTrue(reminder.ShowAtStart());

        Assert.HasCount(1, notifier.Calls);
        Assert.IsFalse(reminder.Notified);
        Assert.HasCount(1, session.Saves);
        Assert.IsTrue(reminder.Recorded!.IsCompletedSuccessfully, "The save's fault came out of the reminder.");
        Assert.IsFalse(reminder.Recorded.Result);
        Assert.AreEqual(ReminderPapers.ThreeDaysWords, harness.Notices.Shown.Single().Text);
        Assert.IsEmpty(harness.Notices.Withdrawn);
    }

    // Open Deadlines goes to the Deadlines page, as the rail does, and puts
    // the notice away; Dismiss only puts it away.
    [TestMethod]
    public void OpenDeadlinesGoesThereAndDismissPutsTheNoticeAway()
    {
        var harness = new ReminderHarness(new ReminderSession([ReminderPapers.Due()], ReminderPapers.On()));
        var reminder = new StartReminder(harness.Services);
        Assert.IsTrue(reminder.ShowAtStart());
        Assert.AreEqual(PageKey.Board, harness.Navigator.Current!.Page);

        StandingNotice notice = harness.Notices.Shown.Single();
        notice.Actions[0].Command.Execute(null);
        Assert.IsTrue(reminder.OpenDeadlinesCommand.ExecutionTask!.Wait(TimeSpan.FromSeconds(10)));

        Assert.AreEqual(PageKey.Deadlines, harness.Navigator.Current!.Page);
        Assert.AreEqual(StartReminder.NoticeKey, harness.Notices.Withdrawn.Single());

        var other = new ReminderHarness(new ReminderSession([ReminderPapers.Due()], ReminderPapers.On()));
        var dismissed = new StartReminder(other.Services);
        Assert.IsTrue(dismissed.ShowAtStart());
        other.Notices.Shown.Single().Actions[1].Command.Execute(null);
        Assert.AreEqual(StartReminder.NoticeKey, other.Notices.Withdrawn.Single());
        Assert.AreEqual(PageKey.Board, other.Navigator.Current!.Page, "Dismiss goes nowhere.");
    }

    // While library work runs the reminder still shows and records its day
    // (the settings write is not library work); Open Deadlines is refused by
    // the navigator, as every move is then, and the notice stays until the
    // work has ended.
    [TestMethod]
    public void LibraryWorkHoldsOnlyTheMove()
    {
        var session = new ReminderSession([ReminderPapers.Due()], ReminderPapers.On());
        var harness = new ReminderHarness(session);
        var reminder = new StartReminder(harness.Services);
        session.SetWorking(true);
        Assert.IsTrue(harness.Services.Busy.IsLibraryBusy);

        Assert.IsTrue(reminder.ShowAtStart());
        Assert.AreEqual(ReminderPapers.Today, session.Saves.Single());

        reminder.OpenDeadlinesCommand.ExecuteAsync(null).Wait(TimeSpan.FromSeconds(10));
        Assert.AreEqual(PageKey.Board, harness.Navigator.Current!.Page, "No move while the library works.");
        Assert.IsEmpty(harness.Notices.Withdrawn, "The notice stays.");

        session.SetWorking(false);
        reminder.OpenDeadlinesCommand.ExecuteAsync(null).Wait(TimeSpan.FromSeconds(10));
        Assert.AreEqual(PageKey.Deadlines, harness.Navigator.Current!.Page);
        Assert.AreEqual(StartReminder.NoticeKey, harness.Notices.Withdrawn.Single());
    }
}
