using CommunityToolkit.Mvvm.Input;
using ManuscriptPipeline.Models;
using ManuscriptPipeline.Services;
using PaperRoute.ViewModels.Notices;
using PaperRoute.ViewModels.Session;
using PaperRoute.ViewModels.Shell;

namespace PaperRoute.ViewModels.Reminders;

// The start-up reminder (#432, build 17; the target map's rows 26 and 97):
// 1.0.x's TryShowStartupReminderNotification (Form1.RemindersHelp.vb:39-98),
// run once after the first render of a person's start, never in the example's
// window (WindowStartup, as Form1.vb:232-241). When Settings' "show reminders
// at start" is on and nothing was shown today, the reminders and deadlines due
// within the chosen days ahead (ReminderService.NotificationCandidates, the
// overdue ones included) are summed up in 1.0.x's words
// (ReminderService.CreateNotificationSummary): one notice that stays in the
// notice strip, on every system, with a button to the Deadlines page; and on
// Windows the same words as a system notification (INotifier), as 1.0.x shows
// them. Then the day is recorded in the settings (LastReminderNotificationDate),
// so a second start that day shows nothing, and the settings are saved; a
// settings save that fails changes nothing else, as today ("Reminder
// persistence must never block normal PaperRoute use"). With nothing due,
// nothing shows and the day is not recorded, as today.
//
// What 1.0.x does not answer, decided here: the notice shows whatever the
// system notification answers, and the day is recorded once the notice shows
// (1.0.x recorded it once its one way of showing had worked). A library that
// may not be written (LibraryWrites: a read-only snapshot) shows nothing, since
// it could not record the day and would remind at every start. Library work
// running does not stop it: the settings write is not library work
// (ILibrarySession.SaveSettingsAsync holds it while a load runs).
public sealed class StartReminder
{
    // The notice's key: shown again, it replaces itself.
    public const string NoticeKey = "Reminders.StartReminder";

    // The system notification's title, today's (Form1.RemindersHelp.vb:77).
    public const string Title = "PaperRoute reminders";

    // The notice's buttons: the page its words name, and the strip's usual
    // way to put a notice away.
    public const string OpenDeadlinesLabel = "Open Deadlines";

    public const string DismissLabel = "Dismiss";

    private readonly ShellServices _services;
    private readonly INotifier? _notifier;

    // Over the shell's services; the notifier is the system's (Windows), or
    // null where start-up gives none (Linux and macOS).
    public StartReminder(ShellServices services, INotifier? notifier = null)
    {
        _services = services ?? throw new ArgumentNullException(nameof(services));
        _notifier = notifier;
        OpenDeadlinesCommand = new AsyncRelayCommand(OpenDeadlinesAsync);
        DismissCommand = new RelayCommand(Dismiss);
    }

    // Goes to the Deadlines page and, once there, puts the notice away; a move
    // the navigator refuses (a page that may not be left, library work
    // running) leaves the notice where it is.
    public IAsyncRelayCommand OpenDeadlinesCommand { get; }

    // Puts the notice away.
    public IRelayCommand DismissCommand { get; }

    // The notice shown, or null while none was.
    public StandingNotice? Notice { get; private set; }

    // What the system notification answered: true when it took the words.
    public bool Notified { get; private set; }

    // The settings save that recorded the day, or null while none was asked.
    public Task<bool>? Recorded { get; private set; }

    // Whether the reminder is wanted now: the library may be written, the
    // setting is on, and the reminder has not been shown today, by the
    // session's own day (Form1.RemindersHelp.vb:43-56).
    public static bool IsWanted(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        AppSettings? settings = session.Settings;
        return LibraryWrites.MayWrite(session)
            && settings is { ReminderNotificationsEnabled: true }
            && settings.LastReminderNotificationDate?.Date != session.Today.Date;
    }

    // The words for what is due within the chosen days ahead, by the
    // session's own day, or null when nothing is (Form1.RemindersHelp.vb:58-74),
    // whatever the setting says.
    public static string? SummaryFor(ILibrarySession session)
    {
        ArgumentNullException.ThrowIfNull(session);
        int daysAhead = session.Settings?.ReminderNotificationDaysAhead ?? 0;
        var due = ReminderService.NotificationCandidates(session.Manuscripts, session.Today, daysAhead);
        return due.Count == 0 ? null : ReminderService.CreateNotificationSummary(due, daysAhead);
    }

    // The start's reminder: shows it when it is wanted and something is due,
    // records the day and saves the settings; true when it showed.
    public bool ShowAtStart()
    {
        ILibrarySession session = _services.Session;
        if (!IsWanted(session) || SummaryFor(session) is not { } summary)
        {
            return false;
        }

        Show(summary);
        Notified = TryNotify(summary);
        session.Settings.LastReminderNotificationDate = session.Today.Date;
        Recorded = RecordDayAsync(session);
        return true;
    }

    // The system notification, if there is one: a fault in it is a "not
    // shown", as today's TryShow catches every exception
    // (WindowsNotificationService.vb:104-108), so it never stops start-up.
    private bool TryNotify(string summary)
    {
        try
        {
            return _notifier?.TryShow(Title, summary) == true;
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    // The settings save that records the day: false when it failed, whatever
    // it failed with, as today's Catch around settingsService.Save
    // (Form1.RemindersHelp.vb:88-96): "Reminder persistence must never block
    // normal PaperRoute use", so start-up goes on to the update check.
    private static async Task<bool> RecordDayAsync(ILibrarySession session)
    {
        try
        {
            return await session.SaveSettingsAsync();
        }
        catch (Exception ex) when (ex is not OutOfMemoryException)
        {
            return false;
        }
    }

    // The notice with these words, in the strip; nothing is recorded.
    public StandingNotice Show(string summary)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(summary);
        Notice = new StandingNotice(NoticeKey, summary, NoticeKind.Info,
        [
            new NoticeAction(OpenDeadlinesLabel, OpenDeadlinesCommand),
            new NoticeAction(DismissLabel, DismissCommand),
        ]);
        _services.Interactions.Show(Notice);
        return Notice;
    }

    private async Task OpenDeadlinesAsync()
    {
        if (await _services.Navigator.GoAsync(PageRequest.ForPage(PageKey.Deadlines)))
        {
            Dismiss();
        }
    }

    private void Dismiss() => _services.Interactions.Withdraw(NoticeKey);
}
