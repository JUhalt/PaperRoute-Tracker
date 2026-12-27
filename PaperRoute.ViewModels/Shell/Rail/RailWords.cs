using ManuscriptPipeline.Services;

namespace PaperRoute.ViewModels.Shell;

// The rail's words of today's app (#420, build 5, RAILLOOK): the collapse
// control (Form1.Shell.vb:196, 345-348), the Online button and Work Offline
// (Form1.Online.vb:45-138).
public static class RailWords
{
    // The collapse control's name and tooltip, as its glyph says: "«" to
    // collapse, "»" to expand (Form1.Shell.vb:345-348).
    public const string Collapse = "Collapse navigation";
    public const string Expand = "Expand navigation";

    // The Online button's label (Form1.Online.vb:69).
    public const string Online = "Online";
    public const string WorkingOffline = "Working offline";

    // Work Offline, today an item of the rail's Settings menu
    // (Form1.Online.vb:97-100).
    public const string WorkOffline = "Work Offline";
    public const string WorkOfflineToolTip = "Stop every online service, update checks included, until you turn this off.";

    // The menu's other item, which opens what a press on 1.0.x's button does:
    // Online services, in 1.1 a tab of the Settings page.
    public const string OnlineServices = "Online Services...";

    // The status line after Work Offline (Form1.Online.vb:121-125).
    public const string NowOffline = "Working offline. PaperRoute won't contact any online service until you turn Work Offline off.";
    public const string NowOnline = "Online services are available again.";
    public const string NotKept = " PaperRoute couldn't save this choice, so it lasts until PaperRoute closes.";

    // What the button does, after its state (Form1.Online.vb:71-72). In 1.0.x
    // a press opened Online services alone; in 1.1 it opens a menu that has
    // Work Offline too, so its description and its tooltip name both.
    public const string OpensMenu = " Opens a menu to work offline or review Online services.";
    public const string ChooseToReview = " Choose to work offline or review Online services.";

    // The state in a sentence (Form1.Online.vb:51-63): Working offline, or
    // Online with the services turned off by name and the AI assistant's
    // provider when it is on. A service that is off until turned on (the
    // assistant's) is not named among those turned off.
    public static string StateOf(bool workingOffline, IEnumerable<string>? turnedOff, string? assistantProvider)
    {
        if (workingOffline)
        {
            return "Working offline: PaperRoute contacts no online service.";
        }

        var off = new HashSet<string>(turnedOff ?? [], StringComparer.Ordinal);
        string names = string.Join(", ", OnlineServiceCatalog.Services
            .Where(service => !service.OffUntilTurnedOn && off.Contains(service.Id))
            .Select(service => service.Name));

        return "Online: PaperRoute goes online for the features listed in Online services" +
               (names.Length == 0 ? "." : " (turned off: " + names + ").") +
               (string.IsNullOrEmpty(assistantProvider) ? string.Empty : " AI assistant: on (" + assistantProvider + ").");
    }

    // The provider of the AI assistant the gate holds now ("Claude"), or
    // null when it is off or not set up (OnlineAccess.CurrentAssistant).
    public static string? AssistantProvider() => OnlineAccess.CurrentAssistant()?.ProviderName;
}
