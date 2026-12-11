namespace PaperRoute.ViewModels.Settings;

// The words of Settings' reminder card (SettingsForm.vb:473-581) for each
// system, chosen the way the shortcut names are (KeyStyles.ForThisSystem):
// once, by the running system. Windows keeps today's words exactly; Linux
// and macOS name no Windows notification, which they do not have.
public sealed record ReminderWords(string Title, string ShowAtStart, string Help)
{
    public static ReminderWords Windows { get; } = new(
        "Reminders & Windows Notifications",
        "Show a Windows reminder notification when PaperRoute starts",
        "Notifications are optional. The Deadlines page remains available even if Windows suppresses notifications.");

    public static ReminderWords LinuxAndMac { get; } = new(
        "Reminders & Notifications",
        "Show a reminder notification when PaperRoute starts",
        "Notifications are optional. The Deadlines page remains available even if the system suppresses notifications.");

    // The words of a system, by whether it is Windows.
    public static ReminderWords For(bool windows) => windows ? Windows : LinuxAndMac;

    // The running system's words.
    public static ReminderWords ForThisSystem() => For(OperatingSystem.IsWindows());
}