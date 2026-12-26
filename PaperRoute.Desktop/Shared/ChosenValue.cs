using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;

namespace PaperRoute.Desktop.Shared;

// The chosen value of a drop-down list, for Orca (#442). Heard on 2026-12-25:
// "Decision combo box" while it stands at Rejected, and nothing of the value as
// the arrow keys change it, since Avalonia 12.1.6 gives AT-SPI no value for a
// combo box. On Linux the value follows the box's name: "Decision, Rejected".
// Windows and macOS are given the value by itself and keep the name as it is.
public static class ChosenValue
{
    private static bool s_registered;

    public static void Register()
    {
        if (s_registered || !OperatingSystem.IsLinux())
        {
            return;
        }

        s_registered = true;
        GiveInName<ComboBox>();
    }

    public static void GiveInName<T>()
        where T : ComboBox
    {
        AutomationProperties.NameProperty.OverrideMetadata<T>(new StyledPropertyMetadata<string?>(coerce: WithValue));
        SelectingItemsControl.SelectedItemProperty.Changed.AddClassHandler<T>((box, _) => Refresh(box));
    }

    // As the box shows it: an item is written by its own text (the peers of
    // Avalonia name an item so too).
    private static string? WithValue(AvaloniaObject box, string? name)
    {
        object? item = ((ComboBox)box).SelectedItem;
        string? value = (item as ContentControl)?.Content?.ToString() ?? item?.ToString();
        return string.IsNullOrWhiteSpace(name) || string.IsNullOrWhiteSpace(value) ? name : name + ", " + value;
    }

    private static void Refresh(ComboBox box)
    {
        string? before = AutomationProperties.GetName(box);
        box.CoerceValue(AutomationProperties.NameProperty);
        if (AutomationProperties.GetName(box) is { } after && after != before)
        {
            ControlAutomationPeer.FromElement(box)?.RaisePropertyChangedEvent(AutomationElementIdentifiers.NameProperty, before, after);
        }
    }
}