using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace PaperRoute.Desktop;

// A tab of a TabControl on a page (Settings, Authors & Affiliations): Avalonia's TabItem, styled and
// moved by the keyboard exactly as before. On macOS alone it has a shelf tab's
// peer (ShelfTabs.cs), whose value says that the tab is selected: VoiceOver
// said "General, radio button" for the tab shown, as Avalonia gives a tab item
// no value there. Windows and Linux keep Avalonia's own peer, whose selection
// Narrator, NVDA and Orca read.
public sealed class PageTab : TabItem
{
    protected override Type StyleKeyOverride => typeof(TabItem);

    protected override AutomationPeer OnCreateAutomationPeer() =>
        MacScreenReader.Applies ? new ShelfTabAutomationPeer(this, selectedAsValue: true) : base.OnCreateAutomationPeer();
}