using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;

namespace PaperRoute.Desktop;

// What macOS must be told differently from Windows and Linux for VoiceOver to
// say what a person sees (#478). Avalonia 12.1.6 gives macOS an element's role
// from its control type alone (native/Avalonia.Native/src/OSX/automation.mm,
// accessibilityRole, lines 86-137), while UI Automation and AT-SPI also read
// the automation properties. So a change that macOS needs is made there only,
// and Windows keeps what Narrator was heard to say (the trial report, section 6).
public static class MacScreenReader
{
    // Whether this process runs on macOS.
    public static bool Applies { get; } = OperatingSystem.IsMacOS();

    // A heading, for a text that has AutomationProperties.HeadingLevel. UI
    // Automation reads the level of a text (Avalonia.Win32.Automation,
    // AutomationNode.cs:135) and AT-SPI makes it a heading for any level above
    // 0 (AtSpiNode.RoleMapping.cs:11-12), but macOS calls an element a heading
    // only when its control type is Header (automation.mm:127, "AXHeading",
    // whose value is the level, :253-256); a text stays "text". Elsewhere the
    // text is left as it is: there Header is a list's column header.
    public static void MarkHeading(Control title, bool onMac)
    {
        ArgumentNullException.ThrowIfNull(title);
        if (onMac)
        {
            AutomationProperties.SetControlTypeOverride(title, AutomationControlType.Header);
        }
    }
}
