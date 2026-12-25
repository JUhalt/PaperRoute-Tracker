namespace PaperRoute.ViewModels.Settings;

// The words of Settings' reminder card (SettingsForm.vb:473-581) for each
// system, chosen the way the shortcut names are (KeyStyles.ForThisSystem):
// once, by the running system. Windows keeps today's words exactly; on Linux
// and macOS PaperRoute gives the system no notification, and the reminder is
// the notice in its own window (StartReminder), so the words promise that.
public sealed record ReminderWords(string Title, string ShowAtStart, string Help)
{
    public static ReminderWords Windows { get; } = new(
        "Reminders & Windows Notifications",
        "Show a Windows reminder notification when PaperRoute starts",
        "Notifications are optional. The Deadlines page remains available even if Windows suppresses notifications.");

    public static ReminderWords LinuxAndMac { get; } = new(
        "Reminders",
        "Show a reminder notice when PaperRoute starts",
        "The notice is optional and shows in PaperRoute's window. The Deadlines page lists your reminders either way.");

    // The words of a system, by whether it is Windows.
    public static ReminderWords For(bool windows) => windows ? Windows : LinuxAndMac;

    // The running system's words.
    public static ReminderWords ForThisSystem() => For(OperatingSystem.IsWindows());
}