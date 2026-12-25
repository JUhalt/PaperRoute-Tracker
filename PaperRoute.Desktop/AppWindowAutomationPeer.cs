using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace PaperRoute.Desktop;

// The peer of every window of the app (#442, #478). Avalonia 12.1.6 puts one
// more group in front of a window's content, for the window's title bar where
// Avalonia draws one: "WindowChrome", its internal name, which NVDA and
// VoiceOver said first in every window. The systems draw this app's title
// bars, so the group is empty, and it is left out; if Avalonia ever puts
// something in it (its own title bar's buttons), it is there again, so
// nothing a person could press is lost.
public sealed class AppWindowAutomationPeer(Window owner) : WindowAutomationPeer(owner)
{
    // The class name of Avalonia's group (TopLevelHost.Peers.cs); its type is not public.
    public const string ChromeClass = "WindowChrome";

    private AutomationPeer? _chrome;

    protected override IReadOnlyList<AutomationPeer>? GetChildrenCore()
    {
        IReadOnlyList<AutomationPeer>? children = base.GetChildrenCore();
        AutomationPeer? chrome = children?.FirstOrDefault(IsChrome);
        if (chrome is null)
        {
            return children;
        }

        if (!ReferenceEquals(_chrome, chrome))
        {
            _chrome = chrome;
            chrome.ChildrenChanged += (_, _) => InvalidateChildren();
        }

        return chrome.GetChildren().Count > 0 ? children : [.. children!.Where(child => !ReferenceEquals(child, chrome))];
    }

    private static bool IsChrome(AutomationPeer peer) =>
        peer is not ControlAutomationPeer && peer.GetClassName() == ChromeClass;
}
