namespace PaperRoute.ViewModels.Reminders;

// A notification the system shows outside the window (the target map's row
// 97): 1.0.x's WindowsNotificationService (Services\WindowsNotificationService.vb),
// a balloon from an icon in the notification area, which Windows 10 and 11
// show as a toast. Only Windows has one (WindowsNotifier); on Linux and macOS
// start-up gives none, and the start-up reminder shows in the notice strip
// only (StartReminder).
public interface INotifier
{
    // Shows the title and the message outside the window: true when the
    // system took them, false when nothing was shown (no window yet, a blank
    // message, or a system that refused), as TryShow answers today.
    bool TryShow(string title, string message);
}
